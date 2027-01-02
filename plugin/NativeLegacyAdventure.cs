using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// The classic linear adventures (One Night in Karazhan first, data/legacy/) on the client's own screens: its chooser, its map of
// wings with the boss coins, its class challenges and its deck picker. The client asks for a game on one of the adventure's
// missions; the boss's hero, deck and starting board come from the definition, and the player brings a saved deck unless the
// fight hands them one. Wings and bosses open in the original order (LegacyLocks) unless the player unlocks them all
// (NativeLegacyUnlockOption). A fight is no ladder match: it settles nothing, and only the list of beaten bosses is kept, in a file
// of its own beside the save (docs/CLASSIC-ADVENTURES.md).
internal static class NativeLegacyAdventure
{
    private static ManualLogSource log;
    private static readonly System.Random random = new System.Random();

    internal static bool Enabled
    {
        get
        {
#if !ENGINE_SOURCE
            return false;
#else
            return LegacyCatalog.All.Any(IsVisible);
#endif
        }
    }

    private static readonly Dictionary<string, bool> readyById = new Dictionary<string, bool>(StringComparer.Ordinal);

    // Developer builds show every adventure; the public build one whose every card plays in this engine and is known to the client.
    internal static bool IsVisible(LegacyAdventure adventure)
    {
        if (adventure == null) return false;
#if !ENGINE_SOURCE
        return false;
#elif SOLOSTONE_RELEASE
        if (readyById.TryGetValue(adventure.Id, out bool known)) return known;
        if (!(DefLoader.Get()?.GetAllEntityDefs()?.Count > 0)) return false;
        string problem = Admit(adventure);
        if (problem != null) log?.LogWarning("LEGACY " + adventure.Id + " hidden: " + problem);
        return readyById[adventure.Id] = problem == null;
#else
        return true;
#endif
    }

    // Null when every card of the adventure is implemented and known to the client; else the first problem.
    internal static string Admit(LegacyAdventure adventure)
    {
        foreach (string id in adventure.Fights.SelectMany(CardsOf).Distinct(StringComparer.Ordinal))
        {
            var card = SabberStoneCore.Model.Cards.FromId(id);
            if (card == null) return id + ": not in the engine";
            if (!card.Implemented && card.Type != SabberStoneCore.Enums.CardType.HERO) return id + ": not implemented";
            if (!ClientBridge.ClientKnowsCard(id)) return id + ": the client has no definition";
        }
        return null;
    }

