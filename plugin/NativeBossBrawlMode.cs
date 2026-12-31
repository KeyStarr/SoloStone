using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Constructed-deck solo Boss Brawls (starting with The Dark Wanderer 2017, data/boss-brawls/).
// Lives inside the Tavern Brawl hub (NativeTavernBrawlHub) via synthetic linear Adventure/AdventureData/Wing/Scenario
// DBF rows whose STARTING_SUBSCENE is MISSION_DECK_PICKER (native Wild DeckPickerTrayDisplay).
// Kept separate from NativeAdventureShell / NativeRunModes so constructed boss brawls do not depend on Dungeon Crawl
// runs, buckets, treasures, or save keys.
internal static class NativeBossBrawlMode
{
    private static ManualLogSource log;
    private static readonly Dictionary<string, bool> admittedByKey = new Dictionary<string, bool>(StringComparer.Ordinal);

    private static string activeMatchId;
    private static BossBrawlDefinition activeDefinition;
    private static BossBrawlVariant activeVariant;
    private static NativeMatch activeMatch;
    private static EndGameScreen resultScreen;
    private static EndGameScreen departingScreen;
    private static string settledMatchId;
    private static AbsDeckPickerTrayDisplay pickerStarting;

    private const float EndScreenBannerWait = 8f;

    internal static bool Enabled => BossBrawlCatalog.All.Any(HasVisibleVariant);
    internal static bool OwnsMatch => activeMatchId != null;

    internal static bool IsVariantVisible(BossBrawlDefinition definition, BossBrawlVariant variant)
    {
        if (definition == null || variant == null) return false;
#if !ENGINE_SOURCE
        return false;
#elif SOLOSTONE_RELEASE
        string key = definition.Id + ":" + variant.Id;
        if (admittedByKey.TryGetValue(key, out bool cached)) return cached;
        if (!(DefLoader.Get()?.GetAllEntityDefs()?.Count > 0)) return false;
        string problem = Admit(variant);
        bool ok = problem == null;
        admittedByKey[key] = ok;
        if (!ok) log?.LogWarning("BOSS_BRAWL " + key + " hidden: " + problem);
        return ok;
#else
        return true;
#endif
    }

    internal static bool HasVisibleVariant(BossBrawlDefinition definition) =>
        definition != null && definition.Variants.Any(v => IsVariantVisible(definition, v));

    internal static string Admit(BossBrawlVariant variant)
    {
#if ENGINE_SOURCE
        foreach (string id in variant.AllCards())
        {
            SabberStoneCore.Model.Card card;
            try { card = SabberStoneCore.Model.Cards.FromId(id); }
            catch (Exception) { card = null; }
            if (card == null) return id + ": not in the engine";
            if (!card.Implemented && card.Type != SabberStoneCore.Enums.CardType.HERO) return id + ": not implemented";
            if (!ClientBridge.ClientKnowsCard(id)) return id + ": missing client definition";
        }
#endif
        return null;
    }

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        RegisterInHub();

