using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using PegasusShared;

// Native 15-card singleton Duels deckbuilder using the client's own CollectionManager in PVPDR_DECK mode
// (CollectionDeckTray.EnterDeckEditForPVPDR). The deck uses a negative temporary ID so it is never sent to a server
// or saved to LocalDecks. Legal Season 1 cards are temporarily lent in-memory for this screen only and restored on
// close without touching LocalProfile.
internal static class NativeDuelsDeck
{
    internal const long TempDeckId = -642001;

    private struct LentCard
    {
        internal CollectibleCard Card;
        internal int Owned;
        internal int Seen;
    }

    private static ManualLogSource log;
    private static Func<IReadOnlyList<string>, IReadOnlyList<int>, bool> onConfirmed;
    private static Action onAfterConfirm;
    private static Func<IReadOnlyList<string>, IReadOnlyList<int>, bool> onSaveDraft;
    private static Action onAfterPause;
    private static Action onAborted;
    private static string activeHero;
    private static string activeClass;
    private static string activeHeroPower;
    private static string activeSignature;
    private static HashSet<string> eligibleCards;
    private static List<string> pendingInitialCards;
    private static List<int> pendingInitialPremiums;
    private static HashSet<string> restoredCardSnapshot;
    private static Dictionary<string, int> restoredCardPremiumSnapshot;
    private static int restoreSkippedCount;
    private static int[] legalSetIds = Array.Empty<int>();
    private static int requiredDeckSize = 15;
    private static bool craftingProtectionReady;
    private static bool filteringActive;
    private static bool opening;
    private static bool opened;
    private static bool pendingAbort;
    private static bool lastDeckReady;
    private static CollectionDeck activeDeck;
    private static CollectionDeckTray openedTray;
    private static readonly List<LentCard> lentCards = new List<LentCard>();
    private static bool filterLogged;

