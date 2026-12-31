using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Shared native Tavern Brawl hub. Reuses the client's AdventureChooserTray (SceneMgr.Mode.ADVENTURE) under an explicit
// TavernBrawls scope so Modes -> Tavern Brawl opens a clean, dedicated chooser for classic Tavern Brawls (A Cavalcade of
// Brawls!, Couch Co-op: Nefarian Rises!, Boss Brawls like The Dark Wanderer) without crowding Solo Adventures.
//
// Each registered brawl entry specifies its own native subscene:
//   - ADVENTURER_PICKER (GuestHeroPickerTrayDisplay) for premade/class-pick brawls (e.g. A Cavalcade of Brawls!)
//   - MISSION_DECK_PICKER (DeckPickerTrayDisplay) for constructed-deck brawls (e.g. The Dark Wanderer)
//   - CHOOSER + OnChoose callback for direct-launch / confirmation-popup brawls (e.g. Couch Co-op: Nefarian Rises!)
internal enum AdventureChooserScope
{
    SoloAdventures,
    TavernBrawls,
}

internal sealed class TavernBrawlGuestHero
{
    internal string CardId;
    internal Func<string> Name;
    internal Func<string> ShortName;
    internal Func<string> FlavorText;
    internal int SortOrder;
    internal int CustomScenarioId;
}

internal sealed class TavernBrawlHubVariant
{
    internal string Id;
    internal int ModeId = 1; // LINEAR
    internal int ScenarioId;
    internal int WingId;
    internal Func<string> Name;
    internal Func<string> ShortName;
    internal Func<string> Description;
    internal Func<string> CompleteBanner;
    internal string ArtCard;
    internal Vector2? ArtTiling;
    internal Vector2? ArtOffset;
    internal Assets.AdventureData.Adventuresubscene StartingSubscene = Assets.AdventureData.Adventuresubscene.CHOOSER;
    internal Func<bool> IsVisible;
    internal Action OnChoose;
    internal Func<IReadOnlyList<TavernBrawlGuestHero>> GuestHeroes;
}

internal sealed class TavernBrawlHubEntry
{
    internal string Id;
    internal int AdventureId;
    internal int SortOrder = 10;
    internal int ChooserTemplateAdventure = 4; // Blackrock Mountain (LINEAR)
    internal int ChooserTemplateMode = 1;      // LINEAR
    internal string ChooserArtCard;
    internal Vector2? ChooserArtTiling;
    internal Vector2? ChooserArtOffset;
    internal Func<string> Name;
    internal Func<string> Description;
    internal IReadOnlyList<TavernBrawlHubVariant> Variants = Array.Empty<TavernBrawlHubVariant>();

    internal TavernBrawlHubVariant VariantForMode(int modeId) =>
        Variants?.FirstOrDefault(v => v != null && v.ModeId == modeId);

    internal TavernBrawlHubVariant VariantForScenario(int scenarioId) =>
        Variants?.FirstOrDefault(v => v != null && v.ScenarioId == scenarioId);
}

internal static class NativeTavernBrawlHub
{
    private const int DefaultTemplateAdventureId = 4; // Blackrock Mountain (LINEAR)
    private const int DefaultTemplateModeId = 1;      // LINEAR

    private static ManualLogSource log;
    private static readonly List<TavernBrawlHubEntry> entries = new List<TavernBrawlHubEntry>();
    private static readonly HashSet<int> hydratedAdventures = new HashSet<int>();

    private static int? pendingAdventureId;
    private static int? pendingModeId;
    private static Assets.AdventureData.Adventuresubscene? pendingSubScene;

    internal static AdventureChooserScope ActiveScope { get; private set; } = AdventureChooserScope.SoloAdventures;
    internal static bool InTavernBrawls => ActiveScope == AdventureChooserScope.TavernBrawls;
    internal static bool Enabled => entries.Any(HasVisibleVariant);

