using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using PegasusShared;

// Native 15-card singleton Duels deckbuilder using the client's own CollectionManager in PVPDR_DECK mode
// (CollectionDeckTray.EnterDeckEditForPVPDR). The deck uses a negative temporary ID so it is never sent to a server
// or saved to LocalDecks. On Done, cards are validated against RunEngine.ValidateStartingDeck and passed back to
// NativeDuelsMode to start the Duels run.
internal static class NativeDuelsDeck
{
    internal const long TempDeckId = -642001;

    private static ManualLogSource log;
    private static Action<IReadOnlyList<string>> onConfirmed;
    private static Action onCancelled;
    private static string activeHero;
    private static string activeClass;
    private static string activeSignature;
    private static HashSet<string> eligibleCards;
    private static int requiredDeckSize = 15;
    private static bool opening;
    private static bool opened;
    private static CollectionDeck activeDeck;

    internal static bool StepActive { get; private set; }

    internal static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        TryPatch(harmony, typeof(CollectionDeck), "SendChanges", prefix: nameof(SkipTempDeckSend));
        TryPatch(harmony, typeof(CollectionDeckTray), "DoneButtonPress", prefix: nameof(DonePressed));
        TryPatch(harmony, typeof(CollectionDeck), "GetTotalInvalidCardCount", postfix: nameof(IgnoreSignatureInvalid));
        TryPatch(harmony, typeof(CollectionDeck), "AddCard", prefix: nameof(EnforceSingleton),
            args: new[] { typeof(string), typeof(TAG_PREMIUM), typeof(int), typeof(bool), typeof(EntityDef), typeof(DeckRule.RuleType[]) });

        foreach (string method in new[] { "GetDeckSize", "GetMinimumAllowedDeckSize", "GetDeckSizeWhileEditing" })
            TryPatch(harmony, typeof(DeckRuleset), method, postfix: nameof(DuelsDeckSize));
        foreach (string method in new[] { "GetMaximumDeckSize", "GetMinimumDeckSize" })
            TryPatch(harmony, typeof(DeckRule_DeckSize), method, postfix: nameof(DuelsDeckSize));

