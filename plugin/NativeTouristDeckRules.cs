using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

// Live 2026-12-27: offline the native Wild deck ruleset can bypass DeckRule_IsClassCardOrNeutral (e.g. empty
// server-delivered AppliesToSubset offline, or ruleset rule mismatch), letting non-ISLAND_VACATION cards appear
// clickable and addable on an unlocked Tourist class tab before failing at Done. Enforce the engine's exact class
// + Tourist set (1905) + 1-Tourist rules for active personal main decks while leaving sideboards, loaners, Arena
// and Brawl decks untouched.
internal static class NativeTouristDeckRules
{
    private sealed class FallbackDeckRule : DeckRule
    {
        public FallbackDeckRule(RuleType ruleType) { m_ruleType = ruleType; }
        public override bool IsDeckValid(CollectionDeck deck, List<RuleType> ignoreRules, out RuleInvalidReason reason) =>
            DefaultYes(out reason);
    }

    private static readonly DeckRule FallbackClassRule = new FallbackDeckRule(DeckRule.RuleType.IS_CLASS_CARD_OR_NEUTRAL);
    private static readonly DeckRule FallbackTouristLimitRule = new FallbackDeckRule(DeckRule.RuleType.TOURIST_LIMIT);

    private static Func<bool> isActive;
    private static Func<long, bool> hasPersonalDraft;
    private static Action<string> logInfo;
    private static Action<string> logWarning;
    private static readonly HashSet<string> loggedEditRulesets = new HashSet<string>(StringComparer.Ordinal);
    private static FieldInfo ruleSubsetIdField, ruleSubsetIsNotField, ruleSubsetField;