    internal static void EnterSoloAdventures()
    {
        ActiveScope = AdventureChooserScope.SoloAdventures;
        ClearPendingOpen();
    }

    internal static void EnterTavernBrawls()
    {
        ActiveScope = AdventureChooserScope.TavernBrawls;
    }

    internal static void ClearPendingOpen()
    {
        pendingAdventureId = null;
        pendingModeId = null;
        pendingSubScene = null;
    }

    internal static void Register(TavernBrawlHubEntry entry)
    {
        if (entry == null) throw new ArgumentNullException(nameof(entry));
        entries.RemoveAll(existing => existing.Id == entry.Id || existing.AdventureId == entry.AdventureId);
        entries.Add(entry);
    }

    internal static TavernBrawlHubEntry ForAdventure(int adventureId) =>
        adventureId == 0 ? null : entries.FirstOrDefault(e => e.AdventureId == adventureId);

    internal static (TavernBrawlHubEntry Entry, TavernBrawlHubVariant Variant)? ForSelection(int adventureId, int modeId) =>
        ForAdventure(adventureId) is { } entry && entry.VariantForMode(modeId) is { } variant
            ? (entry, variant) : null;

    internal static (TavernBrawlHubEntry Entry, TavernBrawlHubVariant Variant)? ForScenario(int scenarioId)
    {
        if (scenarioId == 0) return null;
        foreach (TavernBrawlHubEntry entry in entries)
            if (entry.VariantForScenario(scenarioId) is { } variant) return (entry, variant);
        return null;
    }

    internal static bool IsVariantVisible(TavernBrawlHubEntry entry, TavernBrawlHubVariant variant) =>
        entry != null && variant != null && (variant.IsVisible?.Invoke() ?? true);

    internal static bool HasVisibleVariant(TavernBrawlHubEntry entry) =>
        entry != null && entry.Variants != null && entry.Variants.Any(v => IsVariantVisible(entry, v));

    internal static bool ShouldDisplayAdventure(int adventureId) =>
        ForAdventure(adventureId) is { } entry && HasVisibleVariant(entry);

    internal static int? DefaultAdventureId()
    {
        var config = AdventureConfig.Get();
        if (config != null)
        {
            int selected = (int)config.GetSelectedAdventure();
            if (ShouldDisplayAdventure(selected)) return selected;
        }
        return entries.OrderBy(e => e.SortOrder).FirstOrDefault(HasVisibleVariant)?.AdventureId;
    }

    internal static (TavernBrawlHubEntry Entry, TavernBrawlHubVariant Variant)? ShownSelection
    {
        get
        {
            var config = AdventureConfig.Get();
            if (config == null) return null;
            return ForSelection((int)config.GetSelectedAdventure(), (int)config.GetSelectedMode());
        }
    }

    internal static bool InHubSubScene =>
        SceneMgr.IsInitialized() && SceneMgr.Get().GetMode() == SceneMgr.Mode.ADVENTURE
        && ShownSelection is { } shown && IsVariantVisible(shown.Entry, shown.Variant)
        && AdventureConfig.Get()?.CurrentSubScene != Assets.AdventureData.Adventuresubscene.CHOOSER;

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        NativeModesMenu.Add(new NativeModesMenu.Entry(
            "TAVERNBRAWL",
            () => LocalUiText.Get("tavern-brawl.mode.name", "Tavern Brawl"),
            () => LocalUiText.Get("tavern-brawl.mode.description",
                "Play classic Hearthstone Tavern Brawls offline, including A Cavalcade of Brawls! and Couch Co-op."),
            () => Enabled,
            () => Open()));

