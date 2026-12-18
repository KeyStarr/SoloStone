using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Shared native Solo Adventures chooser & run-screen shell for restored solo Tavern Brawls (issue #5: League of Explorers:
// Revived! #3, Blackrock Crash #1, Road to Northrend #2, Doom in the Tomb #4).
//
// In the 37.2.0 client, those four adventures retain their ADVENTURE, ADVENTURE_DATA and WING rows (mode 5 = DUNGEON_CRAWL)
// but have empty AdventureDefPrefab / AdventureSubDefPrefab strings, so AdventureDefCache filters them out before
// ShouldDisplayAdventure runs. This helper hydrates the in-memory DBF records using Dungeon Run's installed prefabs as
// templates, strips inherited Dungeon Run banners/quotes from the separate cloned instances, synthesizes missing Scenario
// records (so WingDbfRecord.DungeonCrawlBosses and GameMgr's mission switch work natively), populates fixed-hero pre-run
// trays (SkipHeroSelect), and applies runtime portrait fallbacks from installed card defs (e.g. Terraviss -> ULDA_BOSS_10h).
internal static class NativeAdventureShell
{
    private const int TemplateAdventureId = 414; // Dungeon Run (LOOT)
    private const int TemplateModeId = 5;        // DUNGEON_CRAWL

    private static ManualLogSource log;
    private static readonly HashSet<int> hydratedAdventures = new HashSet<int>();
    private static readonly Dictionary<string, string> portraitFallbacks = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture> cachedFallbackTextures = new Dictionary<string, Texture>(StringComparer.Ordinal);
    private static readonly List<DefLoader.DisposableCardDef> pinnedFallbackDefs = new List<DefLoader.DisposableCardDef>();
    private static readonly HashSet<string> failedFallbacks = new HashSet<string>(StringComparer.Ordinal);

    private static FieldInfo fieldIsRunActive, fieldPlayerHeroData, fieldHeroHealth;
    private static MethodInfo methodShouldShowRunCompleted, methodSetUpHeroPortrait, methodSetHeroPower, methodSetUpDeckList;

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        RebuildPortraitFallbackTable();

        harmony.Patch(AccessTools.Method(typeof(AdventureScene), "Awake"),
            prefix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(BeforeAdventureSceneAwake)));
        harmony.Patch(AccessTools.Method(typeof(AdventureDef), nameof(AdventureDef.Init)),
            postfix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(AfterAdventureDefInit)));
        harmony.Patch(AccessTools.Method(typeof(AdventureSubDef), nameof(AdventureSubDef.Init)),
            postfix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(AfterAdventureSubDefInit)));

        try
        {
            var initSave = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "InitializeFromGameSaveData");
            fieldIsRunActive = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_isRunActive");
            fieldPlayerHeroData = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_playerHeroData");
            fieldHeroHealth = AccessTools.Field(typeof(AdventureDungeonCrawlDisplay), "m_heroHealth");
            methodShouldShowRunCompleted = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "ShouldShowRunCompletedScreen");
            methodSetUpHeroPortrait = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "SetUpHeroPortrait");
            methodSetHeroPower = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "SetHeroPower");
            methodSetUpDeckList = AccessTools.Method(typeof(AdventureDungeonCrawlDisplay), "SetUpDeckList");
            if (initSave != null)
            {
                harmony.Patch(initSave, postfix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(AfterDungeonCrawlInitSaveData)));
                ClientChecks.NoteSelfAdapting(initSave);
            }
        }
        catch (Exception error) { log?.LogWarning("RUNMODE shell fixed-hero tray hook unavailable: " + error.Message); }

        try
        {
            var updatePortrait = AccessTools.Method(typeof(Actor), "UpdatePortraitTexture");
            if (updatePortrait != null)
            {
                harmony.Patch(updatePortrait, postfix: new HarmonyMethod(typeof(NativeAdventureShell), nameof(ApplyBossPortraitFallback)));
                ClientChecks.NoteSelfAdapting(updatePortrait);
            }
        }
        catch (Exception error) { log?.LogWarning("RUNMODE shell portrait fallback hook unavailable: " + error.Message); }

        SuppressMatVo(harmony, typeof(AdventureDungeonCrawlPlayMat), "PlayNextBossVO", "PlaySelectedOptionVO",
            "PlayTreasureOfferVO", "PlayLootPackOfferVO", "PlayHeroPowerOfferVO", "PlayDeckOfferVO");
        SuppressMatVo(harmony, typeof(AdventureDungeonCrawlDisplay), "PlayRewardSelectVO");
    }

    private static void SuppressMatVo(Harmony harmony, Type targetType, params string[] methodNames)
    {
        var prefix = new HarmonyMethod(typeof(NativeAdventureShell), nameof(SuppressHydratedRunVo));
        foreach (string name in methodNames)
        {
            try
            {
                MethodInfo method = AccessTools.Method(targetType, name);
                if (method == null) continue;
                harmony.Patch(method, prefix: prefix);
                ClientChecks.NoteSelfAdapting(method);
            }
            catch (Exception error) { log?.LogWarning("RUNMODE shell VO suppress hook failed (" + targetType.Name + "." + name + "): " + error.Message); }
        }
    }

    private static bool SuppressHydratedRunVo()
    {
        try
        {
            AdventureConfig config = AdventureConfig.Get();
            return config == null || !hydratedAdventures.Contains((int)config.GetSelectedAdventure());
        }
        catch { return true; }
    }

    private static void RebuildPortraitFallbackTable()
    {
        portraitFallbacks.Clear();
        foreach (RunDefinition def in RunCatalog.All)
            foreach (RunBoss boss in def.Bosses)
                if (!string.IsNullOrEmpty(boss.HeroSkin) && !string.Equals(boss.HeroSkin, boss.Hero, StringComparison.Ordinal))
                    portraitFallbacks[boss.Hero] = boss.HeroSkin;
    }

    private static void BeforeAdventureSceneAwake() => EnsureRegistered();

    // Idempotent: populates missing AdventureDefPrefab, AdventureSubDefPrefab, SortOrder, localized strings, and Scenario
    // rows for shipped solo-brawl RunDefinitions before AdventureDefCache reads GameDbf.
    internal static void EnsureRegistered()
    {
        if (!GameDbf.IsLoaded || GameDbf.Adventure == null || GameDbf.AdventureData == null || GameDbf.Scenario == null) return;

        foreach (RunDefinition definition in RunCatalog.All)
        {
            if (definition.Client.Adventure == TemplateAdventureId) continue;
            AdventureDbfRecord adv = GameDbf.Adventure.GetRecord(definition.Client.Adventure);
            AdventureDataDbfRecord data = GameDbf.AdventureData.GetRecord(
                r => r.AdventureId == definition.Client.Adventure && r.ModeId == definition.Client.Mode);
            if (adv == null || data == null) continue;

            int tplAdvId = definition.Client.ChooserTemplateAdventure > 0 ? definition.Client.ChooserTemplateAdventure : TemplateAdventureId;
            int tplModeId = definition.Client.ChooserTemplateMode > 0 ? definition.Client.ChooserTemplateMode : TemplateModeId;
            AdventureDbfRecord templateAdv = GameDbf.Adventure.GetRecord(tplAdvId) ?? GameDbf.Adventure.GetRecord(TemplateAdventureId);
            AdventureDataDbfRecord templateData = GameDbf.AdventureData.GetRecord(r => r.AdventureId == tplAdvId && r.ModeId == tplModeId)
                ?? GameDbf.AdventureData.GetRecord(r => r.AdventureId == TemplateAdventureId && r.ModeId == TemplateModeId);
            if (templateAdv == null || templateData == null
                || string.IsNullOrEmpty(templateAdv.AdventureDefPrefab)
                || string.IsNullOrEmpty(templateData.AdventureSubDefPrefab))
                continue;

            bool needsShell = string.IsNullOrEmpty(adv.AdventureDefPrefab)
                || string.IsNullOrEmpty(data.AdventureSubDefPrefab)
                || definition.Client.ChooserSortOrder > 0
                || definition.Client.SkipHeroSelect;
            if (!needsShell) continue;

            if (string.IsNullOrEmpty(adv.AdventureDefPrefab))
                adv.SetVar("ADVENTURE_DEF_PREFAB", templateAdv.AdventureDefPrefab);
            if (definition.Client.ChooserSortOrder > 0)
                adv.SetVar("SORT_ORDER", definition.Client.ChooserSortOrder);
            if (!string.IsNullOrEmpty(definition.Client.ChooserTitle))
                SetLocText(adv, "NAME", definition.Client.ChooserTitle);

            if (string.IsNullOrEmpty(data.AdventureSubDefPrefab))
                data.SetVar("ADVENTURE_SUB_DEF_PREFAB", templateData.AdventureSubDefPrefab);
            if (data.StartingSubscene == Assets.AdventureData.Adventuresubscene.CHOOSER
                || data.StartingSubscene == Assets.AdventureData.Adventuresubscene.INVALID)
                data.SetVar("STARTING_SUBSCENE", Assets.AdventureData.Adventuresubscene.DUNGEON_CRAWL);
            if (definition.Client.SkipHeroSelect)
                data.SetVar("DUNGEON_CRAWL_SKIP_HERO_SELECT", true);
            if (definition.Classes.Any(c => c.Hero != null))
                data.SetVar("DUNGEON_CRAWL_SAVE_HERO_USING_HERO_DB_ID", true);
            if (!string.IsNullOrEmpty(definition.Client.ChooserDescription))
            {
                SetLocText(data, "DESCRIPTION", definition.Client.ChooserDescription);
                SetLocText(data, "SHORT_DESCRIPTION", definition.Client.ChooserDescription);
            }
            else if (data.Description != null && !string.IsNullOrEmpty(data.Description.GetString())
                && (data.ShortDescription == null || data.ShortDescription.GetString().Length < 20))
            {
                data.SetVar("SHORT_DESCRIPTION", data.Description);
            }
            if (!string.IsNullOrEmpty(definition.Client.CompleteBanner))
                SetLocText(data, "COMPLETE_BANNER_TEXT", definition.Client.CompleteBanner);

            EnsureScenarioRecord(definition);
            if (hydratedAdventures.Add(definition.Client.Adventure))
                log?.LogInfo("RUNMODE shell registered adventure=" + definition.Client.Adventure + " (" + definition.Id
                    + ") scenario=" + definition.Client.Scenario + " wing=" + definition.Client.Wing
                    + " skipHeroSelect=" + definition.Client.SkipHeroSelect);
        }
    }

    private static void EnsureScenarioRecord(RunDefinition definition)
    {
        if (GameDbf.Scenario.HasRecord(definition.Client.Scenario)) return;
        var scenario = new ScenarioDbfRecord();
        scenario.SetID(definition.Client.Scenario);
        scenario.SetVar("ADVENTURE_ID", definition.Client.Adventure);
        scenario.SetVar("MODE_ID", definition.Client.Mode);
        scenario.SetVar("WING_ID", definition.Client.Wing);
        scenario.SetVar("PLAYERS", 2);
        scenario.SetVar("SORT_ORDER", 1);
        GameDbf.Scenario.AddRecord(scenario);
    }

    private static void SetLocText(DbfRecord record, string column, string text)
    {
        var loc = new DbfLocValue();
        MethodInfo setString = AccessTools.Method(typeof(DbfLocValue), "SetString", new[] { typeof(string) });
        if (setString != null)
        {
            setString.Invoke(loc, new object[] { text });
        }
        else
        {
            MethodInfo setLocaleString = typeof(DbfLocValue).GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "SetString" && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(string));
            if (setLocaleString != null)
            {
                Type localeType = setLocaleString.GetParameters()[0].ParameterType;
                object enUs = Enum.ToObject(localeType, 0);
                setLocaleString.Invoke(loc, new[] { enUs, text });
                Type localizationType = AccessTools.TypeByName("Localization");
                object activeLocale = localizationType != null ? AccessTools.Method(localizationType, "GetLocale")?.Invoke(null, null) : null;
                if (activeLocale != null && !activeLocale.Equals(enUs))
                    setLocaleString.Invoke(loc, new[] { activeLocale, text });
            }
        }
        record.SetVar(column, loc);
    }

    // Separate cloned AdventureDef per adventure: strip Dungeon Run banners/quotes/VO and apply this brawl's card art.
    private static void AfterAdventureDefInit(AdventureDef __instance, AdventureDbfRecord advRecord)
    {
        if (__instance == null || advRecord == null || !hydratedAdventures.Contains(advRecord.ID)) return;
        __instance.m_AdventureIntroBannerPrefab = string.Empty;
        __instance.m_AdventureDeckSelectionTutorialBannerPrefab = string.Empty;
        __instance.m_AdventureEntryQuotePrefab = string.Empty;
        __instance.m_AdventureEntryQuoteVOLine = string.Empty;
        __instance.m_AdventureCompleteQuotePrefab = string.Empty;
        __instance.m_AdventureCompleteQuoteVOLine = string.Empty;
        __instance.m_DefaultQuotePrefab = string.Empty;
        __instance.m_BannerRewardPrefab = string.Empty;
        __instance.m_IntroConversationLines?.Clear();

        RunDefinition def = RunCatalog.ForAdventure(advRecord.ID);
        string portraitPath = CardPortraitAssetPath(def?.Client.ChooserArtCard);
        if (!string.IsNullOrEmpty(portraitPath))
        {
            __instance.m_Texture = portraitPath;
            __instance.m_TextureTiling = Vector2.one;
            __instance.m_TextureOffset = Vector2.zero;
        }
    }

    private static void AfterAdventureSubDefInit(AdventureSubDef __instance, AdventureDataDbfRecord advDataRecord)
    {
        if (__instance == null || advDataRecord == null || !hydratedAdventures.Contains(advDataRecord.AdventureId)) return;
        RunDefinition def = RunCatalog.ForAdventure(advDataRecord.AdventureId);
        string portraitPath = CardPortraitAssetPath(def?.Client.ChooserArtCard);
        if (!string.IsNullOrEmpty(portraitPath))
        {
            __instance.m_Texture = portraitPath;
            __instance.m_TextureTiling = Vector2.one;
            __instance.m_TextureOffset = Vector2.zero;
        }
    }

    private static string CardPortraitAssetPath(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return null;
        try
        {
            using (DefLoader.DisposableCardDef cardDef = DefLoader.Get()?.GetCardDef(cardId))
                return cardDef?.CardDef?.m_PortraitTexturePath;
        }
        catch (Exception error)
        {
            log?.LogWarning("RUNMODE shell chooser art lookup failed for " + cardId + ": " + error.Message);
            return null;
        }
    }

    // For fixed-hero brawls (SkipHeroSelect = true, e.g. Elise in League of Explorers: Revived!), populate the idle pre-run
    // mat with Elise's portrait, starting Health, Hero Power, and starting deck so Play starts Round 1 immediately.
    private static void AfterDungeonCrawlInitSaveData(AdventureDungeonCrawlDisplay __instance)
    {
        try
        {
            if (__instance == null || fieldIsRunActive == null || fieldPlayerHeroData == null) return;
            var config = AdventureConfig.Get();
            if (config == null) return;
            RunDefinition def = RunCatalog.ForAdventure((int)config.GetSelectedAdventure());
            if (def == null || !def.Client.SkipHeroSelect || def.Classes.Count != 1 || def.Classes[0].Hero == null) return;
            if ((bool)fieldIsRunActive.GetValue(__instance)) return;
            if (methodShouldShowRunCompleted != null && (bool)methodShouldShowRunCompleted.Invoke(__instance, null)) return;

            RunClassStart start = def.Classes[0];
            int heroDbId = GameUtils.TranslateCardIdToDbId(start.Hero);
            if (heroDbId <= 0) return;

            object heroData = fieldPlayerHeroData.GetValue(__instance);
            AccessTools.Method(heroData.GetType(), "UpdateHeroDataFromHeroCardDbId")?.Invoke(heroData, new object[] { heroDbId });

            int startHealth = def.Rounds[0].PlayerHealth > 0 ? def.Rounds[0].PlayerHealth : def.BaseHealth;
            fieldHeroHealth?.SetValue(__instance, (long)startHealth);

            methodSetUpHeroPortrait?.Invoke(__instance, new[] { heroData });
            string powerId = GameUtils.GetHeroPowerCardIdFromHero(start.Hero);
            if (!string.IsNullOrEmpty(powerId)) methodSetHeroPower?.Invoke(__instance, new object[] { powerId });

            if (methodSetUpDeckList != null)
            {
                var cardDbIds = start.Deck.Concat(start.StartingPassives ?? Array.Empty<string>())
                    .Select(id => (long)GameUtils.TranslateCardIdToDbId(id))
                    .Where(id => id > 0)
                    .ToList();
                var deckList = CardWithPremiumStatus.ConvertList(cardDbIds);
                methodSetUpDeckList.Invoke(__instance, new object[] { deckList, false, false, null, null, null, null });
            }
        }
        catch (Exception error) { log?.LogWarning("RUNMODE shell fixed-hero idle tray setup failed: " + error.Message); }
    }

    // Runtime portrait fallback when an event boss card's portrait asset ref did not resolve in the installed client
    // (e.g. TB_LEAGUE_REVIVAL_Terraviss -> ULDA_BOSS_10h, using only assets installed in the player's own client).
    private static void ApplyBossPortraitFallback(Actor __instance)
    {
        try
        {
            if (__instance == null || portraitFallbacks.Count == 0) return;
            string cardId = __instance.GetEntityDef()?.GetCardId() ?? __instance.GetEntity()?.GetCardId();
            if (string.IsNullOrEmpty(cardId) || !portraitFallbacks.TryGetValue(cardId, out string fallbackId)) return;
            if (__instance.GetPortraitTexture() != null) return;
            Texture texture = FallbackTexture(fallbackId);
            if (texture != null)
            {
                __instance.SetPortraitTextureOverride(texture);
                __instance.SetPortraitTexture(texture);
            }
        }
        catch (Exception error) { log?.LogWarning("RUNMODE boss portrait fallback failed: " + error.Message); }
    }

    private static Texture FallbackTexture(string fallbackCardId)
    {
        if (cachedFallbackTextures.TryGetValue(fallbackCardId, out Texture cached)) return cached;
        if (failedFallbacks.Contains(fallbackCardId)) return null;
        try
        {
            DefLoader.DisposableCardDef def = DefLoader.Get()?.GetCardDef(fallbackCardId);
            CardDef cardDef = def != null ? AccessTools.PropertyGetter(typeof(DefLoader.DisposableCardDef), "CardDef")?.Invoke(def, null) as CardDef : null;
            object rawTexture = null;
            if (cardDef != null)
            {
                MethodInfo m4 = AccessTools.Method(typeof(CardDef), "GetPortraitTexture",
                    new[] { typeof(TAG_PREMIUM), typeof(int), typeof(bool), typeof(bool) });
                if (m4 != null)
                {
                    rawTexture = m4.Invoke(cardDef, new object[] { TAG_PREMIUM.NORMAL, 0, true, false });
                }
                else
                {
                    MethodInfo m0 = AccessTools.Method(typeof(CardDef), "GetPortraitTexture", Type.EmptyTypes);
                    if (m0 != null) rawTexture = m0.Invoke(cardDef, null);
                }
            }
            Texture texture = rawTexture as Texture ?? (rawTexture != null ? AccessTools.PropertyGetter(rawTexture.GetType(), "Asset")?.Invoke(rawTexture, null) as Texture : null);
            if (texture == null)
            {
                def?.Dispose();
                failedFallbacks.Add(fallbackCardId);
                return null;
            }
            pinnedFallbackDefs.Add(def);
            cachedFallbackTextures[fallbackCardId] = texture;
            return texture;
        }
        catch
        {
            failedFallbacks.Add(fallbackCardId);
            return null;
        }
    }
}
