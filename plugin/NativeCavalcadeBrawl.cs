using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using SabberStoneCore.Enums;
using UnityEngine;

// A Cavalcade of Brawls! (100th Tavern Brawl; 8 non-Warrior classes — Warrior / Banana Brawl! excluded).
// Registered in NativeTavernBrawlHub with StartingSubscene = ADVENTURER_PICKER (GuestHeroPickerTrayDisplay) so each
// of the 8 classes shows its paired classic Tavern Brawl name, rules, and completion status cleanly, with Warrior omitted.
internal static class NativeCavalcadeBrawl
{
    internal const int CavalcadeAdventureId = 1890510;
    private const int CavalcadeWingId = 1890511;
    private const int CavalcadeScenarioId = 1890512;
    private const float EndScreenBannerWait = 8f;

    private static ManualLogSource log;
    private static readonly System.Random random = new System.Random();

    private sealed class ClassBrawlInfo
    {
        internal readonly CardClass Class;
        internal readonly string ClassName;
        internal readonly string HeroCardId;
        internal readonly string BrawlKey;
        internal readonly string DefaultTitle;
        internal readonly string DefaultRules;

        internal ClassBrawlInfo(CardClass cls, string className, string heroCardId, string brawlKey, string title, string rules)
        {
            Class = cls; ClassName = className; HeroCardId = heroCardId;
            BrawlKey = brawlKey; DefaultTitle = title; DefaultRules = rules;
        }
    }

    private static readonly ClassBrawlInfo[] Classes = {
        new ClassBrawlInfo(CardClass.DRUID, "DRUID", "HERO_06", "druid",
            "Idols of Azeroth",
            "Your deck is 30 Raven Idols. Choose One to Discover a minion or a spell every turn!"),
        new ClassBrawlInfo(CardClass.HUNTER, "HUNTER", "HERO_05", "hunter",
            "Randomonium",
            "Receive a random Hunter deck. At the start of each turn, the Mana costs of cards in your hand are randomized!"),
        new ClassBrawlInfo(CardClass.MAGE, "MAGE", "HERO_08", "mage",
            "Too Many Portals!",
            "Your deck is packed with Unstable Portals and random Mage spells. Pull discounted minions from across Azeroth!"),
        new ClassBrawlInfo(CardClass.PALADIN, "PALADIN", "HERO_04", "paladin",
            "'Servant of Yogg-Saron' Tryouts",
            "Your deck is full of random minions. Whenever you play a minion, it casts a random spell at random targets!"),
        new ClassBrawlInfo(CardClass.PRIEST, "PRIEST", "HERO_09", "priest",
            "Cloneball!",
            "Four copies each of seven random Legendaries, plus Offensive Play on turns 1, 3, and 5 to discount them by (3)!"),
        new ClassBrawlInfo(CardClass.ROGUE, "ROGUE", "HERO_03", "rogue",
            "Valeera's Bag of Burgled Spells",
            "Your deck is 30 random spells from every class. Whenever you cast a spell, summon a random minion of the same Cost!"),
        new ClassBrawlInfo(CardClass.SHAMAN, "SHAMAN", "HERO_02", "shaman",
            "Party Portals!",
            "Start with a Mediva who reduces your Portals' Cost by (1), and fill the board with Karazhan and Party Portals!"),
        new ClassBrawlInfo(CardClass.WARLOCK, "WARLOCK", "HERO_07", "warlock",
            "ShiftCon",
            "Twenty copies of Shifter Zerus plus ten random Warlock spells. Every turn your Shifters transform into new minions!"),
    };

    private static string activeMatchId;
    private static string activeRewardId;
    private static string activePlayerClass;
    private static int activeSeed;
    private static NativeMatch activeMatch;
    private static EndGameScreen resultScreen;
    private static EndGameScreen departingScreen;
    private static string settledMatchId;
    private static TavernBrawlMatchXp? settledXp;
    private static bool conceded;
    private static AbsDeckPickerTrayDisplay pickerStarting;

    internal static bool OwnsMatch => activeMatchId != null;

    internal static bool Enabled
    {
        get
        {
#if !ENGINE_SOURCE
            return false;
#elif SOLOSTONE_RELEASE
            if (admitted.HasValue) return admitted.Value;
            if (!(DefLoader.Get()?.GetAllEntityDefs()?.Count > 0)) return false;
            admitted = Admit() == null;
            if (!admitted.Value) log?.LogWarning("CAVALCADE hidden: " + Admit());
            return admitted.Value;
#else
            return true;
#endif
        }
    }
#if SOLOSTONE_RELEASE
    private static bool? admitted;
#endif