    internal static void Initialize(Harmony harmony, Func<bool> activeCheck, Func<long, bool> draftCheck,
        Action<string> info = null, Action<string> warning = null, bool patchFullClientBodies = true)
    {
        isActive = activeCheck;
        hasPersonalDraft = draftCheck;
        logInfo = info;
        logWarning = warning;
        harmony.Patch(AccessTools.Method(typeof(DeckRule_IsClassCardOrNeutral), nameof(DeckRule_IsClassCardOrNeutral.Filter))
            ?? throw new MissingMethodException(nameof(DeckRule_IsClassCardOrNeutral), nameof(DeckRule_IsClassCardOrNeutral.Filter)),
            prefix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalClassRuleFilter)));
        harmony.Patch(AccessTools.Method(typeof(DeckRule_IsClassCardOrNeutral), nameof(DeckRule_IsClassCardOrNeutral.CanAddToDeck))
            ?? throw new MissingMethodException(nameof(DeckRule_IsClassCardOrNeutral), nameof(DeckRule_IsClassCardOrNeutral.CanAddToDeck)),
            prefix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalClassRuleCanAdd)));
        harmony.Patch(AccessTools.Method(typeof(DeckRule_IsClassCardOrNeutral), nameof(DeckRule_IsClassCardOrNeutral.IsDeckValid))
            ?? throw new MissingMethodException(nameof(DeckRule_IsClassCardOrNeutral), nameof(DeckRule_IsClassCardOrNeutral.IsDeckValid)),
            prefix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalClassRuleDeckValid)));
        harmony.Patch(AccessTools.Method(typeof(DeckRule_TouristLimit), nameof(DeckRule_TouristLimit.CanAddToDeck))
            ?? throw new MissingMethodException(nameof(DeckRule_TouristLimit), nameof(DeckRule_TouristLimit.CanAddToDeck)),
            prefix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalTouristLimitCanAdd)));
        harmony.Patch(AccessTools.Method(typeof(DeckRule_TouristLimit), nameof(DeckRule_TouristLimit.IsDeckValid))
            ?? throw new MissingMethodException(nameof(DeckRule_TouristLimit), nameof(DeckRule_TouristLimit.IsDeckValid)),
            prefix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalTouristLimitDeckValid)));
        harmony.Patch(AccessTools.Method(typeof(DeckRuleset), nameof(DeckRuleset.Filter),
                new[] { typeof(EntityDef), typeof(CollectionDeck), typeof(DeckRule).MakeByRefType(), typeof(DeckRule.RuleType[]) })
            ?? throw new MissingMethodException(nameof(DeckRuleset), nameof(DeckRuleset.Filter)),
            postfix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalRulesetFilter)));
        harmony.Patch(NativeClientApi.RulesetCanAddSingleMethod,
            postfix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalRulesetCanAddSingle)));
        harmony.Patch(NativeClientApi.RulesetCanAddListMethod,
            postfix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalRulesetCanAddList)));
        if (patchFullClientBodies)
        {
            harmony.Patch(AccessTools.Method(typeof(DeckRuleset), nameof(DeckRuleset.IsDeckValid),
                    new[] { typeof(CollectionDeck), typeof(IList<DeckRuleViolation>).MakeByRefType(), typeof(DeckRule.RuleType[]) })
                ?? throw new MissingMethodException(nameof(DeckRuleset), nameof(DeckRuleset.IsDeckValid)),
                postfix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LocalRulesetDeckValid)));
            harmony.Patch(AccessTools.Method(typeof(CollectionManager), nameof(CollectionManager.StartEditingDeck),
                    new[] { typeof(CollectionDeck), typeof(object) })
                ?? throw new MissingMethodException(nameof(CollectionManager), nameof(CollectionManager.StartEditingDeck)),
                postfix: new HarmonyMethod(typeof(NativeTouristDeckRules), nameof(LogEditingDeckRuleset)));
        }
    }

    internal static bool IsIgnored(DeckRule.RuleType[] ignoreRules, DeckRule.RuleType rule) =>
        ignoreRules != null && Array.IndexOf(ignoreRules, rule) >= 0;

    private static bool HasRule(DeckRuleset ruleset, DeckRule.RuleType type)
    {
        var rules = ruleset?.Rules;
        if (rules == null) return false;
        for (int i = 0; i < rules.Count; i++)
            if (rules[i] != null && rules[i].Type == type && !rules[i].RuleIsNot) return true;
        return false;
    }

    private static bool IsPersonalMainDeck(CollectionDeck deck) =>
        isActive != null && isActive() && deck != null && !(deck is SideboardDeck)
        && NativeUIProjection.IsPersonalId(deck.ID)
        && hasPersonalDraft != null && hasPersonalDraft(deck.ID);

    private static readonly List<TAG_CLASS> NativeClassBuffer = new List<TAG_CLASS>(4);
    private static readonly List<int> NativeClassIntBuffer = new List<int>(4);

    internal static int CountDeckTourists(CollectionDeck deck)
    {
        if (deck == null) return 0;
        var slots = deck.GetSlotsIncludingSideboards();
        if (slots == null) return 0;
        int count = 0;
        foreach (var slot in slots)
        {
            if (slot == null || string.IsNullOrEmpty(slot.CardID)) continue;
            if (LocalDecks.IsNativeTouristCard(slot.CardID))
                count += Math.Max(1, slot.Count);
        }
        return count;
    }

    private static SabberStoneCore.Enums.CardClass ResolveActiveMainDeckTourist(CollectionDeck deck, SabberStoneCore.Enums.CardClass heroClass)
    {
        var slots = deck.GetSlots();
        if (slots == null) return SabberStoneCore.Enums.CardClass.INVALID;
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (slot == null || slot.Count <= 0 || string.IsNullOrEmpty(slot.CardID)) continue;
            if (!LocalDecks.TryGetCard(slot.CardID, out var card) || !LocalDecks.IsTourist(card)) continue;
            if (LocalDecks.IsAllowedInDeck(card, heroClass))
                return LocalDecks.TouristClass(card);
        }
        return SabberStoneCore.Enums.CardClass.INVALID;
    }

    // Class unlocking reads main-deck cards only (GetSlots); sideboard Tourists never unlock off-class cards.
    internal static bool CardAllowedByClassRule(EntityDef def, CollectionDeck deck, bool allowOffClassTouristForFilter)
    {
        if (def == null || deck == null) return true;
        string hero = NativeUIProbe.NativeBaseHero(deck);
        if (string.IsNullOrEmpty(hero) || !LocalDecks.PlayerHeroes.Contains(hero)) return true;
        var heroClass = LocalDecks.HeroClass(hero);
        string cardId = def.GetCardId();
        if (LocalDecks.TryGetCard(cardId, out var card))
        {
            if (LocalDecks.IsAllowedInDeck(card, heroClass)) return true;
            if ((int)card.Set != 1905) return false;
            if (!allowOffClassTouristForFilter && LocalDecks.IsTourist(card)) return false;
            if (card.Class == SabberStoneCore.Enums.CardClass.NEUTRAL && card[(SabberStoneCore.Enums.GameTag)476] == 0 && card.MultiClassGroup == 0)
                return false;
            var touristClass = ResolveActiveMainDeckTourist(deck, heroClass);
            if (touristClass == SabberStoneCore.Enums.CardClass.INVALID || touristClass == SabberStoneCore.Enums.CardClass.NEUTRAL)
                return false;
            return LocalDecks.IsAllowedInDeck(card, touristClass);
        }
        NativeClassBuffer.Clear();
        def.GetClasses(NativeClassBuffer);
        NativeClassIntBuffer.Clear();
        for (int i = 0; i < NativeClassBuffer.Count; i++) NativeClassIntBuffer.Add((int)NativeClassBuffer[i]);
        return LocalDecks.AllowsNativeCollectionCard(
            hero,
            deck.GetCardsWithCardID(),
            cardId,
            (int)def.GetCardSet(),
            NativeClassIntBuffer,
            def.GetTag((GAME_TAG)3228),
            allowOffClassTouristForFilter);
    }

    // Tourist cap counts main deck and sideboards combined, matching DeckbuildingRules and DeckRule_TouristLimit.IsDeckValid.
    internal static bool ExceedsTouristLimit(EntityDef def, CollectionDeck deck)
    {
        if (def == null || deck == null) return false;
        if (def.GetTag((GAME_TAG)3228) <= 0 && !LocalDecks.IsNativeTouristCard(def.GetCardId())) return false;
        return CountDeckTourists(deck) >= 1;
    }

    private static int CountInvalidClassCards(CollectionDeck deck)
    {
        string hero = NativeUIProbe.NativeBaseHero(deck);
        bool knownHero = !string.IsNullOrEmpty(hero) && LocalDecks.PlayerHeroes.Contains(hero);
        var heroClass = knownHero ? LocalDecks.HeroClass(hero) : SabberStoneCore.Enums.CardClass.INVALID;
        var touristClass = knownHero ? ResolveActiveMainDeckTourist(deck, heroClass) : SabberStoneCore.Enums.CardClass.INVALID;
        int invalidCount = 0;
        var slots = deck.GetSlots();
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (slot == null || string.IsNullOrEmpty(slot.CardID)) continue;
            bool ok;
            if (!knownHero) ok = true;
            else if (LocalDecks.TryGetCard(slot.CardID, out var card))
            {
                ok = LocalDecks.IsAllowedInDeck(card, heroClass)
                    || ((int)card.Set == 1905
                        && !LocalDecks.IsTourist(card)
                        && touristClass != SabberStoneCore.Enums.CardClass.INVALID
                        && touristClass != SabberStoneCore.Enums.CardClass.NEUTRAL
                        && (card.Class != SabberStoneCore.Enums.CardClass.NEUTRAL || card[(SabberStoneCore.Enums.GameTag)476] != 0 || card.MultiClassGroup != 0)
                        && LocalDecks.IsAllowedInDeck(card, touristClass));
            }
            else
            {
                EntityDef def = DefLoader.Get()?.GetEntityDef(slot.CardID);
                ok = def == null || CardAllowedByClassRule(def, deck, allowOffClassTouristForFilter: false);
            }
            if (!ok) invalidCount += slot.Count;
        }
        return invalidCount;
    }

    private static string RuleMessage(string key, string fallback, int? count = null)
    {
        try
        {
            string value = count.HasValue ? GameStrings.Format(key, count.Value) : GameStrings.Get(key);
            return string.IsNullOrEmpty(value) ? fallback : value;
        }
        catch (Exception) { return fallback; }
    }

    private static bool LocalClassRuleFilter(DeckRule_IsClassCardOrNeutral __instance, EntityDef def, CollectionDeck deck, ref bool __result)
    {
        try
        {
            if (def == null || !IsPersonalMainDeck(deck) || __instance.RuleIsNot) return true;
            __result = CardAllowedByClassRule(def, deck, allowOffClassTouristForFilter: true);
            return false;
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK tourist class filter failed: " + error); return true; }
    }

    private static bool LocalClassRuleCanAdd(DeckRule_IsClassCardOrNeutral __instance, EntityDef def, CollectionDeck deck,
        ref RuleInvalidReason reason, ref bool __result)
    {
        try
        {
            if (def == null || !IsPersonalMainDeck(deck) || __instance.RuleIsNot) return true;
            bool ok = CardAllowedByClassRule(def, deck, allowOffClassTouristForFilter: false);
            reason = ok ? null : new RuleInvalidReason(RuleMessage("GLUE_COLLECTION_LOCK_CARD_INVALID_CLASS", "Card does not belong to this class."), 0, false);
            __result = ok;
            return false;
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK tourist class add check failed: " + error); return true; }
    }

    private static bool LocalClassRuleDeckValid(DeckRule_IsClassCardOrNeutral __instance, CollectionDeck deck,
        ref RuleInvalidReason reason, ref bool __result)
    {
        try
        {
            if (!IsPersonalMainDeck(deck) || __instance.RuleIsNot) return true;
            int invalidCount = CountInvalidClassCards(deck);
            reason = invalidCount > 0
                ? new RuleInvalidReason(RuleMessage("GLUE_COLLECTION_DECK_RULE_INVALID_CLASS_CARD", "Invalid class cards in deck.", invalidCount), invalidCount, false)
                : null;
            __result = invalidCount == 0;
            return false;
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK tourist class deck validation failed: " + error); return true; }
    }

    private static bool LocalTouristLimitCanAdd(DeckRule_TouristLimit __instance, EntityDef def, CollectionDeck deck,
        ref RuleInvalidReason reason, ref bool __result)
    {
        try
        {
            if (def == null || !IsPersonalMainDeck(deck) || __instance.RuleIsNot) return true;
            if (!ExceedsTouristLimit(def, deck))
            {
                reason = null;
                __result = true;
                return false;
            }
            reason = new RuleInvalidReason(RuleMessage("GLUE_COLLECTION_DECK_RULE_TOO_MANY_TOURIST", "A deck may contain at most one Tourist card."), 0, false);
            __result = false;
            return false;
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK tourist limit add check failed: " + error); return true; }
    }

    private static bool LocalTouristLimitDeckValid(DeckRule_TouristLimit __instance, CollectionDeck deck,
        ref RuleInvalidReason reason, ref bool __result)
    {
        try
        {
            if (!IsPersonalMainDeck(deck) || __instance.RuleIsNot) return true;
            if (CountDeckTourists(deck) > 1)
            {
                reason = new RuleInvalidReason(RuleMessage("GLUE_COLLECTION_DECK_RULE_TOO_MANY_TOURIST", "A deck may contain at most one Tourist card."), 0, false);
                __result = false;
                return false;
            }
            reason = null;
            __result = true;
            return false;
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK tourist limit validation failed: " + error); return true; }
    }

    private static void LocalRulesetFilter(EntityDef entity, CollectionDeck deck, ref DeckRule brokenRule, DeckRule.RuleType[] ignoreRules, ref bool __result)
    {
        try
        {
            if (!__result || entity == null || !IsPersonalMainDeck(deck)) return;
            if (IsIgnored(ignoreRules, DeckRule.RuleType.IS_CLASS_CARD_OR_NEUTRAL)) return;
            if (!CardAllowedByClassRule(entity, deck, allowOffClassTouristForFilter: true))
            {
                brokenRule = FallbackClassRule;
                __result = false;
            }
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK ruleset filter check failed: " + error); }
    }

    private static void LocalRulesetCanAddSingle(DeckRuleset __instance, EntityDef def, CollectionDeck deck,
        ref RuleInvalidReason reason, ref DeckRule brokenRule, DeckRule.RuleType[] ignoreRules, ref bool __result)
    {
        try
        {
            if (!__result || def == null || !IsPersonalMainDeck(deck)) return;
            if (!IsIgnored(ignoreRules, DeckRule.RuleType.IS_CLASS_CARD_OR_NEUTRAL)
                && !CardAllowedByClassRule(def, deck, allowOffClassTouristForFilter: false))
            {
                reason = new RuleInvalidReason(RuleMessage("GLUE_COLLECTION_LOCK_CARD_INVALID_CLASS", "Card does not belong to this class."), 0, false);
                brokenRule = FallbackClassRule;
                __result = false;
                return;
            }
            if (!IsIgnored(ignoreRules, DeckRule.RuleType.TOURIST_LIMIT)
                && ExceedsTouristLimit(def, deck))
            {
                reason = new RuleInvalidReason(RuleMessage("GLUE_COLLECTION_DECK_RULE_TOO_MANY_TOURIST", "A deck may contain at most one Tourist card."), 0, false);
                brokenRule = FallbackTouristLimitRule;
                __result = false;
            }
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK ruleset add check failed: " + error); }
    }

    private static void LocalRulesetCanAddList(DeckRuleset __instance, EntityDef def, CollectionDeck deck,
        ref List<RuleInvalidReason> reasons, ref List<DeckRule> brokenRules, DeckRule.RuleType[] ignoreRules, ref bool __result)
    {
        try
        {
            if (def == null || !IsPersonalMainDeck(deck)) return;
            if (!IsIgnored(ignoreRules, DeckRule.RuleType.IS_CLASS_CARD_OR_NEUTRAL)
                && !HasRule(__instance, DeckRule.RuleType.IS_CLASS_CARD_OR_NEUTRAL)
                && !CardAllowedByClassRule(def, deck, allowOffClassTouristForFilter: false))
            {
                reasons ??= new List<RuleInvalidReason>();
                brokenRules ??= new List<DeckRule>();
                reasons.Add(new RuleInvalidReason(RuleMessage("GLUE_COLLECTION_LOCK_CARD_INVALID_CLASS", "Card does not belong to this class."), 0, false));
                brokenRules.Add(FallbackClassRule);
                __result = false;
            }
            if (!IsIgnored(ignoreRules, DeckRule.RuleType.TOURIST_LIMIT)
                && !HasRule(__instance, DeckRule.RuleType.TOURIST_LIMIT)
                && ExceedsTouristLimit(def, deck))
            {
                reasons ??= new List<RuleInvalidReason>();
                brokenRules ??= new List<DeckRule>();
                reasons.Add(new RuleInvalidReason(RuleMessage("GLUE_COLLECTION_DECK_RULE_TOO_MANY_TOURIST", "A deck may contain at most one Tourist card."), 0, false));
                brokenRules.Add(FallbackTouristLimitRule);
                __result = false;
            }
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK ruleset lock check failed: " + error); }
    }

    internal static void LocalRulesetDeckValid(DeckRuleset __instance, CollectionDeck deck,
        ref IList<DeckRuleViolation> violations, DeckRule.RuleType[] ignoreRules, ref bool __result)
    {
        try
        {
            if (!IsPersonalMainDeck(deck)) return;
            if (!IsIgnored(ignoreRules, DeckRule.RuleType.IS_CLASS_CARD_OR_NEUTRAL)
                && !HasRule(__instance, DeckRule.RuleType.IS_CLASS_CARD_OR_NEUTRAL))
            {
                int invalidCount = CountInvalidClassCards(deck);
                if (invalidCount > 0)
                {
                    violations ??= new List<DeckRuleViolation>();
                    violations.Add(new DeckRuleViolation(FallbackClassRule, RuleMessage("GLUE_COLLECTION_DECK_RULE_INVALID_CLASS_CARD", "Invalid class cards in deck.", invalidCount)));
                    __result = false;
                }
            }
            if (!IsIgnored(ignoreRules, DeckRule.RuleType.TOURIST_LIMIT)
                && !HasRule(__instance, DeckRule.RuleType.TOURIST_LIMIT)
                && CountDeckTourists(deck) > 1)
            {
                violations ??= new List<DeckRuleViolation>();
                violations.Add(new DeckRuleViolation(FallbackTouristLimitRule, RuleMessage("GLUE_COLLECTION_DECK_RULE_TOO_MANY_TOURIST", "A deck may contain at most one Tourist card.")));
                __result = false;
            }
        }
        catch (Exception error) { UnityEngine.Debug.LogError("NATIVE_DECK ruleset validation check failed: " + error); }
    }

    private static void LogEditingDeckRuleset(CollectionManager __instance, CollectionDeck deck)
    {
        try
        {
            if (isActive == null || !isActive() || deck == null || !NativeUIProjection.IsPersonalId(deck.ID)) return;
            DeckRuleset ruleset = __instance?.GetDeckRuleset();
            string key = deck.FormatType + ":" + (ruleset == null ? "null" : ruleset.Rules.Count.ToString());
            if (!loggedEditRulesets.Add(key)) return;
            if (ruleset == null)
            {
                logInfo?.Invoke("NATIVE_DECK ruleset format=" + deck.FormatType + " ruleset=null deckRuleset=" + (deck.GetRuleset() != null));
                return;
            }
            if (ruleSubsetIdField == null)
            {
                ruleSubsetIdField = AccessTools.Field(typeof(DeckRule), "m_appliesToSubsetId");
                ruleSubsetIsNotField = AccessTools.Field(typeof(DeckRule), "m_appliesToIsNot");
                ruleSubsetField = AccessTools.Field(typeof(DeckRule), "m_appliesToSubset");
            }
            string Describe(DeckRule rule)
            {
                var subset = ruleSubsetField?.GetValue(rule) as HashSet<string>;
                string extra = rule is DeckRule_TouristLimit limit ? " max=" + limit.MaxTourists : "";
                return rule.Type + "(subId=" + (ruleSubsetIdField?.GetValue(rule) ?? "?")
                    + ",subNot=" + (ruleSubsetIsNotField?.GetValue(rule) ?? "?")
                    + ",subCnt=" + (subset == null ? "null" : subset.Count.ToString())
                    + ",not=" + rule.RuleIsNot + ",showInv=" + rule.ShowInvalidCards + extra + ")";
            }
            var rules = ruleset.Rules;
            var interesting = rules.Where(r => r.Type == DeckRule.RuleType.IS_CLASS_CARD_OR_NEUTRAL
                || r.Type == DeckRule.RuleType.IS_DUAL_CLASS_CARD_OR_NEUTRAL
                || r.Type == DeckRule.RuleType.TOURIST_LIMIT).Select(Describe).ToArray();
            logInfo?.Invoke("NATIVE_DECK ruleset format=" + deck.FormatType + " count=" + rules.Count
                + " classAndTourist=[" + string.Join("; ", interesting) + "]"
                + " types=[" + string.Join(",", rules.Select(r => r.Type)) + "]");
        }
        catch (Exception error) { logWarning?.Invoke("NATIVE_DECK ruleset diagnostic failed: " + error.Message); }
    }
}
