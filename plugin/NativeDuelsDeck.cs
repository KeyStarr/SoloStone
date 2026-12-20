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
        TryPatch(harmony, typeof(GameUtils), "IsCardValidForFormat", postfix: nameof(AdmitInDuels),
            args: new[] { typeof(FormatType), typeof(EntityDef) });
        TryPatch(harmony, typeof(GameUtils), "IsCardGameplayEventActive", postfix: nameof(AdmitEventInDuels),
            args: new[] { typeof(string) });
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
            try
            {
                var cm = CollectionManager.Get();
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
            var deck = CreateTempDeck();
            var baseDeck = CreateTempDeck();
            foreach (var d in new[] { deck, baseDeck })
            {
                if (!string.IsNullOrEmpty(activeSignature))
                    d.AddCard(activeSignature, TAG_PREMIUM.NORMAL, 0, true);
            }
            PutDeckMap(cm, "m_decks", deck);
            PutDeckMap(cm, "m_baseDecks", baseDeck);
            activeDeck = deck;

            AccessTools.Method(typeof(CollectionDeckTray), "EnterEditDeckModeForTavernBrawl")?.Invoke(tray, new object[] { deck, true });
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

    private static CollectionDeck CreateTempDeck() => new CollectionDeck {
        ID = TempDeckId,
        Type = DeckType.PVPDR_DECK,
        Name = "Duels Deck",
        HeroCardID = activeHero,
        FormatType = FormatType.FT_WILD,
    };

    private static void PutDeckMap(CollectionManager cm, string field, CollectionDeck deck)
    {
        var map = AccessTools.Field(typeof(CollectionManager), field)?.GetValue(cm);
        if (map != null) AccessTools.Method(map.GetType(), "set_Item")?.Invoke(map, new object[] { TempDeckId, deck });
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

    private static void FilterToEligible(ref CollectionManager.FindCardsResult __result)
    {
        if (!StepActive || eligibleCards == null || __result?.m_cards == null) return;
        __result.m_cards.RemoveAll(c => c == null || !eligibleCards.Contains(c.CardId));
    }

    private static void AdmitInDuels(EntityDef def, ref bool __result)
    {
        if (StepActive && eligibleCards != null && def != null && eligibleCards.Contains(def.GetCardId()))
            __result = true;
    }

    private static void AdmitEventInDuels(string cardId, ref bool __result)
    {
        if (StepActive && eligibleCards != null && !string.IsNullOrEmpty(cardId) && eligibleCards.Contains(cardId))
            __result = true;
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