        harmony.Patch(AccessTools.Method(typeof(AdventureScene), "Awake"),
            prefix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(BeforeAdventureSceneAwake)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "OnAdventureSceneAwake"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(AfterAdventureSceneAwake)));
        harmony.Patch(AccessTools.Method(typeof(AdventureChooserTray), "ChangeSubScene"),
            prefix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(BeforeTrayChangeSubScene)) { priority = Priority.High });
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "ChangeSubSceneToSelectedAdventure"),
            prefix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(BeforeChooseSelectedAdventure)) { priority = Priority.High });

        harmony.Patch(AccessTools.Method(typeof(AdventureDef), nameof(AdventureDef.Init)),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(AfterAdventureDefInit)));
        harmony.Patch(AccessTools.Method(typeof(AdventureSubDef), nameof(AdventureSubDef.Init)),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(AfterAdventureSubDefInit)));

        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "CanPlayMode"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(CanPlayMode)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "GetMission"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(ResolveMission)));
        harmony.Patch(AccessTools.Method(typeof(AdventureConfig), "GetMissionToPlay"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(ResolveMission)));

        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "OwnsWing"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(OwnsWing)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "OwnsOneOrMoreAdventureWings"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(OwnsOneOrMoreWings)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "IsWingEventActive"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(WingEventActive)));
        harmony.Patch(AccessTools.Method(typeof(AdventureProgressMgr), "CanPlayScenario"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(CanPlayScenario)));

        harmony.Patch(AccessTools.Method(typeof(SceneMgr), "DoesCurrentSceneSupportOfflineActivity"),
            postfix: new HarmonyMethod(typeof(NativeTavernBrawlHub), nameof(AllowHubOffline)));
    }

    internal static void Open(int? preferredAdventureId = null, int? preferredModeId = null,
        Assets.AdventureData.Adventuresubscene? subScene = null)
    {
        if (!Enabled)
        {
            NativeModesMenu.Open();
            return;
        }
        ActiveScope = AdventureChooserScope.TavernBrawls;
        NativeRunModes.ClearOpenTarget();
        NativeDuelsMode.ClearOpening();
        EnsureRegistered();
        pendingAdventureId = preferredAdventureId;
        pendingModeId = preferredModeId;
        pendingSubScene = subScene;
        log?.LogInfo("TAVERN_BRAWL_HUB open adventure=" + (preferredAdventureId?.ToString() ?? "default")
            + " subScene=" + (subScene?.ToString() ?? "CHOOSER"));
        NativeUIProbe.Navigate(SceneMgr.Mode.ADVENTURE);
    }

    private static void BeforeAdventureSceneAwake() => EnsureRegistered();

    private static void AfterAdventureSceneAwake(AdventureConfig __instance)
    {
        if (!InTavernBrawls || !Enabled || NativeDuelsMode.IsOpening || __instance == null) return;
        EnsureRegistered();

        TavernBrawlHubEntry targetEntry = null;
        TavernBrawlHubVariant targetVariant = null;
        if (pendingAdventureId.HasValue)
        {
            targetEntry = ForAdventure(pendingAdventureId.Value);
            if (targetEntry != null)
            {
                targetVariant = pendingModeId.HasValue
                    ? targetEntry.VariantForMode(pendingModeId.Value)
                    : targetEntry.Variants.FirstOrDefault(v => IsVariantVisible(targetEntry, v));
                if (!IsVariantVisible(targetEntry, targetVariant))
                {
                    targetEntry = null;
                    targetVariant = null;
                }
            }
        }
        if (targetEntry == null)
        {
            targetEntry = entries.OrderBy(e => e.SortOrder).FirstOrDefault(HasVisibleVariant);
            targetVariant = targetEntry?.Variants.FirstOrDefault(v => IsVariantVisible(targetEntry, v));
        }

        Assets.AdventureData.Adventuresubscene? requestedSubScene = pendingSubScene;
        ClearPendingOpen();

        if (targetEntry == null || targetVariant == null) return;
        __instance.SetSelectedAdventureMode((AdventureDbId)targetEntry.AdventureId, (AdventureModeDbId)targetVariant.ModeId);
        __instance.ResetSubScene();
        if (requestedSubScene.HasValue && requestedSubScene.Value != Assets.AdventureData.Adventuresubscene.CHOOSER)
            __instance.ChangeSubScene(requestedSubScene.Value);
    }

    // Intercept tray Choose BEFORE AdventureChooserTray.ChangeSubScene disables buttons and flips the Choose button
    // into "Loading...", so OnChoose confirmation popups (e.g. Couch Co-op) leave the tray interactive when cancelled.
    private static bool BeforeTrayChangeSubScene(AdventureChooserTray __instance)
    {
        var config = AdventureConfig.Get();
        if (config == null) return true;
        var found = ForSelection((int)config.GetSelectedAdventure(), (int)config.GetSelectedMode());
        if (found == null) return true;
        var (entry, variant) = found.Value;
        if (!IsVariantVisible(entry, variant)) return false;
        if (variant.OnChoose != null)
        {
            log?.LogInfo("TAVERN_BRAWL_HUB choose callback " + entry.Id + ":" + variant.Id);
            variant.OnChoose();
            return false;
        }
        return true;
    }

    private static bool BeforeChooseSelectedAdventure(AdventureConfig __instance)
    {
        if (__instance == null) return true;
        var found = ForSelection((int)__instance.GetSelectedAdventure(), (int)__instance.GetSelectedMode());
        if (found == null) return true;
        var (entry, variant) = found.Value;
        if (!IsVariantVisible(entry, variant)) return false;
        if (variant.OnChoose != null)
        {
            log?.LogInfo("TAVERN_BRAWL_HUB choose callback " + entry.Id + ":" + variant.Id);
            variant.OnChoose();
            return false;
        }
        EnsureRegistered();
        return true;
    }

    // Idempotent: synthesize or refresh Adventure, AdventureData, Wing, Scenario, and optional GuestHero DBF rows
    // for every registered Tavern Brawl entry before AdventureDefCache builds the chooser tray.
    internal static void EnsureRegistered()
    {
        if (!GameDbf.IsLoaded || GameDbf.Adventure == null || GameDbf.AdventureData == null || GameDbf.Scenario == null) return;

        foreach (TavernBrawlHubEntry entry in entries)
        {
            int tplAdvId = entry.ChooserTemplateAdventure > 0 ? entry.ChooserTemplateAdventure : DefaultTemplateAdventureId;
            int tplModeId = entry.ChooserTemplateMode > 0 ? entry.ChooserTemplateMode : DefaultTemplateModeId;
            AdventureDbfRecord templateAdv = GameDbf.Adventure.GetRecord(tplAdvId) ?? GameDbf.Adventure.GetRecord(DefaultTemplateAdventureId);
            AdventureDataDbfRecord templateData = GameDbf.AdventureData.GetRecord(r => r.AdventureId == tplAdvId && r.ModeId == tplModeId)
                ?? GameDbf.AdventureData.GetRecord(r => r.AdventureId == DefaultTemplateAdventureId && r.ModeId == DefaultTemplateModeId);
            if (templateAdv == null || templateData == null
                || string.IsNullOrEmpty(templateAdv.AdventureDefPrefab)
                || string.IsNullOrEmpty(templateData.AdventureSubDefPrefab))
                continue;

            string entryName = entry.Name?.Invoke() ?? entry.Id;
            AdventureDbfRecord adv = GameDbf.Adventure.GetRecord(entry.AdventureId);
            if (adv == null)
            {
                adv = new AdventureDbfRecord();
                adv.SetID(entry.AdventureId);
                adv.SetVar("NOTE_DESC", entry.Id);
                adv.SetVar("ADVENTURE_DEF_PREFAB", templateAdv.AdventureDefPrefab);
                adv.SetVar("SORT_ORDER", entry.SortOrder > 0 ? entry.SortOrder : 10);
                SetLocText(adv, "NAME", entryName);
                GameDbf.Adventure.AddRecord(adv);
            }
            else
            {
                adv.SetVar("SORT_ORDER", entry.SortOrder > 0 ? entry.SortOrder : 10);
                SetLocText(adv, "NAME", entryName);
            }

            foreach (TavernBrawlHubVariant variant in entry.Variants)
            {
                string variantName = variant.Name?.Invoke() ?? entryName;
                string shortName = variant.ShortName?.Invoke() ?? ShortSubButtonName(entryName, variantName);
                string description = variant.Description?.Invoke() ?? entry.Description?.Invoke() ?? string.Empty;
                string completeBanner = variant.CompleteBanner?.Invoke() ?? string.Empty;

                AdventureDataDbfRecord data = GameDbf.AdventureData.GetRecord(
                    r => r.AdventureId == entry.AdventureId && r.ModeId == variant.ModeId);
                if (data == null)
                {
                    data = new AdventureDataDbfRecord();
                    data.SetID(1_891_000_000 + entry.AdventureId % 10000 * 10 + variant.ModeId);
                    data.SetVar("NOTE_DESC", entry.Id + ":" + variant.Id);
                    data.SetVar("ADVENTURE_ID", entry.AdventureId);
                    data.SetVar("MODE_ID", variant.ModeId);
                    data.SetVar("SORT_ORDER", variant.ModeId);
                    data.SetVar("ADVENTURE_SUB_DEF_PREFAB", templateData.AdventureSubDefPrefab);
                    data.SetVar("STARTING_SUBSCENE", variant.StartingSubscene);
                    GameDbf.AdventureData.AddRecord(data);
                }
                SetLocText(data, "NAME", variantName);
                SetLocText(data, "SHORT_NAME", shortName);
                SetLocText(data, "DESCRIPTION", description);
                SetLocText(data, "SHORT_DESCRIPTION", description);
                if (!string.IsNullOrEmpty(completeBanner))
                    SetLocText(data, "COMPLETE_BANNER_TEXT", completeBanner);

                if (GameDbf.Wing != null && variant.WingId > 0)
                {
                    WingDbfRecord wing = GameDbf.Wing.GetRecord(variant.WingId);
                    if (wing == null)
                    {
                        wing = new WingDbfRecord();
                        wing.SetID(variant.WingId);
                        wing.SetVar("NOTE_DESC", entry.Id + ":" + variant.Id);
                        wing.SetVar("ADVENTURE_ID", entry.AdventureId);
                        wing.SetVar("UNLOCK_ORDER", 1);
                        wing.SetVar("SORT_ORDER", 1);
                        GameDbf.Wing.AddRecord(wing);
                    }
                    SetLocText(wing, "NAME", variantName);
                }

                if (variant.ScenarioId > 0)
                {
                    ScenarioDbfRecord scenario = GameDbf.Scenario.GetRecord(variant.ScenarioId);
                    if (scenario == null)
                    {
                        scenario = new ScenarioDbfRecord();
                        scenario.SetID(variant.ScenarioId);
                        scenario.SetNoteDesc(entry.Id + ":" + variant.Id);
                        scenario.SetPlayers(1);
                        scenario.SetSortOrder(1);
                        scenario.SetRuleType(Assets.Scenario.RuleType.NONE);
                        GameDbf.Scenario.AddRecord(scenario);
                    }
                    SetLocText(scenario, "NAME", variantName);
                    SetLocText(scenario, "SHORT_NAME", variantName);
                    SetLocText(scenario, "DESCRIPTION", description);
                    if (scenario.AdventureId == 0) scenario.SetAdventureId(entry.AdventureId);
                    if (scenario.ModeId == 0) scenario.SetModeId(variant.ModeId);
                    if (scenario.WingId == 0) scenario.SetWingId(variant.WingId);
                }

                EnsureGuestHeroes(entry, variant);
            }

            if (hydratedAdventures.Add(entry.AdventureId))
                log?.LogInfo("TAVERN_BRAWL_HUB registered adventure=" + entry.AdventureId + " (" + entry.Id
                    + ") variants=" + string.Join(",", entry.Variants.Select(v => v.Id + "#" + v.ScenarioId)));
        }
    }

    private static void EnsureGuestHeroes(TavernBrawlHubEntry entry, TavernBrawlHubVariant variant)
    {
        IReadOnlyList<TavernBrawlGuestHero> heroes = variant.GuestHeroes?.Invoke();
        if (heroes == null || heroes.Count == 0 || GameDbf.GuestHero == null || GameDbf.AdventureGuestHeroes == null) return;

        int idBase = 1_892_000_000 + (entry.AdventureId % 10000) * 100;
        int order = 0;
        foreach (TavernBrawlGuestHero hero in heroes)
        {
            if (hero == null || string.IsNullOrEmpty(hero.CardId)) continue;
            int cardDbId = GameUtils.TranslateCardIdToDbId(hero.CardId);
            if (cardDbId <= 0) continue;
            order++;
            int sortOrder = hero.SortOrder > 0 ? hero.SortOrder : order;
            int synthId = idBase + order;

            GuestHeroDbfRecord guest = GameDbf.GuestHero.GetRecord(synthId);
            if (guest == null)
            {
                guest = new GuestHeroDbfRecord();
                guest.SetID(synthId);
                guest.SetCardId(cardDbId);
                guest.SetUnlockEvent(EventTimingType.IGNORE);
                GameDbf.GuestHero.AddRecord(guest);
            }
            string name = hero.Name?.Invoke() ?? hero.CardId;
            string shortName = hero.ShortName?.Invoke() ?? name;
            string flavor = hero.FlavorText?.Invoke() ?? string.Empty;
            guest.SetName(MakeLocText(name));
            guest.SetShortName(MakeLocText(shortName));
            guest.SetFlavorText(MakeLocText(flavor));

            AdventureGuestHeroesDbfRecord link = GameDbf.AdventureGuestHeroes.GetRecord(synthId);
            if (link == null)
            {
                link = new AdventureGuestHeroesDbfRecord();
                link.SetID(synthId);
                link.SetAdventureId(entry.AdventureId);
                link.SetWingId(variant.WingId);
                link.SetGuestHeroId(guest.ID);
                link.SetSortOrder(sortOrder);
                if (hero.CustomScenarioId > 0) link.SetCustomScenario(hero.CustomScenarioId);
                GameDbf.AdventureGuestHeroes.AddRecord(link);
            }
        }
    }

    private static DbfLocValue MakeLocText(string text)
    {
        var loc = new DbfLocValue();
        loc.SetString(text ?? string.Empty);
        return loc;
    }

    private static void SetLocText(DbfRecord record, string column, string text)
    {
        record.SetVar(column, MakeLocText(text));
    }

    private static string ShortSubButtonName(string entryName, string variantName)
    {
        if (string.IsNullOrEmpty(variantName)) return string.Empty;
        if (!string.IsNullOrEmpty(entryName) && variantName.StartsWith(entryName, StringComparison.OrdinalIgnoreCase))
        {
            string rest = variantName.Substring(entryName.Length).Trim(' ', '-', ':', '(', ')');
            if (rest.Length > 0) return rest;
        }
        return variantName;
    }

    // Stock AdventureDef/AdventureSubDef button meshes sample only the top band of a vertical sprite sheet
    // (row 0 of a 3-row sheet on main buttons, ~7-row sheet on sub-buttons). Card portrait textures (512x512)
    // keep their focal subject in the middle and spells/bosses often carry gray/black margins near the edges,
    // so shift V down into the center band and trim horizontal borders by default.
    private static readonly Vector2 DefaultMainArtTiling = new Vector2(0.84f, 1.0f);
    private static readonly Vector2 DefaultMainArtOffset = new Vector2(0.08f, -0.34f);
    private static readonly Vector2 DefaultSubArtTiling = new Vector2(0.84f, 1.0f);
    private static readonly Vector2 DefaultSubArtOffset = new Vector2(0.08f, -0.43f);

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

        TavernBrawlHubEntry entry = ForAdventure(advRecord.ID);
        string portraitPath = CardPortraitAssetPath(entry?.ChooserArtCard);
        if (!string.IsNullOrEmpty(portraitPath))
        {
            __instance.m_Texture = portraitPath;
            __instance.m_TextureTiling = entry?.ChooserArtTiling ?? DefaultMainArtTiling;
            __instance.m_TextureOffset = entry?.ChooserArtOffset ?? DefaultMainArtOffset;
        }
    }

    private static void AfterAdventureSubDefInit(AdventureSubDef __instance, AdventureDataDbfRecord advDataRecord)
    {
        if (__instance == null || advDataRecord == null || !hydratedAdventures.Contains(advDataRecord.AdventureId)) return;
        DungeonCrawlSubDef_VOLines inheritedVo = __instance.GetComponent<DungeonCrawlSubDef_VOLines>();
        if (inheritedVo != null) UnityEngine.Object.DestroyImmediate(inheritedVo);

        var found = ForSelection(advDataRecord.AdventureId, advDataRecord.ModeId);
        string artCard = found?.Variant.ArtCard ?? found?.Entry.ChooserArtCard;
        string portraitPath = CardPortraitAssetPath(artCard) ?? CardPortraitAssetPath(found?.Entry.ChooserArtCard);
        if (!string.IsNullOrEmpty(portraitPath))
        {
            __instance.m_Texture = portraitPath;
            __instance.m_TextureTiling = found?.Variant.ArtTiling ?? found?.Entry.ChooserArtTiling ?? DefaultSubArtTiling;
            __instance.m_TextureOffset = found?.Variant.ArtOffset ?? found?.Entry.ChooserArtOffset ?? DefaultSubArtOffset;
        }
    }

    private static string CardPortraitAssetPath(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return null;
        try
        {
            using (DefLoader.DisposableCardDef cardDef = DefLoader.Get()?.GetCardDef(NativeMatch.TransportCardId(cardId)))
                return cardDef?.CardDef?.m_PortraitTexturePath;
        }
        catch (Exception error)
        {
            log?.LogWarning("TAVERN_BRAWL_HUB chooser art lookup failed for " + cardId + ": " + error.Message);
            return null;
        }
    }

    private static void CanPlayMode(AdventureDbId adventureId, AdventureModeDbId modeId, ref bool __result)
    {
        var found = ForSelection((int)adventureId, (int)modeId);
        if (found != null) __result = IsVariantVisible(found.Value.Entry, found.Value.Variant);
    }

    private static void ResolveMission(ref ScenarioDbId __result)
    {
        var shown = ShownSelection;
        if (shown != null && IsVariantVisible(shown.Value.Entry, shown.Value.Variant) && shown.Value.Variant.ScenarioId > 0)
            __result = (ScenarioDbId)shown.Value.Variant.ScenarioId;
    }

    private static void OwnsWing(int wing, ref bool __result)
    {
        if (wing != 0 && entries.Any(e => e.Variants.Any(v => v.WingId == wing))) __result = true;
    }

    private static void OwnsOneOrMoreWings(AdventureDbId adventureID, ref bool __result)
    {
        if (ForAdventure((int)adventureID) is { } entry) __result = HasVisibleVariant(entry);
    }

    private static void WingEventActive(int wing, ref bool __result)
    {
        if (wing != 0 && entries.Any(e => e.Variants.Any(v => v.WingId == wing))) __result = true;
    }

    private static void CanPlayScenario(int scenarioID, ref bool __result)
    {
        var found = ForScenario(scenarioID);
        if (found != null) __result = IsVariantVisible(found.Value.Entry, found.Value.Variant);
    }

    private static void AllowHubOffline(ref bool __result)
    {
        if (InHubSubScene) __result = true;
    }
}