        harmony.Patch(AccessTools.Method(typeof(AbsDeckPickerTrayDisplay), "OnPlayGameButtonReleased"),
            prefix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(PickerPlayReleased)) { priority = Priority.High });
        harmony.Patch(AccessTools.Method(typeof(GameMgr), "FindGame"),
            prefix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(FindGame)) { priority = Priority.High });
        harmony.Patch(AccessTools.Method(typeof(GameMgr), "GetPostGameSceneMode"),
            postfix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(ReturnToAdventure)) { priority = Priority.Last });

        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "Show"),
            prefix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(EndScreenShowing)),
            postfix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(EndScreenShown)));
        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "ContinueEvents"),
            prefix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(EndScreenContinueEvents)));
        foreach (string handler in new[] { "ContinueButtonPress_PrevMode", "ContinueButtonPress_Common" })
            harmony.Patch(AccessTools.Method(typeof(EndGameScreen), handler),
                prefix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(EndScreenContinue)));
        harmony.Patch(AccessTools.Method(typeof(EndGameScreen), "ShouldMakeUtilRequests", Type.EmptyTypes),
            prefix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(NoUtilRequests)));
        harmony.Patch(AccessTools.Method(typeof(GameState), nameof(GameState.HasPetEndgame)),
            prefix: new HarmonyMethod(typeof(NativeBossBrawlMode), nameof(NoPetEndgame)));
    }

    private static void RegisterInHub()
    {
        foreach (BossBrawlDefinition def in BossBrawlCatalog.All)
        {
            BossBrawlDefinition capturedDef = def;
            var variants = new List<TavernBrawlHubVariant>(def.Variants.Count);
            foreach (BossBrawlVariant variant in def.Variants)
            {
                BossBrawlVariant capturedVariant = variant;
                variants.Add(new TavernBrawlHubVariant
                {
                    Id = capturedVariant.Id,
                    ModeId = capturedVariant.Mode,
                    ScenarioId = capturedVariant.Scenario,
                    WingId = capturedVariant.Wing,
                    Name = () => capturedVariant.Name,
                    ShortName = () => ShortSubButtonName(capturedDef, capturedVariant),
                    Description = () => capturedVariant.Description,
                    CompleteBanner = () => capturedVariant.CompleteBanner,
                    ArtCard = VariantArtCard(capturedDef, capturedVariant),
                    StartingSubscene = Assets.AdventureData.Adventuresubscene.MISSION_DECK_PICKER,
                    IsVisible = () => IsVariantVisible(capturedDef, capturedVariant),
                });
            }
            NativeTavernBrawlHub.Register(new TavernBrawlHubEntry
            {
                Id = capturedDef.Id,
                AdventureId = capturedDef.Adventure,
                SortOrder = capturedDef.ChooserSortOrder > 0 ? capturedDef.ChooserSortOrder : 20,
                ChooserTemplateAdventure = capturedDef.ChooserTemplateAdventure,
                ChooserTemplateMode = capturedDef.ChooserTemplateMode,
                ChooserArtCard = capturedDef.ChooserArtCard,
                Name = () => capturedDef.Name,
                Description = () => capturedDef.Description,
                Variants = variants,
            });
        }
    }

    private static string VariantArtCard(BossBrawlDefinition def, BossBrawlVariant variant) =>
        variant?.Id == "2023-diablo4" ? (variant.Phase2?.Hero ?? def?.ChooserArtCard) : def?.ChooserArtCard;

    private static (BossBrawlDefinition Definition, BossBrawlVariant Variant)? ShownSelection
    {
        get
        {
            var config = AdventureConfig.Get();
            if (config == null) return null;
            return BossBrawlCatalog.ForSelection((int)config.GetSelectedAdventure(), (int)config.GetSelectedMode());
        }
    }

    private static string ShortSubButtonName(BossBrawlDefinition def, BossBrawlVariant variant)
    {
        string name = variant?.Name ?? string.Empty;
        string prefix = def?.Name ?? string.Empty;
        if (prefix.Length > 0 && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            string rest = name.Substring(prefix.Length).Trim(' ', '-', ':', '(', ')');
            if (rest.Length > 0) return rest;
        }
        return name;
    }

    private static bool InBossBrawlPicker =>
        SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE
        && AdventureConfig.Get()?.CurrentSubScene == Assets.AdventureData.Adventuresubscene.MISSION_DECK_PICKER
        && ShownSelection is { } shown && IsVariantVisible(shown.Definition, shown.Variant);

    private static bool PickerPlayReleased(AbsDeckPickerTrayDisplay __instance)
    {
        if (!InBossBrawlPicker) return true;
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

    private static bool FindGame(int missionId, long deckId)
    {
        var found = BossBrawlCatalog.ForScenario(missionId);
        if (found == null) return true;
        var (definition, variant) = found.Value;
        try
        {
            if (!IsVariantVisible(definition, variant))
                throw new InvalidOperationException(definition.Id + ":" + variant.Id + " is unavailable.");
            StartBossBrawl(definition, variant, deckId);
        }
        catch (Exception error) { ReportStartFailure(error); }
        return false;
    }

    private static void StartBossBrawl(BossBrawlDefinition definition, BossBrawlVariant variant, long deckId)
    {
        if (OwnsMatch) throw new InvalidOperationException("A boss brawl fight is already staged.");
        if (!ResolvePlayerDeck(deckId, out string playerHero, out List<string> playerDeck))
            throw new InvalidOperationException("Select a valid Wild deck to enter this brawl.");

        var banned = FindBannedCards(variant, playerDeck);
        if (banned.Count > 0)
        {
            SetPickerEnabled(pickerStarting, true);
            string list = string.Join(", ", banned);
            Notice(variant.Name, LocalUiText.Format("boss-brawl.banned-cards",
                "Your deck contains cards banned in this brawl: {0}. Remove them or pick another deck.", list));
            return;
        }

        int seed = Environment.TickCount & 0x7fffffff;
        EncounterSpec encounter = BuildEncounterSpec(definition, variant, playerHero, playerDeck);
        NativeMatch prepared = ClientBridge.PrepareRunMatch(encounter, seed);
        DebugScenario scenario = null;
#if !SOLOSTONE_RELEASE
        scenario = DebugScenario.Read(null, message => log?.LogWarning(message), ClientBridge.ClientKnowsCard,
            DebugScenario.RunId, NativeTestControl.DiagnosticsEnabled);
#endif
        activeDefinition = definition;
        activeVariant = variant;
        activeMatch = prepared;
        activeMatchId = "boss-brawl:" + definition.Id + ":" + variant.Id + ":" + Guid.NewGuid().ToString("N");
        resultScreen = null;
        departingScreen = null;
        LocalLadder.ClearSettledArenaMatch();
        log?.LogInfo("BOSS_BRAWL start " + activeMatchId + " hero=" + playerHero + " deck=" + playerDeck.Count + " seed=" + seed);
        ClientBridge.StartRunMatch(prepared, activeMatchId, scenario);
    }

    private static bool ResolvePlayerDeck(long deckId, out string hero, out List<string> cards)
    {
        hero = null;
        cards = null;
        LocalDeck local = NativeUIProbe.ResolveDeck(deckId);
        if (local != null && !string.IsNullOrEmpty(local.Hero) && local.CardIds?.Count > 0)
        {
            hero = local.Hero;
            cards = local.CardIds.ToList();
            return true;
        }
        CollectionDeck native = CollectionManager.Get()?.GetDeck(deckId);
        if (native != null && !string.IsNullOrEmpty(native.HeroCardID))
        {
            var ids = native.GetCardsWithCardID();
            if (ids != null && ids.Count > 0)
            {
                hero = NativeUIProbe.NativeBaseHero(native);
                cards = ids.ToList();
                return true;
            }
        }
        return false;
    }

    internal static List<string> FindBannedCards(BossBrawlVariant variant, IEnumerable<string> deckCardIds)
    {
        var result = new List<string>();
        if (variant?.BannedCards == null || variant.BannedCards.Count == 0 || deckCardIds == null) return result;
        var banned = new HashSet<string>(variant.BannedCards, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in deckCardIds)
        {
            if (string.IsNullOrEmpty(id)) continue;
            string canonical = id.StartsWith("CORE_", StringComparison.Ordinal) ? id.Substring(5) : id;
            if (!banned.Contains(id) && !banned.Contains(canonical)) continue;
            if (!seen.Add(canonical)) continue;
            string label = CardDisplayName(id);
            result.Add(label);
        }
        return result;
    }

    private static string CardDisplayName(string cardId)
    {
#if ENGINE_SOURCE
        try { return SabberStoneCore.Model.Cards.FromId(cardId)?.Name ?? cardId; }
        catch (Exception) { }
#endif
        return cardId;
    }

    private static EncounterSpec BuildEncounterSpec(BossBrawlDefinition definition, BossBrawlVariant variant,
        string playerHero, List<string> playerDeck)
    {
        string variantKey = definition.Id + ":" + variant.Id;
        var profile = NativeUIProbe.RewardProfile ?? LocalLadder.Profile;
        (int Health, string Soulstone) checkpoint = variant.PersistentBossHealth && profile != null
            ? profile.GetBossBrawlCheckpoint(variantKey)
            : (0, null);
        bool resumingPhase2 = checkpoint.Health > 0 && variant.Phase2 != null;
        var phase = resumingPhase2 ? variant.Phase2 : variant.Phase1;
        var spec = new EncounterSpec
        {
            PlayerHero = playerHero,
            PlayerDeck = playerDeck,
            PlayerStartingMana = variant.PlayerStartingMana,
            NpcHero = phase.Hero,
            NpcHeroPower = phase.HeroPower,
            NpcDeck = phase.Deck.ToList(),
            NpcStartingHealth = phase.Health,
            NpcStartingMana = variant.BossStartingMana,
            NpcCoin = variant.BossCoin,
            FirstPlayer = variant.PlayerFirst ? 1 : (int?)null,
            ForceFirstPlayer = variant.PlayerFirst,
            MissionId = variant.Scenario,
            BoardId = variant.Board,
            NpcCardBack = variant.BossCardBack,
#if ENGINE_SOURCE
            PreOpeningSetup = game =>
            {
                if (definition.Id == "dark-wanderer" && variant.Id == "2017-classic")
                    SabberStoneCore.CardSets.Client.Adventures.DarkWandererRules.Setup2017Encounter(
                        game, variant.Phase2?.Deck);
                else if (definition.Id == "dark-wanderer" && variant.Id == "2023-diablo4")
                    SabberStoneCore.CardSets.Client.Adventures.DarkWanderer2023Rules.Setup2023Encounter(
                        game,
                        resumingPhase2 ? checkpoint.Health : (int?)null,
                        resumingPhase2 ? checkpoint.Soulstone : null);
            },
#endif
        };
        return spec;
    }

    private static void ReportStartFailure(Exception error)
    {
        log?.LogError("BOSS_BRAWL fight not started: " + error);
        SetPickerEnabled(pickerStarting, true);
        var active = UnityEngine.Object.FindFirstObjectByType<DeckPickerTrayDisplay>();
        if (active != null) SetPickerEnabled(active, true);
        Notice(ShownSelection?.Variant.Name ?? "The Dark Wanderer",
            "The fight could not start. Select Play to try again.");
    }

    private static void Notice(string header, string text)
    {
        var info = new AlertPopup.PopupInfo
        {
            m_id = "solostone.bossbrawl.notice",
            m_headerText = header,
            m_text = text,
            m_responseDisplay = AlertPopup.ResponseDisplay.OK,
        };
        DialogManager.Get()?.ShowPopup(info);
    }

    // ---- End-game presentation & settlement ----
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

    private static void TrySettleWin(bool victory)
    {
        if (activeDefinition == null || activeVariant == null) return;
        string matchId = activeMatchId;
        if (matchId == null || matchId == settledMatchId) return;
        try
        {
            var profile = NativeUIProbe.RewardProfile ?? LocalLadder.Profile;
            if (profile == null) return;
            bool debug = activeMatch?.DebugScenario != null;
            string variantKey = activeDefinition.Id + ":" + activeVariant.Id;
            if (victory)
            {
                bool secretLevel = false;
#if ENGINE_SOURCE
                if (activeDefinition.Id == "dark-wanderer" && activeVariant.Id == "2017-classic" && activeMatch?.Game != null)
                    secretLevel = SabberStoneCore.CardSets.Client.Adventures.DarkWandererRules.EnteredSecretCowLevel(activeMatch.Game);
#endif
                profile.RecordBossBrawlWin(variantKey, secretLevel: secretLevel, debug: debug);
                settledMatchId = matchId;
                NativeCrafting.RefreshProfileDust(profile);
                NativeUIProbe.RefreshCosmetics(notifyPetXp: false);
                log?.LogInfo("BOSS_BRAWL settled win " + variantKey + " secretLevel=" + secretLevel + " debug=" + debug);
            }
            else if (activeVariant.PersistentBossHealth && !debug)
            {
#if ENGINE_SOURCE
                if (activeDefinition.Id == "dark-wanderer" && activeVariant.Id == "2023-diablo4" && activeMatch?.Game != null
                    && SabberStoneCore.CardSets.Client.Adventures.DarkWanderer2023Rules.IsPhase2(activeMatch.Game))
                {
                    int remaining = SabberStoneCore.CardSets.Client.Adventures.DarkWanderer2023Rules.RemainingDiabloHealth(activeMatch.Game);
                    if (remaining > 0)
                    {
                        var pool = SabberStoneCore.CardSets.Client.Adventures.DarkWanderer2023Rules.SoulstonePool;
                        string previous = profile.GetBossBrawlCheckpoint(variantKey).Soulstone;
                        string soulstone = previous;
                        if (SabberStoneCore.CardSets.Client.Adventures.DarkWanderer2023Rules.SoulCaptured(activeMatch.Game)
                            || string.IsNullOrEmpty(soulstone))
                        {
                            int idx = (Environment.TickCount & 0x7fffffff) % pool.Count;
                            soulstone = pool[idx];
                        }
                        profile.SaveBossBrawlCheckpoint(variantKey, remaining, soulstone);
                        log?.LogInfo("BOSS_BRAWL saved checkpoint " + variantKey + " hp=" + remaining + " soulstone=" + soulstone);
                    }
                }
#endif
                settledMatchId = matchId;
            }
        }
        catch (Exception error)
        {
            log?.LogWarning("BOSS_BRAWL settlement failed: " + error.Message);
        }
    }

    internal static void Draw()
    {
        if (!InBossBrawlPicker) return;
        var shown = ShownSelection;
        if (shown == null || !shown.Value.Variant.PersistentBossHealth) return;
        var profile = NativeUIProbe.RewardProfile ?? LocalLadder.Profile;
        if (profile == null) return;
        string variantKey = shown.Value.Definition.Id + ":" + shown.Value.Variant.Id;
        var checkpoint = profile.GetBossBrawlCheckpoint(variantKey);
        if (checkpoint.Health <= 0) return;

        string soulstoneLabel = string.IsNullOrEmpty(checkpoint.Soulstone) ? "" : " — " + CardDisplayName(checkpoint.Soulstone);
        string banner = LocalUiText.Format("boss-brawl.checkpoint-banner",
            "Diablo Checkpoint: {0}/150 HP{1}", checkpoint.Health, soulstoneLabel);
        string resetLabel = LocalUiText.Get("boss-brawl.reset-boss", "Reset Boss");

        float width = Math.Min(480f, Screen.width * 0.48f);
        float height = 30f;
        float x = Math.Max(12f, Screen.width - width - 92f);
        float y = Screen.height - height - 6f;
        GUI.Box(new Rect(x, y, width, height), string.Empty);
        GUI.Label(new Rect(x + 10f, y + 5f, width - 114f, 22f), banner);
        if (GUI.Button(new Rect(x + width - 100f, y + 3f, 92f, 24f), resetLabel))
        {
            profile.ClearBossBrawlCheckpoint(variantKey);
            log?.LogInfo("BOSS_BRAWL cleared checkpoint " + variantKey);
        }
    }

    private static void EndScreenShown(EndGameScreen __instance)
    {
        if (!OwnsMatch || __instance?.m_hitbox == null) return;
        resultScreen = __instance;
        TrySettleWin(__instance is VictoryScreen);
        float shownAt = Time.realtimeSinceStartup;
        var bannerShown = AccessTools.Field(typeof(EndGameScreen), "m_haveShownTwoScoop");
        __instance.m_hitbox.AddEventListener(UIEventType.RELEASE, _ =>
        {
            bool banner = bannerShown == null || (bool)bannerShown.GetValue(__instance);
            if (banner || Time.realtimeSinceStartup - shownAt > EndScreenBannerWait) EndScreenContinue(__instance);
        });
        log?.LogInfo("BOSS_BRAWL end screen shown");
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
        TrySettleWin(__instance is VictoryScreen);
        var match = activeMatch;
        int? returnAdventure = activeDefinition?.Adventure;
        int? returnMode = activeVariant?.Mode;
        ClearActiveMatch();
        ClientBridge.ReleaseMatch(match);
        LocalLadder.RewardPresentationComplete();
        log?.LogInfo("BOSS_BRAWL end screen continued: returning to Tavern Brawl hub");
        NativeTavernBrawlHub.Open(returnAdventure, returnMode);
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
        activeDefinition = null;
        activeVariant = null;
        activeMatch = null;
        resultScreen = null;
        departingScreen = null;
    }
}