    private static readonly string[] RequiredBrawlCards = {
        "LOE_115", "GVG_003", "OG_123",
        "KAR_073", "KAR_075", "KAR_076", "KAR_077", "KAR_091",
        "KARA_13_15", "KARA_13_16", "KARA_13_17", "KARA_13_19", "KARA_13_20", "KARA_13_22", "KARA_13_23",
        "TB_KaraPortal_001", "TB_KaraPortals_003",
        "TB_Superfriends001", "TB_Superfriends001e", "TB_Superfriends002e",
        "TB_YoggServant_Enchant", "TB_100th_001", "TB_RandomHand_ench",
    };

    internal static string Admit()
    {
#if ENGINE_SOURCE
        foreach (string id in RequiredBrawlCards)
        {
            SabberStoneCore.Model.Card card;
            try { card = SabberStoneCore.Model.Cards.FromId(id); }
            catch (Exception) { card = null; }
            if (card == null) return id + ": not in the engine";
            if (!card.Implemented) return id + ": not implemented";
            if (!ClientBridge.ClientKnowsCard(id)) return id + ": missing client definition";
        }
#endif
        return null;
    }

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;

        NativeTavernBrawlHub.Register(new TavernBrawlHubEntry
        {
            Id = TavernBrawlAchievements.CavalcadeMode,
            AdventureId = CavalcadeAdventureId,
            SortOrder = 10,
            ChooserArtCard = "GVG_003",
            Name = () => LocalUiText.Get("tavern-brawl.cavalcade.name", "A Cavalcade of Brawls!"),
            Description = () => LocalUiText.Get("tavern-brawl.cavalcade.description",
                "Pick one of eight classes to play its signature classic Tavern Brawl against a random opponent Brawl!"),
            Variants = new[]
            {
                new TavernBrawlHubVariant
                {
                    Id = "standard",
                    ModeId = 1,
                    ScenarioId = CavalcadeScenarioId,
                    WingId = CavalcadeWingId,
                    Name = () => LocalUiText.Get("tavern-brawl.cavalcade.name", "A Cavalcade of Brawls!"),
                    ShortName = () => LocalUiText.Get("tavern-brawl.cavalcade.short", "8 Classic Brawls"),
                    Description = () => LocalUiText.Get("tavern-brawl.cavalcade.description",
                        "Pick one of eight classes to play its signature classic Tavern Brawl against a random opponent Brawl!"),
                    CompleteBanner = () => LocalUiText.Get("tavern-brawl.cavalcade.complete", "Master of Brawls!"),
                    ArtCard = "GVG_003",
                    StartingSubscene = Assets.AdventureData.Adventuresubscene.ADVENTURER_PICKER,
                    IsVisible = () => Enabled,
                    GuestHeroes = BuildGuestHeroes,
                }
            }
        });