    internal static bool StepActive { get; private set; }
    internal static int LentCount => lentCards.Count;
    internal static int RequiredDeckSize => requiredDeckSize;
    internal static bool IsOpened => opened;
    internal static CollectionDeck ActiveDeckForTest => activeDeck;
    internal static CollectionDeckTray OpenedTrayForTest => openedTray;
    internal static void ConfirmFromTest() { if (openedTray != null) DonePressed(openedTray); }
    internal static void CancelFromTest()
    {
        if (!StepActive) return;
        if (!opened || !IsTempDeck(activeDeck)) AbortWithoutSaving();
        else
        {
            CollectCardsAndPremiums(activeDeck, out var cards, out var premiums);
            TryPauseAndClose(cards, premiums, requireSave: false);
        }
    }
    internal static bool HandleEscape()
    {
        if (!StepActive) return false;
        if (pendingAbort) return true;
        return !BackOutPressed();
    }
    internal static int CurrentCardCount
    {
        get
        {
            var editing = activeDeck ?? CollectionManager.Get()?.GetEditedDeck();
            if (!IsTempDeck(editing)) return 0;
            int total = 0;
            foreach (CollectionDeckSlot slot in editing.GetSlots())
                if (slot != null && !string.IsNullOrEmpty(slot.CardID) && slot.CardID != activeSignature)
                    total += slot.Count;
            return total;
        }
    }

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        TryPatch(harmony, typeof(CollectionDeck), "SendChanges", prefix: nameof(SkipTempDeckSend));
        TryPatch(harmony, typeof(CollectionDeckTray), "DoneButtonPress", prefix: nameof(DonePressed));
        TryPatch(harmony, typeof(CollectionDeckTray), "OnBackOutOfContainerContents", prefix: nameof(BackOutPressed));
        TryPatch(harmony, typeof(CollectionDeckTray), "UpdateDoneButtonText", postfix: nameof(UpdateDuelsDoneButton));
        TryPatch(harmony, typeof(CollectionDeckTray), "OnCardCountUpdated", prefix: nameof(DuelsCardCountDisplay),
            args: new[] { typeof(int), typeof(int) });
        bool trayGuardsOk = true;
        trayGuardsOk &= TryPatch(harmony, typeof(CollectibleDisplay), "OnCraftingModeButtonReleased", prefix: nameof(BlockCraftingInDuels));
        trayGuardsOk &= TryPatch(harmony, typeof(CollectibleDisplay), "ShowCraftingTray", prefix: nameof(BlockCraftingInDuels));
        trayGuardsOk &= TryPatch(harmony, typeof(CollectionManagerDisplay), "ShowCraftingTray", prefix: nameof(BlockCraftingInDuels));
        trayGuardsOk &= TryPatch(harmony, typeof(Network), "MassDisenchant", prefix: nameof(BlockMassDisenchantInDuels), args: Type.EmptyTypes);
        // Allow right-click / long-press card inspection via CraftingManager.EnterCraftMode only if every
        // view-only crafting guard patches cleanly; otherwise fail closed by blocking EnterCraftMode.
        bool inspectGuardsOk = true;
        try { harmony.Patch(NativeClientApi.CanCraftMethod, prefix: new HarmonyMethod(typeof(NativeDuelsDeck), nameof(BlockCanCraftInDuels))); }
        catch (Exception error) { inspectGuardsOk = false; log?.LogWarning("DUELS deck: patch CanCraft skipped: " + error.Message); }
        try { harmony.Patch(NativeClientApi.CanUpgradeMethod, prefix: new HarmonyMethod(typeof(NativeDuelsDeck), nameof(BlockCanCraftInDuels))); }
        catch (Exception error) { inspectGuardsOk = false; log?.LogWarning("DUELS deck: patch CanUpgrade skipped: " + error.Message); }
        inspectGuardsOk &= TryPatch(harmony, typeof(CraftingUI), "DoCreate", prefix: nameof(BlockCraftActionInDuels), args: new[] { typeof(bool) });
        inspectGuardsOk &= TryPatch(harmony, typeof(CraftingUI), "DoDisenchant", prefix: nameof(BlockCraftActionInDuels));
        inspectGuardsOk &= TryPatch(harmony, typeof(UpgradeToGoldenPopup), "HandleEvent", prefix: nameof(BlockCraftActionInDuels), args: new[] { typeof(string) });
        inspectGuardsOk &= TryPatch(harmony, typeof(CraftingManager), "TellServerAboutWhatUserDid", prefix: nameof(BlockCraftActionInDuels));
        inspectGuardsOk &= TryPatch(harmony, typeof(CraftingUI), "UpdateCraftingButtonsAndSoulboundText", postfix: nameof(HideCraftingButtonsInDuels));
        bool cardGuardsOk = inspectGuardsOk;
        if (!inspectGuardsOk)
        {
            log?.LogWarning("DUELS deck: view-only crafting guards incomplete; blocking EnterCraftMode");
            cardGuardsOk = TryPatch(harmony, typeof(CraftingManager), "EnterCraftMode", prefix: nameof(BlockCraftingInDuels));
        }
        craftingProtectionReady = trayGuardsOk && cardGuardsOk;
        if (!craftingProtectionReady)
            log?.LogError("DUELS deck: crafting protection unavailable; refusing Duels deckbuilder");
        TryPatch(harmony, typeof(DeckTrayCardListContent), "ShowDeckHelper", prefix: nameof(NoDeckHelper));
        TryPatch(harmony, typeof(DeckTrayCardListContent), "ShowDeckHelpButtonIfNeeded", prefix: nameof(NoDeckHelper));
        TryPatch(harmony, typeof(DeckOptionsMenu), "Show", prefix: nameof(NoDeckOptions));
        TryPatch(harmony, typeof(DeckOptionsMenu), "ShowConvertButton", prefix: nameof(HideConvertButton), args: Type.EmptyTypes);
        TryPatch(harmony, typeof(CollectionDeck), "GetTotalInvalidCardCount", postfix: nameof(IgnoreSignatureInvalid));
        TryPatch(harmony, typeof(CollectionDeck), "IsValidSlot", postfix: nameof(SignatureSlotValid),
            args: new[] { typeof(CollectionDeckSlot), typeof(bool), typeof(bool), typeof(bool), typeof(FormatType?) });
        TryPatch(harmony, typeof(Options), "GetBoolImpl", postfix: nameof(SuppressDeckTips),
            args: new[] { typeof(Option), typeof(bool).MakeByRefType() });
        try
        {
            var addCard = NativeClientApi.AddCardMethod;
            if (addCard != null) harmony.Patch(addCard, prefix: new HarmonyMethod(typeof(NativeDuelsDeck), nameof(EnforceSingleton)));
            else log?.LogWarning("DUELS deck: missing NativeClientApi.AddCardMethod");
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS deck: patch CollectionDeck.AddCard skipped: " + error.Message);
        }
        PatchAllOverloads(harmony, typeof(CollectionDeck), "RemoveCard", nameof(ProtectSignatureDeckRemove));
        PatchAllOverloads(harmony, typeof(CollectionDeckTray), "RemoveCard", nameof(ProtectSignatureTrayRemove));
        TryPatch(harmony, typeof(CollectionInputMgr), "GrabCardTile", prefix: nameof(ProtectSignatureGrab),
            args: new[] { typeof(DeckTrayDeckTileVisual), typeof(bool), typeof(InputMgr.OnCardDroppedCallback) });

        foreach (string method in new[] { "GetDeckSize", "GetMinimumAllowedDeckSize", "GetDeckSizeWhileEditing" })
            TryPatch(harmony, typeof(DeckRuleset), method, postfix: nameof(DuelsDeckSize));
        foreach (string method in new[] { "GetMaximumDeckSize", "GetMinimumDeckSize" })
            TryPatch(harmony, typeof(DeckRule_DeckSize), method, postfix: nameof(DuelsDeckSize));
        TryPatch(harmony, typeof(DeckRuleset), "GetMaxCopiesOfCardAllowed", postfix: nameof(DuelsSingletonMaxCopies),
            args: new[] { typeof(EntityDef), typeof(CollectionDeck) });
        TryPatch(harmony, typeof(DeckRule_CountCopiesOfEachCard), "GetMaxCopiesInDeck", postfix: nameof(DuelsSingletonMaxCopiesInDeck),
            args: new[] { typeof(string), typeof(CollectionDeck), typeof(bool) });
        TryPatch(harmony, typeof(CollectionDeckBoxVisual), "CanShowInvalidCardCountIndicator", postfix: nameof(HideTempDeckInvalidIndicator),
            args: Type.EmptyTypes);
        TryPatch(harmony, typeof(CollectionDeckInfo), "SetupHeroPowerForHero", prefix: nameof(OverrideDuelsDeckInfoHeroPower),
            args: new[] { typeof(string), typeof(string), typeof(TAG_PREMIUM) });

