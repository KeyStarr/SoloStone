using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Hearthstone.UI;
using UnityEngine;

// Presents the already projected Core starter decks through Hearthstone's native loaner page.
// The copies come from NativeUIProbe so the deck IDs, card premiums, hero/coin/pet cosmetics and
// other CollectionDeck metadata match the ordinary Play tray.
internal static class NativeLoanerPicker
{
    internal const int FirstTemplateId = 1790000000, FirstCardId = 1790100000;
    private static ManualLogSource log;
    private static bool disabled, projected;
    private static readonly Dictionary<int, CollectionDeck> decks = new Dictionary<int, CollectionDeck>();
    private static readonly Dictionary<int, DeckTemplateDbfRecord> templates = new Dictionary<int, DeckTemplateDbfRecord>();
    private static MethodInfo statusSetter, endSetter;
    private static FieldInfo loanerDecksField, loanerTemplatesField, paginationHintField, timerOwner;
    private static int[] cachedSlots;

    private static bool paginationHintShown;

    internal static void Initialize(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        try
        {
            statusSetter = AccessTools.PropertySetter(typeof(FreeDeckMgr), "Status") ?? throw new MissingMethodException("FreeDeckMgr", "set_Status");
            endSetter = AccessTools.PropertySetter(typeof(FreeDeckMgr), "TrialPeriodEndTime") ?? throw new MissingMethodException("FreeDeckMgr", "set_TrialPeriodEndTime");
            loanerDecksField = AccessTools.Field(typeof(FreeDeckMgr), "m_collectionLoanerDecks") ?? throw new MissingFieldException("FreeDeckMgr", "m_collectionLoanerDecks");
            loanerTemplatesField = AccessTools.Field(typeof(FreeDeckMgr), "m_loanerDeckTemplateMap") ?? throw new MissingFieldException("FreeDeckMgr", "m_loanerDeckTemplateMap");
            paginationHintField = AccessTools.Field(typeof(LoanerDeckDetailsController), "m_paginationFTUENotification")
                ?? throw new MissingFieldException("LoanerDeckDetailsController", "m_paginationFTUENotification");

            harmony.Patch(Required(typeof(Network), "SendFreeDeckChoice", new[] { typeof(int), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(NeverSend)));
            harmony.Patch(Required(typeof(FreeDeckMgr), "InitializeLoanerDeckData"),
                prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(LoanerDeckData)));
            harmony.Patch(Required(typeof(DeckPickerTrayDisplay), "Awake"),
                prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(BeforeTray)));
            harmony.Patch(Required(typeof(LoanerDeckDisplay), "Awake"),
                prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(BeforePicker)));
            harmony.Patch(Required(typeof(DeckPickerTrayDisplay), "SetupDeckPages", new[] { typeof(List<CollectionDeck>) }),
                prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(OrdinaryPages)));
            harmony.Patch(Required(typeof(LoanerDeckDisplay), "TickDownEligibilityTimer"),
                prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(SuppressTimer)));
            harmony.Patch(Required(typeof(LoanerDeckDisplay), "ConfirmDeckSelection", new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(Confirm)));
            harmony.Patch(Required(typeof(LoanerDeckDetailsController), "ShowPaginationFTUENotification"),
                prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(PaginationHint)));

            // Awake can inline the native timer iterator body; suppress that path too.
            var timerIterator = typeof(LoanerDeckDisplay).GetNestedTypes(AccessTools.all)
                .FirstOrDefault(type => type.Name.StartsWith("<TickDownEligibilityTimer>", StringComparison.Ordinal))
                ?? throw new MissingMemberException("LoanerDeckDisplay", "<TickDownEligibilityTimer> iterator");
            timerOwner = AccessTools.Field(timerIterator, "<>4__this") ?? throw new MissingFieldException(timerIterator.Name, "<>4__this");
            harmony.Patch(Required(timerIterator, "MoveNext"), prefix: new HarmonyMethod(typeof(NativeLoanerPicker), nameof(RetailTimerStep)));
        }
        catch (Exception error) { Disable("patching failed", error); }
    }

    private static MethodInfo Required(Type type, string name, Type[] args = null) =>
        (args == null ? AccessTools.Method(type, name) : AccessTools.Method(type, name, args))
        ?? throw new MissingMethodException(type.FullName, name);

    private static void Disable(string reason, Exception error)
    {
        if (!disabled) log?.LogWarning("LOANER_PICKER native loaner presentation off (" + reason + "): " + error.Message);
        disabled = true;
        try { Withdraw(); } catch { }
    }

    private static void Sync()
    {
        if (disabled) return;
        try
        {
            if (!NativeUIProbe.IsModernPlayLoanerContext(true))
            {
                if (projected) Withdraw();
                return;
            }
            var manager = FreeDeckMgr.Get();
            if (manager == null) { if (projected) Withdraw(); return; }
            if (!BuildDecks()) { if (projected) Withdraw(); return; }
            var map = loanerDecksField.GetValue(manager) as Dictionary<int, CollectionDeck>;
            var templateMap = loanerTemplatesField.GetValue(manager) as Dictionary<int, DeckTemplateDbfRecord>;
            if (map == null || templateMap == null) throw new InvalidOperationException("FreeDeckMgr loaner maps are missing.");
            if (map.Count != decks.Count || templateMap.Count != templates.Count
                || decks.Any(pair => !map.TryGetValue(pair.Key, out var deck) || !ReferenceEquals(pair.Value, deck))
                || templates.Any(pair => !templateMap.TryGetValue(pair.Key, out var row) || !ReferenceEquals(pair.Value, row)))
            {
                map.Clear(); templateMap.Clear();
                foreach (var pair in decks) { map.Add(pair.Key, pair.Value); templateMap.Add(pair.Key, templates[pair.Key]); }
            }
            // The client adds LOANER_DECK_DISPLAY only in this state. It never expires here.
            endSetter.Invoke(manager, new object[] { (DateTime?)DateTime.UtcNow.AddYears(50) });
            statusSetter.Invoke(manager, new object[] { FreeDeckMgr.FreeDeckStatus.TRIAL_PERIOD });
            projected = true;
        }
        catch (Exception error) { Disable("projection failed", error); }
    }

    // FreeDeckMgr outlives the Play scene. Hub, Collection and matches must see no starter page.
    internal static void LeavePlayIfNeeded()
    {
        if (!projected) return;
        try { if (!NativeUIProbe.IsModernPlayLoanerContext(true)) Withdraw(); }
        catch (Exception error) { Disable("leaving Play", error); }
    }

    private static void Withdraw()
    {
        projected = false;
        cachedSlots = null;
        var manager = FreeDeckMgr.Get();
        if (manager == null || statusSetter == null) return;
        statusSetter.Invoke(manager, new object[] { FreeDeckMgr.FreeDeckStatus.UNKNOWN });
        endSetter?.Invoke(manager, new object[] { (DateTime?)null });
        (loanerDecksField?.GetValue(manager) as Dictionary<int, CollectionDeck>)?.Clear();
        (loanerTemplatesField?.GetValue(manager) as Dictionary<int, DeckTemplateDbfRecord>)?.Clear();
    }

    private static bool BuildDecks()
    {
        int[] slots = NativeUIProbe.VisibleStarterSlots();
        if (slots.Length == 0) return false;
        if (cachedSlots != null && slots.SequenceEqual(cachedSlots)
            && templates.All(pair => ReferenceEquals(GameDbf.DeckTemplate.GetRecord(pair.Key), pair.Value))) return true;
        decks.Clear(); templates.Clear();
        foreach (int slot in slots)
        {
            LocalDeck starter = LocalDecks.PlayerCoreStarterDecks[slot];
            string key = starter.Id;
            if (!NativeUIProbe.TryGetProjectedStarterDeck(key, out CollectionDeck deck) || deck == null)
                throw new InvalidOperationException("Projected Core starter is unavailable: " + key);
            int templateId = FirstTemplateId + slot;
            deck.DeckTemplateId = templateId;
            deck.TemplateSource = Assets.DeckTemplate.SourceType.LOANER;
            deck.MarkNetworkContentsLoaded();
            EnsureRows(templateId, FirstCardId + slot * 100, starter, deck);
            var template = GameDbf.DeckTemplate.GetRecord(templateId)
                ?? throw new InvalidOperationException("Core starter template row missing: " + templateId);
            decks.Add(templateId, deck);
            templates.Add(templateId, template);
        }
        cachedSlots = slots;
        return decks.Count != 0;
    }

    private static void EnsureRows(int templateId, int firstCard, LocalDeck source, CollectionDeck deck)
    {
        var cards = deck.GetCardsWithCardID().ToArray();
        if (cards.Length != 30) throw new InvalidOperationException("Core starter must project all 30 cards: " + source.Id);
        var nativeCards = cards.Select(card => {
            int db = GameUtils.TranslateCardIdToDbId(card);
            if (db <= 0 || GameDbf.Card.GetRecord(db) == null) throw new InvalidOperationException("Missing native Core starter card: " + card);
            return db;
        }).ToArray();
        int hero = GameUtils.TranslateCardIdToDbId(NativeUIProbe.NativeBaseHero(deck));
        int heroClass = (int)deck.GetClass();
        // DBF Deck/DeckCard links use the stable template slot; CollectionDeck.ID remains the
        // stable projected deck ID used by CollectionManager and selection.
        int deckId = templateId;
        if (GameDbf.Deck.GetRecord(deckId) == null)
            Add(Row("Deck", deckId, new Dictionary<string, object> {
                ["NAME"] = deck.Name, ["DESCRIPTION"] = source.Strategy, ["ALT_DESCRIPTION"] = source.Strategy,
                ["TOP_CARD_ID"] = firstCard, ["PRECON_CLASS"] = heroClass }));
        for (int i = 0; i < nativeCards.Length; i++)
            if (GameDbf.DeckCard.GetRecord(firstCard + i) == null)
                Add(Row("DeckCard", firstCard + i, new Dictionary<string, object> {
                    ["CARD_ID"] = nativeCards[i], ["DECK_ID"] = deckId, ["NEXT_CARD"] = i + 1 == nativeCards.Length ? 0 : firstCard + i + 1 }));
        if (GameDbf.DeckTemplate.GetRecord(templateId) == null)
        {
            var art = GameDbf.DeckTemplate.GetRecords().Where(row => row.ID < FirstTemplateId && !string.IsNullOrEmpty(row.DisplayTexture))
                .OrderByDescending(row => row.ClassId == heroClass).FirstOrDefault();
            Add(Row("DeckTemplate", templateId, new Dictionary<string, object> {
                ["CLASS_ID"] = heroClass, ["HERO_CARD_ID"] = hero, ["DECK_ID"] = deckId, ["SORT_ORDER"] = templateId - FirstTemplateId,
                ["DISPLAY_CARD_ID"] = hero, ["DISPLAY_TEXTURE"] = art?.DisplayTexture ?? "", ["FORMAT_TYPE"] = (int)deck.FormatType,
                ["SOURCE_TYPE"] = (int)Assets.DeckTemplate.SourceType.LOANER, ["IS_FREE_REWARD"] = true, ["IS_STARTER_DECK"] = false }));
        }
    }

    private static NativeShopDecks.Row Row(string table, int id, Dictionary<string, object> values) =>
        new NativeShopDecks.Row { Table = table, Id = id, Values = values };
    private static void Add(NativeShopDecks.Row row) => NativeShopDecks.AddSyntheticRow(row);

    private static bool NeverSend(int __0)
    {
        // A deferred click may arrive after switching formats. Synthetic choices never go online.
        return __0 < FirstTemplateId || __0 >= FirstTemplateId + LocalDecks.PlayerCoreStarterDecks.Count;
    }

    private static bool LoanerDeckData() => !projected;

    private static void BeforeTray()
    {
        // New profile, favorites or collection models since the last visit to Play.
        cachedSlots = null;
        Sync();
    }

    private static void BeforePicker() => Sync();

    private static void OrdinaryPages(ref List<CollectionDeck> __0)
    {
        Sync();
        if (__0 == null || disabled || !projected) return;
        var shown = new HashSet<long>(decks.Values.Select(deck => deck.ID));
        __0 = NativeUIProjection.FilterOrdinaryStarterDecks(__0,
            deck => deck != null && shown.Contains(deck.ID), NativeUIProbe.IsModernPlayLoanerContext(true), projected).ToList();
    }

    private static bool SuppressTimer(LoanerDeckDisplay __instance, ref IEnumerator __result)
    {
        if (disabled || !projected) return true;
        __result = BlankTimer(__instance);
        return false;
    }
    private static bool RetailTimerStep(object __instance, ref bool __result)
    {
        if (disabled || !projected) return true;
        try
        {
            if (timerOwner?.GetValue(__instance) is LoanerDeckDisplay display && display != null)
            {
                if (display.LoanerDeckInfoDataModel != null) display.LoanerDeckInfoDataModel.RemainingDeckTrialTime = string.Empty;
                display.StartCoroutine(BlankTimer(display));
            }
        }
        catch (Exception error) { log?.LogWarning("LOANER_PICKER timer label clear failed: " + error.Message); }
        __result = false;
        return false;
    }
    private static IEnumerator BlankTimer(LoanerDeckDisplay display)
    {
        while (projected && display != null)
        {
            if (display.LoanerDeckInfoDataModel != null)
                display.LoanerDeckInfoDataModel.RemainingDeckTrialTime = string.Empty;
            yield return new WaitForSeconds(1f);
        }
    }

    private static bool Confirm() => !projected;

    private static bool PaginationHint(LoanerDeckDetailsController __instance)
    {
        if (!projected) return true;
        if (paginationHintShown) return false;
        try
        {
            if (paginationHintField.GetValue(__instance) is Notification hint && hint != null) return false;
            paginationHintShown = true;
            return true;
        }
        catch (Exception error) { log?.LogWarning("LOANER_PICKER pagination hint: " + error.Message); return false; }
    }
}