        foreach (string method in new[] { "GenerateResults", "GenerateUnOrderedResults" })
            TryPatch(harmony, typeof(CollectibleCardFilter), method, postfix: nameof(FilterToEligible));
    }

    internal static bool IsTempDeck(CollectionDeck deck) => deck != null && deck.ID == TempDeckId;

    internal static void Open(string heroId, string heroClass, string signatureTreasure, int startingDeckSize,
        IEnumerable<string> legalCardIds, Action<IReadOnlyList<string>> confirmed, Action cancelled)
    {
        activeHero = heroId;
        activeClass = heroClass;
        activeSignature = signatureTreasure;
        requiredDeckSize = startingDeckSize > 0 ? startingDeckSize : 15;
        eligibleCards = new HashSet<string>(legalCardIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        onConfirmed = confirmed;
        onCancelled = cancelled;
        StepActive = true;
        opening = true;
        opened = false;
        activeDeck = null;
        log?.LogInfo("DUELS deck: opening native PVPDR deckbuilder hero=" + heroId + " class=" + heroClass
            + " sig=" + signatureTreasure + " eligible=" + eligibleCards.Count);
        NativeUIProbe.Navigate(SceneMgr.Mode.COLLECTIONMANAGER);
    }

    internal static void Close()
    {
        StepActive = false;
        opening = false;
        opened = false;
        if (activeDeck != null && CollectionManager.Get() != null)
        {
            try { CollectionManager.Get().GetDecks()?.Remove(TempDeckId); }
            catch { }
        }
        activeDeck = null;
        eligibleCards = null;
    }

    internal static void Update()
    {
        if (!StepActive || !SceneMgr.IsInitialized()) return;
        SceneMgr.Mode mode = SceneMgr.Get().GetMode();
        if (mode != SceneMgr.Mode.COLLECTIONMANAGER)
        {
            if (opened)
            {
                Action cancel = onCancelled;
                Close();
                cancel?.Invoke();
            }
            return;
        }
        if (!opening || SceneMgr.Get().IsTransitioning()) return;
        CollectionManager cm = CollectionManager.Get();
        CollectionDeckTray tray = CollectionDeckTray.Get();
        if (cm == null || tray == null || !cm.IsFullyLoaded()) return;

        opening = false;
        try
        {
            var decks = cm.GetDecks();
            if (decks != null && decks.ContainsKey(TempDeckId)) decks.Remove(TempDeckId);

            var deck = new CollectionDeck {
                ID = TempDeckId,
                Type = DeckType.PVPDR_DECK,
                Name = "Duels Deck",
                HeroCardID = activeHero,
                FormatType = FormatType.FT_WILD,
            };
            if (!string.IsNullOrEmpty(activeSignature))
                deck.AddCard(activeSignature, TAG_PREMIUM.NORMAL, 1, false, null);
            if (decks != null) decks[TempDeckId] = deck;
            activeDeck = deck;

            cm.StartEditingDeck(deck);
            var enterMethod = AccessTools.Method(typeof(CollectionDeckTray), "EnterDeckEditForPVPDR");
            if (enterMethod != null) enterMethod.Invoke(tray, new object[] { deck });
            else tray.SetTrayMode(CollectionDeckTray.DeckContentTypes.Cards);
            opened = true;
            log?.LogInfo("DUELS deck: PVPDR deckbuilder opened");
        }
        catch (Exception error)
        {
            log?.LogError("DUELS deck: open failed: " + error);
            Action cancel = onCancelled;
            Close();
            cancel?.Invoke();
        }
    }

    [HarmonyPriority(Priority.First)]
    private static bool SkipTempDeckSend(CollectionDeck __instance) => !IsTempDeck(__instance);

    private static bool EnforceSingleton(CollectionDeck __instance, string cardID, ref bool __result)
    {
        if (!StepActive || !IsTempDeck(__instance)) return true;
        if (string.IsNullOrEmpty(cardID)) return true;
        if (__instance.GetCardIdCount(cardID) >= 1)
        {
            __result = false;
            return false;
        }
        return true;
    }

    private static void IgnoreSignatureInvalid(CollectionDeck __instance, ref int __result)
    {
        if (!StepActive || !IsTempDeck(__instance) || __result <= 0 || string.IsNullOrEmpty(activeSignature)) return;
        if (__instance.GetCardIdCount(activeSignature) > 0)
            __result = Math.Max(0, __result - 1);
    }

    private static void DuelsDeckSize(ref int __result)
    {
        if (!StepActive) return;
        __result = requiredDeckSize + (string.IsNullOrEmpty(activeSignature) ? 0 : 1);
    }

    private static void FilterToEligible(ref List<CollectibleCard> __result)
    {
        if (!StepActive || eligibleCards == null || __result == null) return;
        __result.RemoveAll(c => c == null || !eligibleCards.Contains(c.CardId));
    }

    private static bool DonePressed(CollectionDeckTray __instance)
    {
        if (!StepActive) return true;
        CollectionDeck editing = CollectionManager.Get()?.GetEditedDeck();
        if (!IsTempDeck(editing)) return true;

        var cards = new List<string>();
        foreach (CollectionDeckSlot slot in editing.GetSlots())
        {
            if (slot == null || string.IsNullOrEmpty(slot.CardID)) continue;
            if (slot.CardID == activeSignature) continue;
            for (int i = 0; i < slot.Count; i++) cards.Add(slot.CardID);
        }
        if (cards.Count != requiredDeckSize)
        {
            log?.LogInfo("DUELS deck: need " + requiredDeckSize + " cards, have " + cards.Count);
            return false;
        }
        Action<IReadOnlyList<string>> confirm = onConfirmed;
        Close();
        confirm?.Invoke(cards);
        return false;
    }

    private static void TryPatch(Harmony harmony, Type type, string method, string prefix = null, string postfix = null, Type[] args = null)
    {
        try
        {
            var target = args == null ? AccessTools.Method(type, method) : AccessTools.Method(type, method, args);
            if (target == null) { log?.LogWarning("DUELS deck: missing " + type.Name + "." + method); return; }
            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(NativeDuelsDeck), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(NativeDuelsDeck), postfix));
        }
        catch (Exception error)
        {
            log?.LogWarning("DUELS deck: patch " + type.Name + "." + method + " skipped: " + error.Message);
        }
    }
}