        TryPatch(harmony, typeof(GameUtils), "IsWildCard", postfix: nameof(AdmitNotWild), args: new[] { typeof(EntityDef) });
        TryPatch(harmony, typeof(GameUtils), "IsCardRotated", postfix: nameof(AdmitNotWild), args: new[] { typeof(EntityDef), typeof(DateTime) });
        TryPatch(harmony, typeof(GameUtils), "IsStandardCard", postfix: nameof(AdmitStandard), args: new[] { typeof(EntityDef) });
        TryPatch(harmony, typeof(GameUtils), "IsCardValidForFormat", postfix: nameof(AdmitValidFormat), args: new[] { typeof(FormatType), typeof(EntityDef) });
        TryPatch(harmony, typeof(GameUtils), "IsCardGameplayEventActive", postfix: nameof(AdmitEventInDuels), args: new[] { typeof(string) });
        TryPatch(harmony, typeof(GameUtils), "IsBanned", postfix: nameof(AdmitNotBanned), args: new[] { typeof(CollectionDeck), typeof(EntityDef) });

        TryPatch(harmony, typeof(CollectionManager), "FindCards", prefix: nameof(ExpandFindCardSets), postfix: nameof(FilterToEligible));
        foreach (string method in new[] { "GenerateResults", "GenerateUnOrderedResults" })
            TryPatch(harmony, typeof(CollectibleCardFilter), method, postfix: nameof(FilterToEligible));
    }

    internal static bool IsTempDeck(CollectionDeck deck) => deck != null && deck.ID == TempDeckId;

    internal static void Open(string heroId, string heroClass, string heroPowerId, string signatureTreasure, int startingDeckSize,
        IEnumerable<string> legalCardIds, IEnumerable<int> seasonSets,
        Func<IReadOnlyList<string>, IReadOnlyList<int>, bool> confirmRun, Func<IReadOnlyList<string>, IReadOnlyList<int>, bool> saveDraft,
        IEnumerable<string> initialCards = null, IEnumerable<int> initialPremiums = null,
        Action afterConfirm = null, Action afterPause = null, Action aborted = null)
    {
        if (!craftingProtectionReady)
        {
            log?.LogError("DUELS deck: refusing to open without crafting protection");
            UIStatus.Get()?.AddError("Duels deckbuilder is unavailable because crafting protection could not be installed.");
            aborted?.Invoke();
            return;
        }
        activeHero = heroId;
        activeClass = heroClass;
        activeHeroPower = heroPowerId;
        activeSignature = signatureTreasure;
        requiredDeckSize = startingDeckSize > 0 ? startingDeckSize : 15;
        eligibleCards = new HashSet<string>(legalCardIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        pendingInitialCards = null;
        pendingInitialPremiums = null;
        if (initialCards != null)
        {
            var rawCards = initialCards.ToList();
            var rawPremiums = initialPremiums?.ToList();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            pendingInitialCards = new List<string>();
            pendingInitialPremiums = new List<int>();
            for (int i = 0; i < rawCards.Count; i++)
            {
                string id = rawCards[i];
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                pendingInitialCards.Add(id);
                int p = rawPremiums != null && i < rawPremiums.Count && rawPremiums[i] >= 0 && rawPremiums[i] <= 3 ? rawPremiums[i] : 0;
                pendingInitialPremiums.Add(p);
            }
        }
        restoredCardSnapshot = null;
        restoredCardPremiumSnapshot = null;
        restoreSkippedCount = 0;
        legalSetIds = (seasonSets ?? Enumerable.Empty<int>()).Distinct().ToArray();
        onConfirmed = confirmRun;
        onAfterConfirm = afterConfirm;
        onSaveDraft = saveDraft;
        onAfterPause = afterPause;
        onAborted = aborted;
        StepActive = true;
        NativeCrafting.Suspended = true;
        filteringActive = false;
        opening = true;
        opened = false;
        pendingAbort = false;
        lastDeckReady = false;
        activeDeck = null;
        openedTray = null;
        filterLogged = false;
        log?.LogInfo("DUELS deck: opening native PVPDR deckbuilder hero=" + heroId + " class=" + heroClass
            + " sig=" + signatureTreasure + " eligible=" + eligibleCards.Count
            + " resume=" + (pendingInitialCards?.Count ?? 0));
        NativeUIProbe.Navigate(SceneMgr.Mode.COLLECTIONMANAGER);
    }

    internal static void Close()
    {
        StepActive = false;
        NativeCrafting.Suspended = false;
        filteringActive = false;
        opening = false;
        opened = false;
        pendingAbort = false;
        lastDeckReady = false;
        try
        {
            if (CraftingManager.IsInitialized && CraftingManager.Get() != null && CraftingManager.GetIsInCraftingMode())
                CraftingManager.Get().CancelCraftMode();
        }
        catch { }
        RestoreCollection();
        RemoveOwnBackHandler();
        if (activeDeck != null && CollectionManager.Get() != null)
        {
            try
            {
                var cm = CollectionManager.Get();
                if (IsTempDeck(cm.GetEditedDeck()))
                    AccessTools.Method(typeof(CollectionManager), "SetEditedDeck")?.Invoke(cm, new object[] { null, null });
                foreach (string field in new[] { "m_decks", "m_baseDecks" })
                {
                    var map = AccessTools.Field(typeof(CollectionManager), field)?.GetValue(cm);
                    if (map != null) AccessTools.Method(map.GetType(), "Remove", new[] { typeof(long) })?.Invoke(map, new object[] { TempDeckId });
                }
            }
            catch { }
        }
        activeDeck = null;
        eligibleCards = null;
        pendingInitialCards = null;
        pendingInitialPremiums = null;
        restoredCardSnapshot = null;
        restoredCardPremiumSnapshot = null;
        restoreSkippedCount = 0;
        onConfirmed = null;
        onAfterConfirm = null;
        onSaveDraft = null;
        onAfterPause = null;
        onAborted = null;
    }

    private static void CollectCardsAndPremiums(CollectionDeck deck, out List<string> cards, out List<int> premiums)
    {
        cards = new List<string>();
        premiums = new List<int>();
        if (deck == null) return;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (CollectionDeckSlot slot in deck.GetSlots())
        {
            if (slot == null || string.IsNullOrEmpty(slot.CardID) || slot.CardID == activeSignature) continue;
            if (!seen.Add(slot.CardID)) continue;
            cards.Add(slot.CardID);
            int best = 0;
            for (int p = 3; p >= 1; p--)
                if (slot.SlotCount((TAG_PREMIUM)p) > 0) { best = p; break; }
            premiums.Add(best);
        }
    }

    private static bool TryPauseAndClose(List<string> cards, List<int> premiums, bool requireSave)
    {
        Func<IReadOnlyList<string>, IReadOnlyList<int>, bool> save = onSaveDraft;
        Action exit = onAfterPause;
        var currentCards = cards ?? new List<string>();
        var currentPremiums = premiums ?? new List<int>();
        bool preserveUneditedPartialRestore = restoreSkippedCount > 0
            && restoredCardSnapshot != null
            && restoredCardPremiumSnapshot != null
            && currentCards.Count == restoredCardSnapshot.Count
            && currentCards.Select((cardId, i) =>
                restoredCardSnapshot.Contains(cardId)
                && restoredCardPremiumSnapshot.TryGetValue(cardId, out int prevP)
                && prevP == (i < currentPremiums.Count ? currentPremiums[i] : 0)).All(ok => ok);
        if (preserveUneditedPartialRestore)
        {
            Close();
            if (requireSave) exit?.Invoke();
            return true;
        }
        bool saved = true;
        if (save != null)
        {
            try { saved = save(currentCards, currentPremiums); }
            catch (Exception error)
            {
                log?.LogError("DUELS deck: save draft threw: " + error.Message);
                saved = false;
            }
        }
        if (requireSave && !saved) return false;
        Close();
        if (requireSave && saved) exit?.Invoke();
        return true;
    }

    private static void AbortWithoutSaving()
    {
        if (SceneMgr.IsInitialized() && SceneMgr.Get().IsTransitionNowOrPending())
        {
            pendingAbort = true;
            return;
        }
        pendingAbort = false;
        Action abort = onAborted;
        Close();
        abort?.Invoke();
    }

    internal static void Update()
    {
        if (pendingAbort)
        {
            if (!SceneMgr.IsInitialized() || SceneMgr.Get().IsTransitionNowOrPending()) return;
            pendingAbort = false;
            Action abort = onAborted;
            Close();
            abort?.Invoke();
            return;
        }
        if (!StepActive || !SceneMgr.IsInitialized()) return;
        SceneMgr.Mode mode = SceneMgr.Get().GetMode();
        if (mode != SceneMgr.Mode.COLLECTIONMANAGER)
        {
            if (opened)
            {
                CollectCardsAndPremiums(activeDeck, out var cards, out var premiums);
                TryPauseAndClose(cards, premiums, requireSave: false);
            }
            else if (!SceneMgr.Get().IsTransitioning() && mode != SceneMgr.Mode.ADVENTURE)
                AbortWithoutSaving();
            return;
        }
        if (opened)
        {
            var currentCm = CollectionManager.Get();
            if (currentCm != null && !IsTempDeck(currentCm.GetEditedDeck()))
            {
                CollectCardsAndPremiums(activeDeck, out var cards, out var premiums);
                TryPauseAndClose(cards, premiums, requireSave: false);
                return;
            }
            bool ready = CurrentCardCount >= requiredDeckSize;
            if (ready != lastDeckReady && openedTray != null)
            {
                lastDeckReady = ready;
                openedTray.UpdateDoneButtonText();
            }
        }
        if (!opening || SceneMgr.Get().IsTransitioning()) return;
        CollectionManager cm = CollectionManager.Get();
        CollectionDeckTray tray = CollectionDeckTray.Get();
        CollectionManagerDisplay display = cm?.GetCollectibleDisplay() as CollectionManagerDisplay;
        if (cm == null || tray == null || display == null || !cm.IsFullyLoaded() || !display.IsReady()) return;

        opening = false;
        try
        {
            // Lend Season 1 cards BEFORE populating restored slots so CollectionDeck.AddCard sees them as owned.
            LendCollection(cm);

            var deck = CreateTempDeck();
            var baseDeck = CreateTempDeck();
            foreach (var d in new[] { deck, baseDeck })
            {
                if (!string.IsNullOrEmpty(activeSignature))
                    d.AddDeckCard(activeSignature, TAG_PREMIUM.NORMAL, allowInvalid: true);
            }
            restoreSkippedCount = 0;
            restoredCardSnapshot = null;
            restoredCardPremiumSnapshot = null;
            if (pendingInitialCards != null)
            {
                int added = 0;
                for (int i = 0; i < pendingInitialCards.Count; i++)
                {
                    string cardId = pendingInitialCards[i];
                    if (string.IsNullOrEmpty(cardId) || cardId == activeSignature) continue;
                    TAG_PREMIUM premium = pendingInitialPremiums != null && i < pendingInitialPremiums.Count
                        && pendingInitialPremiums[i] >= 0 && pendingInitialPremiums[i] <= 3
                        ? (TAG_PREMIUM)pendingInitialPremiums[i] : TAG_PREMIUM.NORMAL;
                    TAG_PREMIUM usedPremium = premium;
                    bool ok = added < requiredDeckSize && eligibleCards.Contains(cardId)
                        && deck.AddDeckCard(cardId, premium, allowInvalid: true);
                    if (!ok && premium != TAG_PREMIUM.NORMAL && added < requiredDeckSize && eligibleCards.Contains(cardId))
                    {
                        usedPremium = TAG_PREMIUM.NORMAL;
                        ok = deck.AddDeckCard(cardId, TAG_PREMIUM.NORMAL, allowInvalid: true);
                    }
                    if (!ok)
                    {
                        restoreSkippedCount++;
                        continue;
                    }
                    baseDeck.AddDeckCard(cardId, usedPremium, allowInvalid: true);
                    added++;
                }
                if (restoreSkippedCount > 0)
                {
                    CollectCardsAndPremiums(deck, out var restoredCards, out var restoredPremiums);
                    restoredCardSnapshot = new HashSet<string>(restoredCards, StringComparer.Ordinal);
                    restoredCardPremiumSnapshot = new Dictionary<string, int>(StringComparer.Ordinal);
                    for (int i = 0; i < restoredCards.Count; i++)
                        restoredCardPremiumSnapshot[restoredCards[i]] = i < restoredPremiums.Count ? restoredPremiums[i] : 0;
                    log?.LogWarning("DUELS deck: skipped " + restoreSkippedCount + " saved card(s) on resume");
                    UIStatus.Get()?.AddInfo(restoreSkippedCount == 1
                        ? "1 saved card could not be restored. Edit your deck to update the saved draft."
                        : restoreSkippedCount + " saved cards could not be restored. Edit your deck to update the saved draft.");
                }
            }
            PutDeckMap(cm, "m_decks", deck);
            PutDeckMap(cm, "m_baseDecks", baseDeck);
            activeDeck = deck;

            openedTray = tray;
            filteringActive = true;
            AccessTools.Method(typeof(CollectionDeckTray), "EnterEditDeckModeForTavernBrawl")?.Invoke(tray, new object[] { deck, true });
            var enterMethod = AccessTools.Method(typeof(CollectionDeckTray), "EnterDeckEditForPVPDR");
            if (enterMethod != null) enterMethod.Invoke(tray, new object[] { deck });
            else tray.SetTrayMode(CollectionDeckTray.DeckContentTypes.Cards);
            display.SetViewMode(CollectionUtils.ViewMode.CARDS);
            AccessTools.Method(typeof(CollectionManagerDisplay), "FilterBySearchText")?.Invoke(display, new object[] { "" });
            opened = true;
            pendingInitialCards = null;
            lastDeckReady = CurrentCardCount >= requiredDeckSize;
            tray.UpdateDoneButtonText();
            UpdateDuelsPlate(tray);
            log?.LogInfo("DUELS deck: PVPDR deckbuilder opened (" + lentCards.Count + " season cards lent for this screen)");
        }
        catch (Exception error)
        {
            log?.LogError("DUELS deck: open failed: " + error);
            AbortWithoutSaving();
        }
    }

    private static void LendCollection(CollectionManager cm)
    {
        RestoreCollection();
        foreach (CollectibleCard card in cm.GetAllCards())
        {
            if (card == null || card.PremiumType != TAG_PREMIUM.NORMAL || !eligibleCards.Contains(card.CardId)) continue;
            int copies = card.Rarity == TAG_RARITY.LEGENDARY ? 1 : 2;
            if (card.OwnedCount >= copies) continue;
            lentCards.Add(new LentCard { Card = card, Owned = card.OwnedCount, Seen = card.SeenCount });
            card.OwnedCount = copies;
            card.SeenCount = Math.Max(card.SeenCount, copies);
        }
    }

    private static void RestoreCollection()
    {
        foreach (LentCard lent in lentCards)
        {
            try
            {
                lent.Card.OwnedCount = lent.Owned;
                lent.Card.SeenCount = lent.Seen;
            }
            catch { }
        }
        lentCards.Clear();
    }

    private static void UpdateDuelsPlate(CollectionDeckTray tray)
    {
        try
        {
            var section = tray.GetDecksContent()?.GetEditingTraySection();
            var box = section?.m_deckBox;
            if (box == null) return;
            box.SetDeckID(TempDeckId);
            box.SetDeckName("Duels Deck");
            AccessTools.Method(typeof(CollectionDeckBoxVisual), "UpdateInvalidCardCountIndicator")?.Invoke(box, null);
            var indicator = AccessTools.Field(typeof(CollectionDeckBoxVisual), "m_invalidCardCountIndicator")?.GetValue(box) as UnityEngine.GameObject;
            if (indicator != null) indicator.SetActive(false);
            foreach (var r in box.GetComponentsInChildren<UnityEngine.Renderer>(true))
            {
                string what = (r.name + " " + (r.sharedMaterial == null ? "" : r.sharedMaterial.name)).ToLowerInvariant();
                if (what.Contains("portrait") || what.Contains("hero") || what.Contains("legendary") || what.Contains("golden"))
                    r.enabled = false;
            }
            tray.GetCardsContent()?.TriggerCardCountUpdate();
        }
        catch (Exception error) { log?.LogWarning("DUELS deck plate update skipped: " + error.Message); }
    }

    private static void RemoveOwnBackHandler()
    {
        if (openedTray == null) return;
        try
        {
            var handler = (Navigation.NavigateBackHandler)Delegate.CreateDelegate(
                typeof(Navigation.NavigateBackHandler), openedTray, "OnBackOutOfContainerContents");
            Navigation.RemoveHandler(handler);
        }
        catch { }
        openedTray = null;
    }

    private static CollectionDeck CreateTempDeck() => new CollectionDeck {
        ID = TempDeckId,
        Type = DeckType.PVPDR_DECK,
        Name = "Duels Deck",
        HeroCardID = activeHero,
        FormatType = FormatType.FT_STANDARD,
    };

    private static void PutDeckMap(CollectionManager cm, string field, CollectionDeck deck)
    {
        var map = AccessTools.Field(typeof(CollectionManager), field)?.GetValue(cm);
        if (map != null) AccessTools.Method(map.GetType(), "set_Item")?.Invoke(map, new object[] { TempDeckId, deck });
    }

    private static bool IsEditingTempDeck() =>
        StepActive && IsTempDeck(CollectionManager.Get()?.GetEditedDeck());

    private static bool IsEligible(EntityDef def) =>
        IsEditingTempDeck() && eligibleCards != null && def != null && eligibleCards.Contains(def.GetCardId());

    private static bool IsEligible(string cardId) =>
        IsEditingTempDeck() && eligibleCards != null && !string.IsNullOrEmpty(cardId) && eligibleCards.Contains(cardId);

    private static bool BackOutPressed()
    {
        if (!StepActive) return true;
        if (!opened || !IsTempDeck(activeDeck))
        {
            AbortWithoutSaving();
            return false;
        }
        CollectCardsAndPremiums(activeDeck, out var backCards, out var backPremiums);
        if (!TryPauseAndClose(backCards, backPremiums, requireSave: true) && openedTray != null)
            Navigation.PushUnique(openedTray.OnBackOutOfContainerContents);
        return false;
    }

    private static void UpdateDuelsDoneButton(CollectionDeckTray __instance)
    {
        if (!IsEditingTempDeck() || __instance?.m_doneButton == null) return;
        bool ready = CurrentCardCount >= requiredDeckSize;
        var backArrow = __instance.m_backArrow;
        if (ready)
        {
            __instance.m_doneButton.SetText(NativeStrings.Get("GLOBAL_DONE", "Done"));
            if (backArrow != null) backArrow.SetActive(false);
        }
        else if (backArrow != null)
        {
            __instance.m_doneButton.SetText(string.Empty);
            backArrow.SetActive(true);
        }
        else
        {
            __instance.m_doneButton.SetText(NativeStrings.Get("GLOBAL_BACK", "Back"));
        }
    }

    private static int lastCraftBlockFrame = -1;

    private static bool BlockCraftingInDuels()
    {
        if (!StepActive) return true;
        if (lastCraftBlockFrame != UnityEngine.Time.frameCount)
        {
            lastCraftBlockFrame = UnityEngine.Time.frameCount;
            UIStatus.Get()?.AddError("Finish or exit your Duels deck before crafting cards.");
        }
        return false;
    }

    private static bool BlockCanCraftInDuels(ref CraftingManager.CanCraftCardResult __result)
    {
        if (!StepActive) return true;
        __result = CraftingManager.CanCraftCardResult.NotCraftable;
        return false;
    }

    private static bool BlockCraftActionInDuels() => !StepActive;

    [HarmonyPriority(Priority.First)]
    private static bool BlockMassDisenchantInDuels() => !StepActive;

    [HarmonyPriority(Priority.Last)]
    private static void HideCraftingButtonsInDuels(CraftingUI __instance)
    {
        if (!StepActive || __instance == null) return;
        try
        {
            __instance.m_buttonCreate?.DisableButton();
            __instance.m_buttonDisenchant?.DisableButton();
            AccessTools.Method(typeof(CraftingUI), "SetCreateCostBarActive")?.Invoke(__instance, new object[] { false });
            AccessTools.Method(typeof(CraftingUI), "SetDisenchantCostBarActive")?.Invoke(__instance, new object[] { false });
            if (__instance.m_soulboundNotification != null)
            {
                __instance.m_soulboundNotification.SetActive(true);
                AccessTools.Field(typeof(CraftingUI), "m_activeObject")?.SetValue(__instance, __instance.m_soulboundNotification);
                SetUberText(AccessTools.Field(typeof(CraftingUI), "m_soulboundTitle")?.GetValue(__instance), "Duels Deckbuilder");
                SetUberText(AccessTools.Field(typeof(CraftingUI), "m_soulboundDesc")?.GetValue(__instance), "Crafting is disabled while building a Duels deck.");
            }
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS inspect overlay update skipped: " + error.Message);
        }
    }

    private static void SetUberText(object label, string text)
    {
        if (label == null) return;
        AccessTools.Property(label.GetType(), "Text")?.SetValue(label, text, null);
    }

    [HarmonyPriority(Priority.First)]
    private static bool SkipTempDeckSend(CollectionDeck __instance) => !IsTempDeck(__instance);

    private static bool NoDeckHelper() => !(StepActive && IsTempDeck(CollectionManager.Get()?.GetEditedDeck()));

    private static bool NoDeckOptions() => !(StepActive && IsTempDeck(CollectionManager.Get()?.GetEditedDeck()));

    private static bool HideConvertButton(ref bool __result)
    {
        if (!StepActive || !IsTempDeck(CollectionManager.Get()?.GetEditedDeck())) return true;
        __result = false;
        return false;
    }

    private static bool ProtectSignatureDeckRemove(CollectionDeck __instance, string __0, ref bool __result)
    {
        if (!StepActive || !IsTempDeck(__instance) || string.IsNullOrEmpty(activeSignature) || __0 != activeSignature) return true;
        __result = false;
        return false;
    }

    private static bool ProtectSignatureTrayRemove(string __0)
    {
        if (!IsEditingTempDeck() || string.IsNullOrEmpty(activeSignature) || __0 != activeSignature) return true;
        return false;
    }

    private static bool ProtectSignatureGrab(DeckTrayDeckTileVisual __0, ref bool __result)
    {
        if (!IsEditingTempDeck() || string.IsNullOrEmpty(activeSignature) || __0 == null) return true;
        if (__0.GetCardID() == activeSignature)
        {
            __result = false;
            return false;
        }
        return true;
    }

    private static bool EnforceSingleton(CollectionDeck __instance, string cardID, ref bool __result)
    {
        if (!StepActive || !IsTempDeck(__instance)) return true;
        if (string.IsNullOrEmpty(cardID)) return true;
        if (__instance.GetCardIdCount(cardID, true, false) >= 1)
        {
            __result = false;
            return false;
        }
        return true;
    }

    private static readonly HashSet<int> suppressedDeckTips = new HashSet<int> { 217, 234, 240, 268, 269, 279, 280, 281, 282 };

    [HarmonyPriority(Priority.Last)]
    private static void SuppressDeckTips(Option __0, ref bool __1, ref bool __result)
    {
        if (!StepActive || !suppressedDeckTips.Contains((int)__0)) return;
        __1 = true;
        __result = true;
    }

    [HarmonyPriority(Priority.Last)]
    private static void SignatureSlotValid(CollectionDeck __instance, CollectionDeckSlot __0, ref bool __result)
    {
        if (!StepActive || !IsTempDeck(__instance) || __0 == null || string.IsNullOrEmpty(activeSignature)) return;
        if (__0.CardID == activeSignature) __result = true;
    }

    private static void IgnoreSignatureInvalid(CollectionDeck __instance, ref int __result)
    {
        if (!StepActive || !IsTempDeck(__instance) || __result <= 0 || string.IsNullOrEmpty(activeSignature)) return;
        if (__instance.GetCardIdCount(activeSignature, true, false) > 0)
            __result = Math.Max(0, __result - 1);
    }

    private static void DuelsDeckSize(CollectionDeck __0, ref int __result)
    {
        if (!IsEditingTempDeck()) return;
        if (__0 != null && !IsTempDeck(__0)) return;
        __result = requiredDeckSize + (string.IsNullOrEmpty(activeSignature) ? 0 : 1);
    }

    [HarmonyPriority(Priority.Last)]
    private static void DuelsSingletonMaxCopies(CollectionDeck __1, ref int __result)
    {
        if (StepActive && IsTempDeck(__1)) __result = 1;
    }

    [HarmonyPriority(Priority.Last)]
    private static void DuelsSingletonMaxCopiesInDeck(CollectionDeck __1, ref int __result)
    {
        if (StepActive && IsTempDeck(__1)) __result = 1;
    }

    [HarmonyPriority(Priority.Last)]
    private static void HideTempDeckInvalidIndicator(CollectionDeckBoxVisual __instance, ref bool __result)
    {
        if (StepActive && __instance != null && IsTempDeck(__instance.GetCollectionDeck()))
            __result = false;
    }

    private static void OverrideDuelsDeckInfoHeroPower(ref string __1)
    {
        if (StepActive && !string.IsNullOrEmpty(activeHeroPower) && IsTempDeck(CollectionManager.Get()?.GetEditedDeck()))
            __1 = activeHeroPower;
    }

    [HarmonyPriority(Priority.Last)]
    private static void AdmitNotWild(EntityDef __0, ref bool __result)
    {
        if (__result && IsEligible(__0)) __result = false;
    }

    [HarmonyPriority(Priority.Last)]
    private static void AdmitStandard(EntityDef __0, ref bool __result)
    {
        if (!__result && IsEligible(__0)) __result = true;
    }

    [HarmonyPriority(Priority.Last)]
    private static void AdmitValidFormat(EntityDef __1, ref bool __result)
    {
        if (!__result && IsEligible(__1)) __result = true;
    }

    [HarmonyPriority(Priority.Last)]
    private static void AdmitEventInDuels(string __0, ref bool __result)
    {
        if (!__result && IsEligible(__0)) __result = true;
    }

    [HarmonyPriority(Priority.Last)]
    private static void AdmitNotBanned(EntityDef __1, ref bool __result)
    {
        if (__result && IsEligible(__1)) __result = false;
    }

    private static void DuelsCardCountDisplay(ref int cardCount, ref int maxCount)
    {
        if (!IsEditingTempDeck() || string.IsNullOrEmpty(activeSignature)) return;
        int sigCount = activeDeck?.GetCardIdCount(activeSignature, true, false) ?? 0;
        cardCount = Math.Max(0, cardCount - sigCount);
        maxCount = requiredDeckSize;
    }

    [HarmonyPriority(Priority.First)]
    private static void ExpandFindCardSets(ref TAG_CARD_SET[] theseCardSets)
    {
        // Only expand multi-set default filters (Standard/All Sets); honor an explicit single-expansion pick.
        if (!filteringActive || !IsEditingTempDeck() || theseCardSets == null || theseCardSets.Length <= 1 || legalSetIds.Length == 0) return;
        var expanded = new HashSet<TAG_CARD_SET>(theseCardSets);
        foreach (int setId in legalSetIds) expanded.Add((TAG_CARD_SET)setId);
        theseCardSets = expanded.ToArray();
    }

    [HarmonyPriority(Priority.Last)]
    private static void FilterToEligible(ref CollectionManager.FindCardsResult __result)
    {
        if (!filteringActive || !IsEditingTempDeck() || eligibleCards == null || __result?.m_cards == null) return;
        int before = __result.m_cards.Count;
        __result.m_cards.RemoveAll(c => c == null || !eligibleCards.Contains(c.CardId));
        if (!filterLogged)
        {
            filterLogged = true;
            log?.LogInfo("DUELS deck: collection filter " + before + " -> " + __result.m_cards.Count + " cards");
        }
    }

    private static bool DonePressed(CollectionDeckTray __instance)
    {
        if (!StepActive) return true;
        if (!opened || !IsTempDeck(activeDeck))
        {
            AbortWithoutSaving();
            return false;
        }
        CollectionDeck editing = CollectionManager.Get()?.GetEditedDeck();
        if (!IsTempDeck(editing)) return true;

        CollectCardsAndPremiums(editing, out var cards, out var premiums);
        if (cards.Count >= requiredDeckSize)
        {
            Func<IReadOnlyList<string>, IReadOnlyList<int>, bool> confirm = onConfirmed;
            Action after = onAfterConfirm;
            bool started = true;
            if (confirm != null)
            {
                try { started = confirm(cards.Take(requiredDeckSize).ToList(), premiums.Take(requiredDeckSize).ToList()); }
                catch (Exception error)
                {
                    log?.LogError("DUELS deck: confirm run threw: " + error.Message);
                    started = false;
                }
            }
            if (!started) return false;
            Close();
            after?.Invoke();
            return false;
        }
        log?.LogInfo("DUELS deck: pausing incomplete draft (" + cards.Count + "/" + requiredDeckSize + ")");
        TryPauseAndClose(cards, premiums, requireSave: true);
        return false;
    }

    private static void PatchAllOverloads(Harmony harmony, Type type, string method, string prefix)
    {
        try
        {
            var targets = AccessTools.GetDeclaredMethods(type).Where(m => m.Name == method).ToList();
            if (targets.Count == 0) { log?.LogWarning("DUELS deck: missing " + type.Name + "." + method); return; }
            foreach (var target in targets)
            {
                try
                {
                    harmony.Patch(target, prefix: new HarmonyMethod(typeof(NativeDuelsDeck), prefix));
                }
                catch (Exception inner)
                {
                    log?.LogWarning("DUELS deck: overload " + type.Name + "." + target + " skipped: " + inner.Message);
                }
            }
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS deck: patch " + type.Name + "." + method + " skipped: " + error.Message);
        }
    }

    private static bool TryPatch(Harmony harmony, Type type, string method, string prefix = null, string postfix = null, Type[] args = null)
    {
        try
        {
            var target = args == null ? AccessTools.Method(type, method) : AccessTools.Method(type, method, args);
            if (target == null) { log?.LogWarning("DUELS deck: missing " + type.Name + "." + method); return false; }
            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(NativeDuelsDeck), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(NativeDuelsDeck), postfix));
            return true;
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS deck: patch " + type.Name + "." + method + " skipped: " + error.Message);
            return false;
        }
    }
}