    private static IEnumerable<string> CardsOf(LegacyFight fight) => fight.Deck.Concat(fight.PlayerDeck ?? new string[0])
        .Concat(fight.NpcBoard ?? new string[0]).Concat(fight.PlayerBoard ?? new string[0])
        .Concat(fight.PlayerHand ?? new string[0])
        .Concat(new[] { fight.Hero, fight.PlayerHero, fight.NpcWeapon, fight.NpcHeroPower }.Where(id => id != null));

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        // Last: every prefix runs, whatever an earlier one returned, and the run modes answer "no" for any adventure but theirs.
        void Answer(Type type, string method, string prefix, Type[] arguments = null) => harmony.Patch(
            AccessTools.Method(type, method, arguments) ?? throw new MissingMethodException(type.FullName, method),
            prefix: new HarmonyMethod(typeof(NativeLegacyAdventure), prefix) { priority = Priority.Last });
        Answer(typeof(AdventureConfig), "ShouldDisplayAdventure", nameof(ShouldDisplay));
        Answer(typeof(AdventureConfig), "CanPlayMode", nameof(CanPlayMode));
        Answer(typeof(AdventureProgressMgr), "OwnsWing", nameof(WingOpen));
        Answer(typeof(AdventureProgressMgr), "IsWingEventActive", nameof(WingOpen));
        Answer(typeof(AdventureProgressMgr), "IsWingLocked", nameof(WingLocked));
        Answer(typeof(AdventureProgressMgr), "OwnsOneOrMoreAdventureWings", nameof(OwnsAdventure));
        Answer(typeof(AdventureProgressMgr), "CanPlayScenario", nameof(CanPlayScenario));
        Answer(typeof(AdventureProgressMgr), "HasDefeatedScenario", nameof(HasDefeatedScenario), new[] { typeof(int), typeof(bool).MakeByRefType() });
        Answer(typeof(AdventureProgressMgr), "GetRewardsForDefeatingScenario", nameof(NoRewards));
        Answer(typeof(GameMgr), "FindGame", nameof(FindGame));
        Answer(typeof(PopupDisplayManager), "ShowAnyOutstandingPopups", nameof(PopupsShown), new[] { typeof(Action) });
        Answer(typeof(AbsDeckPickerTrayDisplay), "OnPlayGameButtonReleased", nameof(PickerPlayReleased));
        Answer(typeof(AdventureConfig), "ChangeSubSceneToSelectedAdventure", nameof(EnteringAdventure));
        Answer(typeof(SceneMgr), "DoesCurrentSceneSupportOfflineActivity", nameof(SupportsOffline));
        harmony.Patch(AccessTools.Method(typeof(AdventureWing), "UpdatePlateState"),
            postfix: new HarmonyMethod(typeof(NativeLegacyAdventure), nameof(PlateShown)));
        harmony.Patch(AccessTools.Method(typeof(AdventureClassChallenge), "OnButtonCardDefLoaded"),
            postfix: new HarmonyMethod(typeof(NativeLegacyAdventure), nameof(ChallengeButtonShown)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "OnAdventureSceneAwake"),
            postfix: new HarmonyMethod(typeof(NativeLegacyAdventure), nameof(SceneAwake)));
        foreach (string handler in new[] { "ContinueButtonPress_PrevMode", "ContinueButtonPress_Common" })
            harmony.Patch(AccessTools.Method(typeof(EndGameScreen), handler),
                prefix: new HarmonyMethod(typeof(NativeLegacyAdventure), nameof(EndScreenContinue)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "Show"), postfix: new HarmonyMethod(typeof(NativeLegacyAdventure), nameof(EndScreenShown)));
        harmony.Patch(AccessTools.Method(typeof(GameMgr), "GetPostGameSceneMode"),
            postfix: new HarmonyMethod(typeof(NativeLegacyAdventure), nameof(PostGameScene)) { priority = Priority.Last });
        Application.quitting += () => { try { writing?.Wait(2000); } catch (Exception) { } };
    }

    // ---- The adventure's screens ----
    private static LegacyAdventure Visible(LegacyAdventure adventure) => IsVisible(adventure) ? adventure : null;

    private static bool ShouldDisplay(AdventureDbId adventureId, ref bool __result)
    {
        if (Visible(LegacyCatalog.ForAdventure((int)adventureId)) == null) return true;
        __result = true;
        return false;
    }

    private static bool CanPlayMode(AdventureDbId adventureId, AdventureModeDbId modeId, ref bool __result)
    {
        var adventure = Visible(LegacyCatalog.ForAdventure((int)adventureId));
        if (adventure == null) return true;
        __result = adventure.Fights.Any(fight => ClientMode(fight.Mode) == modeId && (fight.Mode == LegacyMode.Normal || CanPlay(adventure, fight.Scenario)));
        return false;
    }

    private static AdventureModeDbId ClientMode(LegacyMode mode) => mode == LegacyMode.Heroic ? AdventureModeDbId.LINEAR_HEROIC
        : mode == LegacyMode.Challenge ? AdventureModeDbId.CLASS_CHALLENGE : AdventureModeDbId.LINEAR;

    private static bool WingOpen(int __0, ref bool __result)
    {
        if (Visible(LegacyCatalog.ForWing(__0)) == null) return true;
        __result = true;
        return false;
    }

    private static bool WingLocked(AdventureWingDef __0, ref bool __result)
    {
        var adventure = __0 == null ? null : Visible(LegacyCatalog.ForWing((int)__0.GetWingId()));
        if (adventure == null) return true;
        __result = !LocksOf(adventure).IsWingOpen((int)__0.GetWingId(), beaten, NativeLegacyUnlockOption.Enabled);
        return false;
    }

    private static bool OwnsAdventure(AdventureDbId __0, ref bool __result)
    {
        if (Visible(LegacyCatalog.ForAdventure((int)__0)) == null) return true;
        __result = true;
        return false;
    }

    private static bool CanPlayScenario(int __0, ref bool __result)
    {
        var adventure = Visible(LegacyCatalog.ForScenario(__0));
        if (adventure == null) return true;
        __result = CanPlay(adventure, __0);
        return false;
    }

    private static bool HasDefeatedScenario(int __0, ref bool __1, ref bool __result)
    {
        if (Visible(LegacyCatalog.ForScenario(__0)) == null) return true;
        __1 = false;
        __result = beaten.Contains(__0);
        return false;
    }

    // A cleared wing waits for the client's account popups before it announces its class challenges, and they need a Battle.net login:
    // without an answer the map takes no more clicks. (NativeRunModes does the same for the book adventures.)
    private static bool PopupsShown(Action __0)
    {
        if (__0 == null || !InAdventure || Network.IsLoggedIn()) return true;
        __0();
        return false;
    }

    // The list of class challenges keeps one handle for all its pictures, so the client can unload a button's picture while it is on
    // screen, and the button turns plain pink (Gothik, the Four Horsemen). Each button gets a copy of its own.
    private static void ChallengeButtonShown(AdventureClassChallenge __instance, object __2)
    {
        if (!InAdventure || !(__2 is AdventureClassChallengeButton button)) return;
        // The handle's type lives in an assembly the plugin does not reference, so it is read by reflection.
        object handle = AccessTools.Field(typeof(AdventureClassChallenge), "m_portraitMaterialHandle").GetValue(__instance);
        if (handle?.GetType().GetProperty("Asset")?.GetValue(handle, null) is Material picture) button.SetPortraitMaterial(new Material(picture));
    }

    // The client would promise the retail card rewards; a fight here grants none.
    private static bool NoRewards(int __0, ref List<RewardData> __result)
    {
        if (Visible(LegacyCatalog.ForScenario(__0)) == null) return true;
        __result = new List<RewardData>();
        return false;
    }

    // ---- What is open ----
    private static readonly Dictionary<string, LegacyLocks> locks = new Dictionary<string, LegacyLocks>(StringComparer.Ordinal);

    private static LegacyLocks LocksOf(LegacyAdventure adventure)
    {
        if (locks.TryGetValue(adventure.Id, out var known)) return known;
        var made = new LegacyLocks(adventure.Wings, GameDbf.AdventureMission.GetRecords().Where(row => adventure.Find(row.ScenarioId) != null)
            .Select(row => new LegacyLocks.Mission(row.ScenarioId, row.ReqWingId, row.ReqProgress, row.GrantsWingId, row.GrantsProgress)));
        return locks[adventure.Id] = made;
    }

    private static bool CanPlay(LegacyAdventure adventure, int scenario) => LocksOf(adventure).CanPlay(scenario, beaten, NativeLegacyUnlockOption.Enabled);

    // A closed wing's plate says what it waits for, in the client's own words. Some wings have no such text and keep the plate's.
    private static void PlateShown(AdventureWing __instance)
    {
        var wing = AccessTools.Field(typeof(AdventureWing), "m_WingDef").GetValue(__instance) as AdventureWingDef;
        var label = AccessTools.Field(typeof(AdventureWing), "m_ReleaseLabelText").GetValue(__instance) as Component;
        if (wing == null || label == null) return;
        var adventure = Visible(LegacyCatalog.ForWing((int)wing.GetWingId()));
        if (adventure == null || LocksOf(adventure).IsWingOpen((int)wing.GetWingId(), beaten, NativeLegacyUnlockOption.Enabled)) return;
        var row = GameDbf.Wing.GetRecord((int)wing.GetWingId());
        string text = row?.RequiresLabel?.GetString();
        if (string.IsNullOrEmpty(text)) text = row?.OpenDiscouragedLabel?.GetString();
        if (!string.IsNullOrEmpty(text)) ProfileFormKit.SetText(label, text);
    }

    // What each adventure's wings were seeded with this session: the option's state. A wing or boss opened since is left unseen, so
    // the client plays its own opening. With everything unlocked nothing is new.
    private static readonly Dictionary<string, bool> seeded = new Dictionary<string, bool>(StringComparer.Ordinal);

    // The map shows a wing behind a closed plate until its progress says it was opened and seen.
    private static void SeedWings(LegacyAdventure adventure)
    {
        var manager = AdventureProgressMgr.Get();
        if (manager == null) return;
        bool unlocked = NativeLegacyUnlockOption.Enabled;
        bool again = seeded.TryGetValue(adventure.Id, out bool before) && before == unlocked;
        seeded[adventure.Id] = unlocked;
        foreach (int wing in adventure.Wings)
            try
            {
                int progress = LocksOf(adventure).Progress(wing, beaten, unlocked);
                AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateProgress").Invoke(manager, new object[] { true, wing, progress });
                AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateWingFlags").Invoke(manager, new object[] { true, wing, 1UL });
                if (!again) AccessTools.Method(typeof(AdventureProgressMgr), "CreateOrUpdateWingAck").Invoke(manager, new object[] { wing, unlocked ? int.MaxValue : progress });
            }
            catch (Exception error) { log?.LogWarning("LEGACY wing " + wing + " not seeded: " + error.GetBaseException().Message); }
    }

    private static void EnteringAdventure(AdventureConfig __instance)
    {
        var adventure = Visible(LegacyCatalog.ForAdventure((int)__instance.GetSelectedAdventure()));
        if (adventure == null) return;
        SeedWings(adventure);
        log?.LogInfo("LEGACY open " + adventure.Id + " mode=" + __instance.GetSelectedMode());
    }

    // The client keeps a save key for the adventure (its first-visit flags). There is nothing to serve under it.
    internal static bool OwnsKey(GameSaveKeyId key) => (int)key != 0 && GameDbf.IsLoaded && LegacyCatalog.All.Any(adventure =>
        GameDbf.AdventureData?.GetRecords().Any(row => row.AdventureId == adventure.Adventure && (int)row.GameSaveDataClientKey == (int)key) == true);

    private static bool InAdventure => Enabled && SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE
        && AdventureConfig.Get() is { } config && LegacyCatalog.ForAdventure((int)config.GetSelectedAdventure()) != null;

    // ---- The fight ----
    private static NativeMatch owner;
    private static LegacyFight fight;
    private static LegacyAdventure opening;
    private static LegacyMode openingMode;
    private static AbsDeckPickerTrayDisplay picker;
    private static EndGameScreen departing;
    private static string startFailure;
    private static float nextReturn;

    internal static bool OwnsMatch(NativeMatch match) => match != null && ReferenceEquals(owner, match);

    // The deck picker asks this as it opens, and goes back to the home screen when the answer is no and Battle.net is not logged in.
    private static bool SupportsOffline(ref bool __result)
    {
        if (!InAdventure) return true;
        __result = true;
        return false;
    }

    // Play in the deck picker skips the client's Battle.net login check, as in a run mode's hero picker.
    private static bool PickerPlayReleased(AbsDeckPickerTrayDisplay __instance)
    {
        if (!InAdventure) return true;
        SetPickerEnabled(__instance, false);
        picker = __instance;
        try { AccessTools.Method(__instance.GetType(), "PlayGame").Invoke(__instance, null); }
        catch (Exception error) { StartFailed(error); }
        finally { picker = null; }
        return false;
    }

    private static void SetPickerEnabled(AbsDeckPickerTrayDisplay tray, bool enabled)
    {
        AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetPlayButtonEnabled").Invoke(tray, new object[] { enabled });
        AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetHeroButtonsEnabled").Invoke(tray, new object[] { enabled });
    }

    private static bool FindGame(int missionId)
    {
        var adventure = Visible(LegacyCatalog.ForScenario(missionId));
        if (adventure == null) return true;
        try { Start(adventure, adventure.Find(missionId)); }
        catch (Exception error) { StartFailed(error); }
        return false;
    }

    private static void Start(LegacyAdventure adventure, LegacyFight next)
    {
        if (owner != null) throw new InvalidOperationException("A fight is already under way.");
        string problem = Admit(adventure);
        if (problem != null) log?.LogWarning("LEGACY " + adventure.Id + " incomplete: " + problem);
        var encounter = new EncounterSpec {
            PlayerHero = next.PlayerHero, PlayerDeck = next.PlayerDeck, PlayerBoard = next.PlayerBoard,
            PlayerHand = next.PlayerHand,
            NpcHero = next.Hero, NpcDeck = next.Deck, NpcHasNoDeck = next.Deck.Count == 0, NpcBoard = next.NpcBoard,
            // The engine counts the crystals before the first turn, which adds one.
            NpcStartingMana = Math.Max(0, next.NpcMana - 1), NpcStartingWeapon = next.NpcWeapon, NpcHeroPower = next.NpcHeroPower,
            FirstPlayer = next.FirstPlayer == 0 ? (int?)null : next.FirstPlayer, ForceFirstPlayer = next.FirstPlayer != 0,
            SkipMulligan = next.SkipMulligan,
            MissionId = next.Scenario, BoardId = next.Board != 0 ? next.Board : adventure.Board, PreserveBossVoice = true,
        };
        int seed = random.Next();
        NativeMatch match;
        if (next.BringsDeck)
        {
            var native = (picker as DeckPickerTrayDisplay ?? UnityEngine.Object.FindFirstObjectByType<DeckPickerTrayDisplay>())?.GetSelectedCollectionDeck()
                ?? throw new InvalidOperationException("Choose a deck first.");
            var deck = NativeUIProbe.ResolveDeck(native, out string key, out bool personal);
            if (deck.IsClassic) throw new InvalidOperationException("Classic decks cannot play this adventure.");
            match = ClientBridge.PrepareLegacyMatch(encounter, seed, key, deck, personal,
                NativeUIProjection.ValidateStart(LocalLadder.Profile, key, deck, personal));
        }
        else match = ClientBridge.PrepareRunMatch(encounter, seed);
        string id = "legacy:" + adventure.Id + ":" + next.Scenario + ":" + Guid.NewGuid().ToString("N");
        log?.LogInfo("LEGACY start " + next.Boss + " mode=" + next.Mode + " scenario=" + next.Scenario + " seed=" + seed + " id=" + id);
        owner = match;
        fight = next;
        departing = null;
        DebugScenario scenario = null;
        try
        {
#if !SOLOSTONE_RELEASE
            scenario = DebugScenario.Read(null, message => log?.LogWarning(message), ClientBridge.ClientKnowsCard, DebugScenario.RunId, NativeTestControl.DiagnosticsEnabled);
#endif
            ClientBridge.StartRunMatch(match, id, scenario);
        }
        catch (Exception) { owner = null; fight = null; throw; }
    }

    private static void StartFailed(Exception error)
    {
        log?.LogError("LEGACY fight not started: " + error);
        if (picker != null) SetPickerEnabled(picker, true);
        foreach (var button in UnityEngine.Object.FindObjectsByType<PlayButton>(FindObjectsSortMode.None)) if (picker == null) button.Enable();
        Notice(error is InvalidOperationException ? error.Message : "The fight could not start. Select Play to try again.");
    }

    // The adventure on screen, which a message is about.
    private static LegacyAdventure Shown() => opening
        ?? (AdventureConfig.Get() is { } config ? LegacyCatalog.ForAdventure((int)config.GetSelectedAdventure()) : null);

    private static void Notice(string text) => DialogManager.Get()?.ShowPopup(new AlertPopup.PopupInfo {
        m_id = "solostone.legacy.notice", m_headerText = Shown()?.Name ?? "Solo Adventures", m_text = text,
        m_responseDisplay = AlertPopup.ResponseDisplay.OK });

    // The staged match never reached its game scene.
    internal static void RecoverStartFailure(NativeMatch match, Exception error)
    {
        if (!OwnsMatch(match)) return;
        log?.LogError("LEGACY start failed: " + error);
        startFailure = "The fight could not start. Select Play to try again.";
        Return();
    }

    // Leaves the match for the adventure's map (or its class challenges), whichever screen it was started from.
    private static void Return()
    {
        var done = fight;
        owner = null;
        fight = null;
        opening = done == null ? null : LegacyCatalog.ForScenario(done.Scenario);
        openingMode = done?.Mode ?? LegacyMode.Normal;
        // The ladder's screen state follows any live match; no navigation leaves a match it still counts as played.
        LocalLadder.RewardPresentationComplete();
        if (opening == null) { NativeModesMenu.Open(); return; }
        GoToAdventure();
    }

    private static void GoToAdventure()
    {
        nextReturn = Time.realtimeSinceStartup + 2f;
        NativeRunModes.ClearOpenTarget();
        NativeDuelsMode.ClearOpening();
        AdventureConfig.Get().SetSelectedAdventureMode((AdventureDbId)opening.Adventure, ClientMode(openingMode));
        NativeUIProbe.Navigate(SceneMgr.Mode.ADVENTURE);
    }

    private static void SceneAwake(AdventureConfig __instance)
    {
        var target = opening;
        if (target == null) return;
        opening = null;
        __instance.SetSelectedAdventureMode((AdventureDbId)target.Adventure, ClientMode(openingMode));
        __instance.ResetSubScene();
        SeedWings(target);
        // Straight to the map: the client's own step asks for its save data first and answers after the scene has settled on the chooser.
        __instance.ChangeSubScene(openingMode == LegacyMode.Challenge ? Assets.AdventureData.Adventuresubscene.CLASS_CHALLENGE
            : Assets.AdventureData.Adventuresubscene.MISSION_DISPLAY);
    }

    private static void PostGameScene(ref SceneMgr.Mode __result)
    {
        if (OwnsMatch(ClientBridge.CurrentMatch)) __result = SceneMgr.Mode.ADVENTURE;
    }

    // Every frame (ClientBridge.Update): the game scene closed without its end screen (a concede from the menu, a lost link).
    internal static void Update(bool leftGameplay, bool disconnected)
    {
        LoadProgress();
        if (startFailure != null && NativeUIProbe.SceneSettled && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE)
        {
            string text = startFailure;
            startFailure = null;
            Notice(text);
        }
        // A navigation refused at that moment (a popup still closing) is asked for again, so nobody is left on a finished game.
        if (opening != null && Time.realtimeSinceStartup >= nextReturn && NativeUIProbe.SceneSettled) GoToAdventure();
        var match = ClientBridge.CurrentMatch;
        if (!OwnsMatch(match) || !leftGameplay && !disconnected) return;
        Settle(match);
        ClientBridge.ReleaseMatch(match);
        Return();
    }

    // ---- The end screen ----
    private const float BannerWait = 8f;

    // The client's end screen never registers its continue offline: it takes clicks once the banner is up (or after a while,
    // should the banner never come), as in a co-op match, which also marks its service waits as done (NativeCoopMode).
    private static void EndScreenShown(EndGameScreen __instance)
    {
        if (!OwnsMatch(ClientBridge.CurrentMatch) || __instance?.m_hitbox == null) return;
        Settle(ClientBridge.CurrentMatch);
        float shownAt = Time.realtimeSinceStartup;
        var bannerShown = AccessTools.Field(typeof(EndGameScreen), "m_haveShownTwoScoop");
        __instance.m_hitbox.AddEventListener(UIEventType.RELEASE, _ => {
            bool banner = bannerShown == null || (bool)bannerShown.GetValue(__instance);
            if (banner || Time.realtimeSinceStartup - shownAt > BannerWait) EndScreenContinue(__instance);
        });
        log?.LogInfo("LEGACY end screen shown");
    }

    private static bool EndScreenContinue(EndGameScreen __instance)
    {
        if (ReferenceEquals(departing, __instance) && __instance != null) return false;
        var match = ClientBridge.CurrentMatch;
        if (!OwnsMatch(match)) return true;
        if (match.Game != null && match.Game.State != SabberStoneCore.Enums.State.COMPLETE) return false;
        departing = __instance;
        Settle(match);
        ClientBridge.ReleaseMatch(match);
        log?.LogInfo("LEGACY end screen continued: the adventure");
        Return();
        return false;
    }

    // ---- Beaten bosses: one scenario id per line in legacy-progress.txt beside the save. Read and written off the main thread. ----
    private static HashSet<int> beaten = new HashSet<int>();
    private static string progressPath;
    private static Task<HashSet<int>> reading;
    private static Task writing;

    private static void Settle(NativeMatch match)
    {
        if (fight == null || match?.Game == null || match.Game.State != SabberStoneCore.Enums.State.COMPLETE || match.DebugScenario != null
            || match.Game.Player1.PlayState != SabberStoneCore.Enums.PlayState.WON || !beaten.Add(fight.Scenario)) return;
        log?.LogInfo("LEGACY beaten " + fight.Boss + " scenario=" + fight.Scenario);
        Save();
    }

    private static void LoadProgress()
    {
        if (reading != null)
        {
            if (!reading.IsCompleted) return;
            if (reading.Status == TaskStatus.RanToCompletion) { bool late = beaten.Count > 0; beaten.UnionWith(reading.Result); if (late) Save(); }
            else log?.LogWarning("LEGACY progress not read: " + reading.Exception?.GetBaseException().Message);
            reading = null;
            return;
        }
        string save = LocalLadder.Profile?.FilePath;
        if (string.IsNullOrEmpty(save)) return;
        string path = Path.Combine(Path.GetDirectoryName(save), "legacy-progress.txt");
        if (path == progressPath) return;
        beaten = new HashSet<int>();
        progressPath = path;
        reading = Task.Run(() => {
            var read = new HashSet<int>();
            if (File.Exists(path))
                foreach (string line in File.ReadAllLines(path))
                    if (int.TryParse(line.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int scenario)) read.Add(scenario);
            return read;
        });
    }

    private static void Save()
    {
        string path = progressPath;
        if (path == null || reading != null) return;
        string[] lines = beaten.OrderBy(id => id).Select(id => id.ToString(CultureInfo.InvariantCulture)).ToArray();
        void Write()
        {
            try
            {
                string next = path + ".new";
                File.WriteAllLines(next, lines);
                if (File.Exists(path)) File.Replace(next, path, null); else File.Move(next, path);
            }
            catch (Exception error) { log?.LogWarning("LEGACY progress not saved: " + error.Message); }
        }
        writing = writing == null ? Task.Run((Action)Write) : writing.ContinueWith(_ => Write());
    }
}