        harmony.Patch(AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "OnPlayGameButtonReleased"),
            prefix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(PickerPlayReleased)) { priority = Priority.High });
        harmony.Patch(AccessTools.Method(typeof(GameMgr), "FindGameWithHero"),
            prefix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(FindGameWithHero)) { priority = Priority.High });
        harmony.Patch(AccessTools.Method(typeof(GameMgr), "GetPostGameSceneMode"),
            postfix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(ReturnToAdventure)) { priority = Priority.Last });

        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "Show"),
            prefix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(EndScreenShowing)),
            postfix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(EndScreenShown)));
        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "ContinueEvents"),
            prefix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(EndScreenContinueEvents)));
        foreach (string handler in new[] { "ContinueButtonPress_PrevMode", "ContinueButtonPress_Common" })
            harmony.Patch(AccessTools.Method(typeof(EndGameScreen), handler),
                prefix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(EndScreenContinue)));
        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "ShouldMakeUtilRequests", System.Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(NoUtilRequests)));
        harmony.Patch(AccessTools.Method(typeof(GameState), nameof(GameState.HasPetEndgame)),
            prefix: new HarmonyMethod(typeof(NativeCavalcadeBrawl), nameof(NoPetEndgame)));
    }

    internal static void MarkConceded()
    {
        if (OwnsMatch) conceded = true;
    }

    private static IReadOnlyList<TavernBrawlGuestHero> BuildGuestHeroes()
    {
        var list = new List<TavernBrawlGuestHero>(Classes.Length);
        int order = 0;
        foreach (ClassBrawlInfo info in Classes)
        {
            order++;
            ClassBrawlInfo captured = info;
            list.Add(new TavernBrawlGuestHero
            {
                CardId = captured.HeroCardId,
                SortOrder = order,
                Name = () => LocalUiText.Get("tavern-brawl.cavalcade." + captured.BrawlKey + ".title", captured.DefaultTitle),
                ShortName = () => LocalUiText.Get("tavern-brawl.cavalcade." + captured.BrawlKey + ".title", captured.DefaultTitle),
                FlavorText = () =>
                {
                    string rules = LocalUiText.Get("tavern-brawl.cavalcade." + captured.BrawlKey + ".rules", captured.DefaultRules);
                    var profile = NativeUIProbe.RewardProfile ?? LocalLadder.Profile;
                    bool won = profile != null && TavernBrawlAchievements.ClassWins(profile.FeatsSnapshot(),
                        TavernBrawlAchievements.CavalcadeMode, captured.ClassName) > 0;
                    if (!won) return rules;
                    string tag = LocalUiText.Get("tavern-brawl.cavalcade.cleared-tag", "Completed");
                    return rules + "\n\n[" + tag + "]";
                }
            });
        }
        return list;
    }

    private static bool InCavalcadePicker =>
        Enabled && SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE
        && AdventureConfig.Get()?.CurrentSubScene == Assets.AdventureData.Adventuresubscene.ADVENTURER_PICKER
        && (int)(AdventureConfig.Get()?.GetSelectedAdventure() ?? 0) == CavalcadeAdventureId;

    private static bool PickerPlayReleased(AbsDeckPickerTrayDisplay __instance)
    {
        if (!InCavalcadePicker) return true;
        SetPickerEnabled(__instance, false);
        pickerStarting = __instance;
        try { AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "PlayGame").Invoke(__instance, null); }
        catch (Exception error) { ReportStartFailure(error); }
        finally { pickerStarting = null; }
        return false;
    }

    private static void SetPickerEnabled(AbsDeckPickerTrayDisplay picker, bool enabled)
    {
        if (picker == null) return;
        AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetPlayButtonEnabled")?.Invoke(picker, new object[] { enabled });
        AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "SetHeroButtonsEnabled")?.Invoke(picker, new object[] { enabled });
    }

    private static bool FindGameWithHero(int missionId, int heroCardDbId)
    {
        if (missionId != CavalcadeScenarioId) return true;
        try
        {
            if (!Enabled) throw new InvalidOperationException("A Cavalcade of Brawls! is unavailable.");
            string heroCardId = GameUtils.TranslateDbIdToCardId(heroCardDbId, false);
            ClassBrawlInfo picked = Classes.FirstOrDefault(c => string.Equals(c.HeroCardId, heroCardId, StringComparison.Ordinal));
            if (picked == null) throw new InvalidOperationException("Unsupported Cavalcade hero: " + heroCardId);
            StartMatch(picked);
        }
        catch (Exception error) { ReportStartFailure(error); }
        return false;
    }

    private static void StartMatch(ClassBrawlInfo playerInfo)
    {
        if (OwnsMatch) throw new InvalidOperationException("A Cavalcade of Brawls! match is already staged.");
#if ENGINE_SOURCE
        int seed = Environment.TickCount & 0x7fffffff;
        if (seed == 0) seed = 1;
        var rng = new System.Random(seed);
        ClassBrawlInfo npcInfo = Classes[random.Next(Classes.Length)];
        List<string> playerDeck = SabberStoneCore.CardSets.Client.Adventures.CavalcadeBrawlRules.BuildDeck(
            playerInfo.Class, rng, ClientBridge.ClientKnowsCard);
        List<string> npcDeck = SabberStoneCore.CardSets.Client.Adventures.CavalcadeBrawlRules.BuildDeck(
            npcInfo.Class, rng, ClientBridge.ClientKnowsCard);

        string npcTitle = LocalUiText.Get("tavern-brawl.cavalcade." + npcInfo.BrawlKey + ".title", npcInfo.DefaultTitle);
        var spec = new EncounterSpec
        {
            PlayerHero = playerInfo.HeroCardId,
            PlayerDeck = playerDeck,
            NpcHero = npcInfo.HeroCardId,
            NpcDeck = npcDeck,
            NpcName = npcTitle,
            NpcCoin = true,
            MissionId = CavalcadeScenarioId,
            PreOpeningSetup = game => SabberStoneCore.CardSets.Client.Adventures.CavalcadeBrawlRules.SetupEncounter(
                game, playerInfo.Class, npcInfo.Class),
        };

        NativeMatch prepared = ClientBridge.PrepareRunMatch(spec, seed);
        DebugScenario scenario = null;
#if !SOLOSTONE_RELEASE
        scenario = DebugScenario.Read(null, message => log?.LogWarning(message), ClientBridge.ClientKnowsCard,
            DebugScenario.RunId, NativeTestControl.DiagnosticsEnabled);
#endif
        string rewardGuid = Guid.NewGuid().ToString("D");
        activeMatchId = "tavern-brawl:cavalcade:" + playerInfo.BrawlKey + ":" + rewardGuid;
        activeRewardId = rewardGuid;
        activePlayerClass = playerInfo.ClassName;
        activeSeed = seed;
        activeMatch = prepared;
        resultScreen = null;
        departingScreen = null;
        settledXp = null;
        conceded = false;
        LocalLadder.ClearSettledArenaMatch();
        log?.LogInfo("CAVALCADE start " + activeMatchId + " player=" + playerInfo.ClassName + " npc=" + npcInfo.ClassName + " seed=" + seed);
        ClientBridge.StartRunMatch(prepared, activeMatchId, scenario);
#else
        throw new InvalidOperationException("Engine source is required for A Cavalcade of Brawls!");
#endif
    }

    private static void ReportStartFailure(Exception error)
    {
        log?.LogError("CAVALCADE match not started: " + error);
        SetPickerEnabled(pickerStarting, true);
        var active = GuestHeroPickerTrayDisplay.Get();
        if (active != null) SetPickerEnabled(active, true);
        var info = new AlertPopup.PopupInfo
        {
            m_id = "solostone.cavalcade.notice",
            m_headerText = LocalUiText.Get("tavern-brawl.cavalcade.name", "A Cavalcade of Brawls!"),
            m_text = LocalUiText.Get("tavern-brawl.start-failed", "The match could not start. Select Play to try again."),
            m_responseDisplay = AlertPopup.ResponseDisplay.OK,
        };
        DialogManager.Get()?.ShowPopup(info);
    }

    private static void EndScreenShowing(EndGameScreen __instance)
    {
        if (!OwnsMatch) return;
        foreach (string ready in new[] { "m_netCacheReady", "m_achievesReady", "m_rewardsLoaded" })
            AccessTools.Field(typeof(EndGameScreen), ready).SetValue(__instance, true);
        foreach (string none in new[] { "m_shouldShowRankChange", "m_shouldShowRankedCardBackProgress", "m_shouldShowRewardXpGains" })
            AccessTools.Field(typeof(EndGameScreen), none).SetValue(__instance, false);
    }

    private static bool NoUtilRequests(ref bool __result)
    {
        if (!OwnsMatch) return true;
        __result = false;
        return false;
    }

    private static bool NoPetEndgame(ref bool __result)
    {
        if (!OwnsMatch) return true;
        __result = false;
        return false;
    }

    internal static string MatchXpHero =>
        settledXp is { } xp && xp.ClassXpAfter > xp.ClassXpBefore ? xp.Hero : null;

    internal static bool PresentMatchXp()
    {
        TrySettle(EndGameScreen.Get());
        if (!(settledXp is { } xp) || xp.ClassXpAfter <= xp.ClassXpBefore || string.IsNullOrEmpty(xp.Hero))
            return false;
        try { return NativeUIProbe.PublishHeroXp(xp.Hero, xp.ClassXpBefore, xp.ClassXpAfter); }
        catch (Exception error) { log?.LogWarning("CAVALCADE hero XP display: " + error.Message); return false; }
    }

    private static void TrySettle(EndGameScreen screen)
    {
        string matchId = activeMatchId;
        if (matchId == null || matchId == settledMatchId || activeMatch?.Game == null) return;
        try
        {
            var profile = NativeUIProbe.RewardProfile ?? LocalLadder.Profile;
            if (profile == null) return;
            bool debug = activeMatch.DebugScenario != null;
            var outcome = MatchOutcome.From(activeMatch.Game, conceded);
            string result = outcome.Result ?? (screen is VictoryScreen ? "Won" : "Lost");
            int rollSeed = LocalEconomy.RewardRollSeed(activeRewardId, activeSeed);
            LocalReward reward = profile.RecordTavernBrawlMatch(
                TavernBrawlAchievements.CavalcadeMode,
                activePlayerClass,
                result,
                outcome.Turns,
                outcome.Conceded,
                activeMatch.RewardFacts,
                rollSeed,
                out TavernBrawlMatchXp xp,
                debug: debug);
            settledMatchId = matchId;
            settledXp = xp;
            NativeShop.RefreshGold(true);
            NativeCrafting.RefreshProfileDust(profile);
            NativeUIProbe.RefreshCosmetics(notifyPetXp: false);
            NativeUIProbe.RefreshCoreProgression();
            if (reward.Gold > 0 || reward.Dust > 0)
            {
                string payout = LocalUiText.Format("tavern-brawl.payout",
                    "Brawl Reward: +{0} Gold, +{1} Dust", reward.Gold, reward.Dust);
                UIStatus.Get()?.AddInfo(payout);
            }
            log?.LogInfo("CAVALCADE settled " + matchId + " class=" + activePlayerClass
                + " result=" + result + " turns=" + outcome.Turns + " gold=" + reward.Gold + " dust=" + reward.Dust
                + " xp=" + (xp.ClassXpAfter - xp.ClassXpBefore) + " debug=" + debug);
        }
        catch (Exception error)
        {
            log?.LogWarning("CAVALCADE settlement failed: " + error.Message);
        }
    }

    private static void EndScreenShown(EndGameScreen __instance)
    {
        if (!OwnsMatch || __instance?.m_hitbox == null) return;
        resultScreen = __instance;
        TrySettle(__instance);
        float shownAt = Time.realtimeSinceStartup;
        var bannerShown = AccessTools.Field(typeof(EndGameScreen), "m_haveShownTwoScoop");
        __instance.m_hitbox.AddEventListener(UIEventType.RELEASE, _ =>
        {
            bool banner = bannerShown == null || (bool)bannerShown.GetValue(__instance);
            if (banner || Time.realtimeSinceStartup - shownAt > EndScreenBannerWait) EndScreenContinue(__instance);
        });
        log?.LogInfo("CAVALCADE end screen shown");
    }

    private static bool EndScreenContinueEvents(ref bool __result)
    {
        if (!OwnsMatch) return true;
        __result = false;
        return EndScreenContinue(resultScreen);
    }

    private static bool EndScreenContinue(EndGameScreen __instance)
    {
        if (ReferenceEquals(departingScreen, __instance)) return false;
        if (!OwnsMatch || (resultScreen != null && !ReferenceEquals(resultScreen, __instance))) return true;
        departingScreen = __instance;
        TrySettle(__instance);
        bool heroXpChanged = settledXp is { } xp && xp.ClassXpAfter > xp.ClassXpBefore;
        var match = activeMatch;
        ClearActiveMatch();
        if (heroXpChanged)
        {
            try { NativeUIProbe.PublishProfileHeroLevels(); }
            catch (Exception error) { log?.LogWarning("CAVALCADE hero levels refresh: " + error.Message); }
        }
        ClientBridge.ReleaseMatch(match);
        LocalLadder.RewardPresentationComplete();
        log?.LogInfo("CAVALCADE end screen continued: returning to Cavalcade hero picker");
        NativeTavernBrawlHub.Open(CavalcadeAdventureId, 1, Assets.AdventureData.Adventuresubscene.ADVENTURER_PICKER);
        return false;
    }

    private static void ReturnToAdventure(ref SceneMgr.Mode __result)
    {
        if (!OwnsMatch) return;
        __result = SceneMgr.Mode.ADVENTURE;
    }

    private static void ClearActiveMatch()
    {
        activeMatchId = null;
        activeRewardId = null;
        activePlayerClass = null;
        activeSeed = 0;
        activeMatch = null;
        resultScreen = null;
        departingScreen = null;
        settledXp = null;
        conceded = false;
    }
}
