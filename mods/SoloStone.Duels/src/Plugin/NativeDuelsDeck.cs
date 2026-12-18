using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using PegasusShared;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// The original Duels deck step: the client's Collection Manager in its Duels deck mode
    /// (CollectionDeckTray.EnterDeckEditForPVPDR, "Duels Deck" header and tray), editing a TEMPORARY in-memory deck of
    /// type PVPDR_DECK with the run's hero. The deck lives only in CollectionManager's in-memory maps while the screen
    /// is open: it is never sent to a server or to SoloStone's saved decks (CollectionDeck.SendChanges and SoloStone's
    /// SaveLocalDraft step aside for its id). "Done" validates the cards with the Duels rules (RunManager.ValidateDeck)
    /// and confirms the run's starting deck; then the Duels play mat opens.
    /// </summary>
    internal static class NativeDuelsDeck
    {
        internal const long DeckId = -911001;   // SoloStone deck ids are positive
        private static DuelsPlugin plugin;
        private static Action done;
        internal static bool Opened;
        private static bool opening;
        /// <summary>From the moment the Duels deck step starts (Collection Manager requested) until it ends: the
        /// Collection Manager's tips are created while its book opens, before the deck itself is open.</summary>
        internal static bool StepActive;
        private static CollectionDeckTray openedTray;
        private static readonly Dictionary<string, List<KeyValuePair<string, TAG_PREMIUM>>> drafts =
            new Dictionary<string, List<KeyValuePair<string, TAG_PREMIUM>>>();
        private static bool confirmed;
        private static HashSet<string> eligible;
        private static string treasure;
        [ThreadStatic] private static CollectionDeck rewardTrayDeck;
        private static readonly System.Reflection.FieldInfo rewardDeckField =
            AccessTools.Field(typeof(AdventureDungeonCrawlDeckTray), "m_deck");

        internal static void Install(DuelsPlugin owner, Harmony harmony, Action onDone, List<string> missing)
        {
            plugin = owner;
            done = onDone;
            Patch(harmony, typeof(CollectionDeck), "SendChanges", "BlockSend", missing);
            Patch(harmony, owner.SoloStone.GetType("NativeUIProbe", true), "SaveLocalDraft", "SoloStoneSkip", missing);
            Patch(harmony, typeof(CollectionDeckTray), "DoneButtonPress", "Done", missing);
            Patch(harmony, typeof(DeckTrayCardListContent), "ShowDeckHelper", "NoDeckHelper", missing);
            Patch(harmony, typeof(DeckTrayCardListContent), "ShowDeckHelpButtonIfNeeded", "NoDeckHelper", missing);
            // The Signature Treasure is a legitimate member of a Duels deck: the client counted it as an invalid card,
            // which is what showed "Replace Cards".
            Post(harmony, typeof(CollectionDeck), "GetTotalInvalidCardCount", "TreasureNotInvalid", missing);
            try
            {
                var seen = DuelsPlugin.Patch(typeof(NativeDuelsDeck), "TutorialsSeen");
                seen.priority = Priority.Last;
                harmony.Patch(AccessTools.Method(typeof(Options), "GetBoolImpl", new[] { typeof(Option), typeof(bool).MakeByRefType() }), postfix: seen);
            }
            catch (Exception error) { missing.Add("Options.GetBoolImpl (" + error.GetBaseException().Message + ")"); }
            // Deck size: the chosen cards plus the Signature Treasure (the original showed e.g. 11 = 10 + treasure).
            foreach (var m in new[] { "GetDeckSize", "GetMinimumAllowedDeckSize", "GetDeckSizeWhileEditing" })
                Post(harmony, typeof(DeckRuleset), m, "DeckSize", missing);
            foreach (var m in new[] { "GetMaximumDeckSize", "GetMinimumDeckSize" })
                Post(harmony, typeof(DeckRule_DeckSize), m, "DeckSize", missing);
            // One copy of each card in the deck (the collection may show x2).
            Patch(harmony, typeof(CollectionDeck), "AddCard", "OneCopy", missing,
                new[] { typeof(string), typeof(TAG_PREMIUM), typeof(int), typeof(bool), typeof(EntityDef), typeof(DeckRule.RuleType[]) });
            try
            {
                var target = AccessTools.Method(typeof(AdventureDungeonCrawlDeckTray), "AddCard",
                    new[] { typeof(string), typeof(Actor), typeof(Action) });
                harmony.Patch(target, prefix: DuelsPlugin.Patch(typeof(NativeDuelsDeck), "EnterRewardTrayAdd"),
                    finalizer: DuelsPlugin.Patch(typeof(NativeDuelsDeck), "LeaveRewardTrayAdd"));
            }
            catch (Exception error) { DuelsPlugin.Warn("reward tray card versions: " + error.GetBaseException().Message); }
            // 0.32: cards of the admitted expansions are Wild for the client (SoloStone's Standard rule, AnimationBugfix StandardLegality),
            // so a Standard deck refuses them. Inside Duels they are legal; every other screen keeps its own answer.
            foreach (var pair in new[] {
                new KeyValuePair<string, Type[]>("IsWildCard", new[] { typeof(EntityDef) }), new KeyValuePair<string, Type[]>("IsCardRotated", new[] { typeof(EntityDef), typeof(DateTime) }),
                new KeyValuePair<string, Type[]>("IsStandardCard", new[] { typeof(EntityDef) }), new KeyValuePair<string, Type[]>("IsCardValidForFormat", new[] { typeof(FormatType), typeof(EntityDef) }),
                new KeyValuePair<string, Type[]>("IsCardGameplayEventActive", new[] { typeof(string) }), new KeyValuePair<string, Type[]>("IsBanned", new[] { typeof(CollectionDeck), typeof(EntityDef) }) })
            {
                try
                {
                    var target = AccessTools.Method(typeof(GameUtils), pair.Key, pair.Value);
                    if (target == null) { missing.Add("GameUtils." + pair.Key); continue; }
                    var hm = DuelsPlugin.Patch(typeof(NativeDuelsDeck), "Admit" + pair.Key);
                    hm.priority = Priority.Last;   // after SoloStone's and AnimationBugfix's answers
                    harmony.Patch(target, postfix: hm);
                }
                catch (Exception error) { missing.Add("GameUtils." + pair.Key + " (" + error.GetBaseException().Message + ")"); }
            }
            try
            {
                var find = AccessTools.Method(typeof(CollectionManager), "FindCards");
                var hm = DuelsPlugin.Patch(typeof(NativeDuelsDeck), "AdmitSets");
                hm.priority = Priority.First;
                var legal = DuelsPlugin.Patch(typeof(NativeDuelsDeck), "OnlyEligible");
                legal.priority = Priority.Last;
                harmony.Patch(find, prefix: hm, postfix: legal);
            }
            catch (Exception error) { missing.Add("CollectionManager.FindCards (" + error.GetBaseException().Message + ")"); }
            // Like the original Duels deck screen: the collection shows only cards the Duels deck may hold.
            foreach (var m in new[] { "GenerateResults", "GenerateUnOrderedResults" })
            {
                try
                {
                    var target = AccessTools.Method(typeof(CollectibleCardFilter), m);
                    if (target == null) { missing.Add("CollectibleCardFilter." + m); continue; }
                    harmony.Patch(target, postfix: DuelsPlugin.Patch(typeof(NativeDuelsDeck), "OnlyEligible"));
                }
                catch (Exception error) { missing.Add("CollectibleCardFilter." + m + " (" + error.GetBaseException().Message + ")"); }
            }
        }

        private static void Post(Harmony harmony, Type type, string method, string patch, List<string> missing)
        {
            try
            {
                var target = AccessTools.Method(type, method);
                if (target == null) { missing.Add(type.Name + "." + method); return; }
                harmony.Patch(target, postfix: DuelsPlugin.Patch(typeof(NativeDuelsDeck), patch));
            }
            catch (Exception error) { missing.Add(type.Name + "." + method + " (" + error.GetBaseException().Message + ")"); }
        }

        private static void Patch(Harmony harmony, Type type, string method, string patch, List<string> missing, Type[] args = null)
        {
            try
            {
                var target = args == null ? AccessTools.Method(type, method) : AccessTools.Method(type, method, args);
                if (target == null) { missing.Add(type.Name + "." + method); return; }
                var hm = DuelsPlugin.Patch(typeof(NativeDuelsDeck), patch);
                hm.priority = Priority.First;
                harmony.Patch(target, prefix: hm);
            }
            catch (Exception error) { missing.Add(type.Name + "." + method + " (" + error.GetBaseException().Message + ")"); }
        }

        private static void Log(string line) { DuelsPlugin.Log("native deck " + line); }

        private static bool IsOurs(CollectionDeck deck) { return deck != null && deck.ID == DeckId; }

        /// <summary>True when the Collection Manager is loaded far enough to open a deck for editing.</summary>
        internal static bool CanOpen()
        {
            var manager = CollectionManager.Get();
            var display = manager == null ? null : manager.GetCollectibleDisplay();
            return display != null && display.IsReady() && CollectionDeckTray.Get() != null;
        }

        internal static void Open()
        {
            var run = plugin.Runs.Current;
            var manager = CollectionManager.Get();
            var deck = NewDeck(run);
            var baseDeck = NewDeck(run);
            Put(manager, "m_decks", deck);
            Put(manager, "m_baseDecks", baseDeck);
            eligible = new HashSet<string>(plugin.Runs.Pool.Eligible(run.HeroClasses).Select(c => c.Id));
            treasure = run.SignatureTreasureId;
            // The Signature Treasure sits in the Duels deck as its 16th card (not counted by the 15-card rule).
            foreach (var d in new[] { deck, baseDeck })
                try
                {
                    bool added = d.AddCard(treasure, TAG_PREMIUM.NORMAL, 0, true);
                    if (d == deck) Log("Signature Treasure in the deck: " + added);
                }
                catch (Exception error) { Log("Signature Treasure not added: " + error.GetBaseException().Message); }
            confirmed = false;
            Opened = true; // The editor queries the collection before its open call returns.
            opening = true;
            try
            {
                LendCollection();
                List<KeyValuePair<string, TAG_PREMIUM>> draft;
                if (drafts.TryGetValue(run.RunId, out draft))
                {
                    int restored = 0;
                    foreach (var card in draft)
                        if (deck.AddCard(card.Key, card.Value, 0, false)
                            || (card.Value != TAG_PREMIUM.NORMAL && deck.AddCard(card.Key, TAG_PREMIUM.NORMAL, 0, false)))
                            restored++;
                    Log("draft restored: " + restored + " of " + draft.Count + " cards from the unfinished Duels deck");
                }
                var tray = CollectionDeckTray.Get();
                openedTray = tray;
                AccessTools.Method(typeof(CollectionDeckTray), "EnterEditDeckModeForTavernBrawl").Invoke(tray, new object[] { deck, true });
                AccessTools.Method(typeof(CollectionDeckTray), "EnterDeckEditForPVPDR").Invoke(tray, new object[] { deck });
            }
            finally { opening = false; }
            DuelsPlate();
            TraceDeck("opened", deck);
            Log("opened: temporary Duels deck " + DeckId + " for " + run.HeroName + " (" + run.HeroCardId + "), "
                + plugin.Rules.StartingDeckSize + " cards + Signature Treasure " + run.SignatureTreasureId);
        }

        private static CollectionDeck NewDeck(DuelsRunState run)
        {
            var deck = new CollectionDeck();
            deck.ID = DeckId;
            deck.Type = DeckType.PVPDR_DECK;
            deck.HeroCardID = run.HeroCardId;
            deck.Name = "Duels Deck";
            deck.FormatType = FormatType.FT_STANDARD;
            return deck;
        }

        private static void Put(CollectionManager manager, string field, CollectionDeck deck)
        {
            var map = AccessTools.Field(typeof(CollectionManager), field).GetValue(manager);
            AccessTools.Method(map.GetType(), "set_Item").Invoke(map, new object[] { DeckId, deck });
        }

        /// <summary>Removes the temporary deck from the Collection Manager (after Done, or when the screen is left).</summary>
        internal static void Cleanup()
        {
            StepActive = false;
            opening = false;
            if (!Opened) return;
            Opened = false;
            try
            {
                var edited = CollectionManager.Get() == null ? null : CollectionManager.Get().GetEditedDeck();
                var run = plugin.Runs.Current;
                if (!confirmed && IsOurs(edited) && run != null && run.Phase == RunPhase.DeckBuild)
                {
                    drafts[run.RunId] = CardVersions(edited).ToList();
                    Log("unfinished Duels deck kept as a draft: " + drafts[run.RunId].Count + " cards");
                }
            }
            catch (Exception error) { Log("draft: " + error.GetBaseException().Message); }
            RestoreCollection();
            RemoveOwnBackHandler();
            try
            {
                var manager = CollectionManager.Get();
                if (manager == null) return;
                if (IsOurs(manager.GetEditedDeck())) AccessTools.Method(typeof(CollectionManager), "SetEditedDeck").Invoke(manager, new object[] { null, null });
                foreach (var field in new[] { "m_decks", "m_baseDecks" })
                {
                    var map = AccessTools.Field(typeof(CollectionManager), field).GetValue(manager);
                    AccessTools.Method(map.GetType(), "Remove", new[] { typeof(long) }).Invoke(map, new object[] { DeckId });
                }
                Log("temporary Duels deck removed from the Collection Manager");
            }
            catch (Exception error) { DuelsPlugin.Warn("native deck cleanup: " + error.GetBaseException().Message); }
        }

        // ---- 0.32: the admitted expansions (Engine\ExtraSets) --------------------------------------------------------------

        /// <summary>A Duels screen is open (deck step or the play mat with its deck tray).</summary>
        private static bool InDuels { get { return Opened || StepActive || NativeDuelsUI.Active; } }

        private static bool Admitted(string cardId) { return cardId != null && SoloStoneMods.Duels.Engine.ExtraSets.Admitted.Contains(cardId); }
        private static bool Admitted(EntityDef def) { return def != null && Admitted(def.GetCardId()); }

        private static void AdmitIsWildCard(EntityDef __0, ref bool __result) { if (__result && InDuels && Admitted(__0)) __result = false; }
        private static void AdmitIsCardRotated(EntityDef __0, ref bool __result) { if (__result && InDuels && Admitted(__0)) __result = false; }
        private static void AdmitIsStandardCard(EntityDef __0, ref bool __result) { if (!__result && InDuels && Admitted(__0)) __result = true; }
        private static void AdmitIsCardValidForFormat(EntityDef __1, ref bool __result) { if (!__result && InDuels && Admitted(__1)) __result = true; }
        private static void AdmitIsCardGameplayEventActive(string __0, ref bool __result) { if (!__result && InDuels && Admitted(__0)) __result = true; }
        private static void AdmitIsBanned(CollectionDeck __0, EntityDef __1, ref bool __result) { if (__result && InDuels && Admitted(__1)) __result = false; }

        /// <summary>The Collection's "Standard" view is a list of sets: the admitted sets join it while the Duels deck is edited (a
        /// single chosen set stays as it is). OnlyEligible then keeps the Duels-legal cards.</summary>
        private static void AdmitSets(ref TAG_CARD_SET[] theseCardSets)
        {
            if (!Opened || theseCardSets == null || theseCardSets.Length < 2 || SoloStoneMods.Duels.Engine.ExtraSets.Admitted.Count == 0) return;
            try
            {
                var manager = CollectionManager.Get();
                if (manager == null || (!opening && !IsOurs(manager.GetEditedDeck()))) return;
                theseCardSets = SoloStoneMods.Duels.Engine.ExtraSets.ExpandSetFilter(theseCardSets.Select(s => (int)s).ToArray()).Select(s => (TAG_CARD_SET)s).ToArray();
            }
            catch (Exception error) { Log("admitted sets: " + error.GetBaseException().Message); }
        }

        // ---- the Duels collection: every Duels-legal card with its copies (x2, legendary x1), for this screen only ----------
        // The client's CollectibleCard counts are raised while the Duels deck is open and restored exactly afterwards.
        // SoloStone's own collection (its profile) is never read or written by this.

        private struct Lent { internal CollectibleCard Card; internal int Owned, Seen; }
        private static readonly List<Lent> lent = new List<Lent>();

        private static void LendCollection()
        {
            lent.Clear();
            int raised = 0;
            foreach (var card in CollectionManager.Get().GetAllCards())
            {
                if (card == null || card.PremiumType != TAG_PREMIUM.NORMAL || !eligible.Contains(card.CardId)) continue;
                int copies = card.Rarity == TAG_RARITY.LEGENDARY ? 1 : 2;
                if (card.OwnedCount >= copies) continue;
                lent.Add(new Lent { Card = card, Owned = card.OwnedCount, Seen = card.SeenCount });
                card.OwnedCount = copies;
                card.SeenCount = Math.Max(card.SeenCount, copies);
                raised++;
            }
            var known = new HashSet<string>(CollectionManager.Get().GetAllCards().Where(c => c != null).Select(c => c.CardId));
            int admitted = eligible.Count(Admitted), absent = eligible.Count(id => Admitted(id) && !known.Contains(id));
            Log("Duels collection: " + eligible.Count + " legal cards (" + admitted + " of the admitted expansions" + (absent > 0 ? ", " + absent + " of them not in the client's collection" : "") + "), "
                + raised + " shown with their copies for this deck only");
        }

        private static void RestoreCollection()
        {
            foreach (var l in lent)
                try { l.Card.OwnedCount = l.Owned; l.Card.SeenCount = l.Seen; } catch (Exception) { }
            if (lent.Count > 0) Log("collection counts restored (" + lent.Count + " cards)");
            lent.Clear();
        }

        /// <summary>The editing deck box shows only the stone plate with "Duels Deck" (no hero portrait), as the original.</summary>
        internal static void DuelsPlate()
        {
            try
            {
                var section = CollectionDeckTray.Get().GetDecksContent().GetEditingTraySection();
                var box = section == null ? null : section.m_deckBox;
                if (box == null) return;
                box.SetDeckID(DeckId);
                box.SetDeckName("Duels Deck");
                var hidden = new List<string>();
                foreach (var r in box.GetComponentsInChildren<UnityEngine.Renderer>(true))
                {
                    string what = (r.name + " " + (r.sharedMaterial == null ? "" : r.sharedMaterial.name)).ToLowerInvariant();
                    if (what.Contains("portrait") || what.Contains("hero") || what.Contains("legendary") || what.Contains("golden"))
                    { r.enabled = false; hidden.Add(r.name); }
                }
                Log("deck plate: \"Duels Deck\", portrait parts hidden: " + string.Join(", ", hidden.ToArray()));
            }
            catch (Exception error) { Log("deck plate: " + error.GetBaseException().Message); }
        }

        private static bool NoDeckHelper()
        {
            var manager = CollectionManager.Get();
            return !(Opened && manager != null && IsOurs(manager.GetEditedDeck()));
        }

        // Deck-editing tips are shown while these options read false; offline they are never saved, so they reappear on
        // every visit: "You can customize this deck" (GLUE_COLLECTION_TUTORIAL07 <- HAS_STARTED_A_DECK) and "Drag a card
        // away to remove it" (GLUE_COLLECTION_TUTORIAL08 <- HAS_REMOVED_CARD_FROM_DECK), plus the deck-template/helper
        // and Collection welcome tips. Answered "done" only during the Duels deck step; other modes keep their state.
        private static readonly HashSet<int> deckTips = new HashSet<int> { 217, 234, 240, 268, 269, 279, 280, 281, 282 };

        private static void TutorialsSeen(Option __0, ref bool __1, ref bool __result)
        {
            if (!(StepActive || Opened) || !deckTips.Contains((int)__0)) return;
            __1 = true;
            __result = true;
        }

        private static void TreasureNotInvalid(CollectionDeck __instance, ref int __result)
        {
            if (!IsOurs(__instance) || treasure == null || __result <= 0) return;
            if (__instance.GetCardIdCount(treasure, true, false) > 0) __result = Math.Max(0, __result - 1);
        }

        /// <summary>The Duels deck edit pushed the Collection Manager's own Back handler (DeckTray.OnBackOutOfContainerContents)
        /// onto the client's Navigation stack. Left there, every later Back / Retire on the Duels play mat ran that stale handler
        /// first and threw (OnBackOutOfDeckContentsImpl NullReferenceException), so nothing happened. Remove deck-tray handlers
        /// and handlers of destroyed objects.</summary>
        /// <summary>EnterEditDeckModeForTavernBrawl pushed exactly one handler: Navigation.Push(tray.OnBackOutOfContainerContents).
        /// That same handler is removed when the Duels deck closes.</summary>
        private static void RemoveOwnBackHandler()
        {
            if (openedTray == null) return;
            try
            {
                var handler = (Navigation.NavigateBackHandler)Delegate.CreateDelegate(typeof(Navigation.NavigateBackHandler), openedTray, "OnBackOutOfContainerContents");
                bool removed = Navigation.RemoveHandler(handler);
                Log("navigation: Duels deck Back handler " + (removed ? "removed" : "was not on the stack") + "; stack now: " + NavigationStack());
            }
            catch (Exception error) { Log("navigation: " + error.GetBaseException().Message); }
            openedTray = null;
        }

        internal static string NavigationStack()
        {
            try
            {
                var history = AccessTools.Field(typeof(Navigation), "m_history").GetValue(null) as Stack<Navigation.NavigateBackHandler>;
                if (history == null || history.Count == 0) return "(empty)";
                return string.Join(" | ", history.Select(h => h == null ? "null" : (h.Target == null ? "static" : h.Target.GetType().Name) + "." + h.Method.Name).ToArray());
            }
            catch (Exception) { return "?"; }
        }

        internal static void TraceDeck(string what, CollectionDeck deck)
        {
            var run = plugin.Runs.Current;
            var manager = CollectionManager.Get();
            var edited = manager == null ? null : manager.GetEditedDeck();
            var cards = deck == null ? new List<string>() : Cards(deck);
            Log("trace " + what + ": run " + (run == null ? "-" : run.RunId + " " + run.Phase) + ", deck " + (deck == null ? "-" : deck.ID + " #" + deck.GetHashCode())
                + ", edited " + (edited == null ? "-" : edited.ID + " #" + edited.GetHashCode()) + ", edit mode " + (manager != null && manager.IsInEditMode())
                + ", hero " + (deck == null ? "-" : deck.HeroCardID) + ", treasure " + treasure + ", cards " + cards.Count + " [" + string.Join(",", cards.ToArray()) + "]");
        }

        internal static int PurgeNavigation()
        {
            try
            {
                var history = AccessTools.Field(typeof(Navigation), "m_history").GetValue(null) as Stack<Navigation.NavigateBackHandler>;
                if (history == null || history.Count == 0) return 0;
                var seenStatic = new HashSet<System.Reflection.MethodInfo>();
                var keep = history.Reverse().Where(h =>
                {
                    if (h == null) return false;
                    if (h.Target == null && !seenStatic.Add(h.Method)) return false;   // duplicate static step
                    var target = h.Target as UnityEngine.Object;
                    if (h.Target != null && h.Target is UnityEngine.Object && target == null) return false;   // destroyed
                    return true;
                }).ToList();
                int removed = history.Count - keep.Count;
                if (removed == 0) return 0;
                history.Clear();
                foreach (var h in keep) history.Push(h);
                Log("navigation: " + removed + " stale Back handler(s) removed");
                return removed;
            }
            catch (Exception error) { Log("navigation purge: " + error.GetBaseException().Message); return 0; }
        }

        internal static List<string> Cards(CollectionDeck deck)
        {
            return CardVersions(deck).Select(card => card.Key).ToList();
        }

        private static IEnumerable<KeyValuePair<string, TAG_PREMIUM>> CardVersions(CollectionDeck deck)
        {
            foreach (var slot in deck.GetSlots())
                if (slot.CardID != treasure)
                    for (int i = 0; i < slot.Count; i++)
                        yield return new KeyValuePair<string, TAG_PREMIUM>(slot.CardID, slot.PreferredPremium);
        }

        // ---- patches -------------------------------------------------------------------------------------------------------

        private static bool BlockSend(CollectionDeck __instance) { return !IsOurs(__instance); }

        private static bool Editing(CollectionDeck deck)
        {
            if (!Opened) return false;
            if (IsOurs(deck)) return true;
            var manager = CollectionManager.Get();
            return deck == null && manager != null && IsOurs(manager.GetEditedDeck());
        }

        private static void DeckSize(CollectionDeck __0, ref int __result)
        {
            if (Editing(__0)) __result = plugin.Rules.StartingDeckSize + 1;
        }

        private static void EnterRewardTrayAdd(AdventureDungeonCrawlDeckTray __instance, out CollectionDeck __state)
        {
            __state = rewardTrayDeck;
            rewardTrayDeck = NativeDuelsUI.Active && rewardDeckField != null
                ? (CollectionDeck)rewardDeckField.GetValue(__instance) : null;
        }

        private static void LeaveRewardTrayAdd(CollectionDeck __state)
        {
            rewardTrayDeck = __state;
        }

        private static bool OneCopy(CollectionDeck __instance, string __0, ref TAG_PREMIUM __1, ref bool __result)
        {
            if (ReferenceEquals(__instance, rewardTrayDeck) && __1 == TAG_PREMIUM.NORMAL && plugin.Runs != null
                && plugin.Runs.Current != null)
            {
                // The tray adds reward cards individually before the next full deck-list refresh.
                int copies = __instance.GetCardIdCount(__0, true, false);
                var cards = Enumerable.Repeat(__0, copies + 1).ToList();
                __1 = (TAG_PREMIUM)plugin.Match.ResolvePremiums(plugin.Runs.Current, cards)[copies];
            }
            if (!IsOurs(__instance) || __0 == treasure || __instance.GetCardIdCount(__0, true, false) < 1) return true;
            __result = false;
            return false;
        }

        private static void OnlyEligible(CollectionManager.FindCardsResult __result)
        {
            if (!Opened || eligible == null || __result == null || __result.m_cards == null) return;
            try
            {
                var manager = CollectionManager.Get();
                if (manager == null || (!opening && !IsOurs(manager.GetEditedDeck()))) return;
                var list = __result.m_cards as IList;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var card = list[i];
                    var id = AccessTools.Property(card.GetType(), "CardId").GetValue(card, null) as string;
                    if (id == null || !eligible.Contains(id)) list.RemoveAt(i);
                }
            }
            catch (Exception error) { Log("collection filter: " + error.GetBaseException().Message); }
        }

        // SoloStone rejects saves of decks it does not know ("Unknown local deck"); its prefix returns "run the original".
        // SaveLocalDraft is static. The deck is its first argument.
        private static bool SoloStoneSkip(CollectionDeck __0, ref bool __result)
        {
            if (!IsOurs(__0)) return true;
            __result = false;
            return false;
        }

        internal static List<KeyValuePair<string, TAG_PREMIUM>> CurrentDraft()
        {
            var manager = CollectionManager.Get();
            var deck = manager == null ? null : manager.GetEditedDeck();
            return Opened && IsOurs(deck) ? CardVersions(deck).ToList() : null;
        }

        internal static void ConfirmSelection(IList<string> cards)
        {
            var current = CurrentDraft();
            if (current == null) throw new InvalidOperationException("The Duels deck editor is closed.");
            var versions = current.GroupBy(c => c.Key).ToDictionary(g => g.Key, g => (int)g.First().Value);
            plugin.Runs.ConfirmDeck(cards, cards.Select(id => versions.ContainsKey(id) ? versions[id] : 0).ToList());
            confirmed = true;
            drafts.Remove(plugin.Runs.Current.RunId);
            Cleanup();
            done();
        }

        private static bool Done()
        {
            var manager = CollectionManager.Get();
            var deck = manager == null ? null : manager.GetEditedDeck();
            if (!IsOurs(deck)) return true;
            try
            {
                var versions = CardVersions(deck).ToList();
                var cards = versions.Select(card => card.Key).ToList();
                var problems = plugin.Runs.ValidateDeck(cards);
                if (problems.Count > 0)
                {
                    Log("Done refused: " + string.Join("; ", problems.ToArray()));
                    DuelsPlugin.Notify("Duels Deck", string.Join("\n", problems.Take(4).ToArray()));
                    return false;
                }
                plugin.Runs.ConfirmDeck(cards, versions.Select(card => (int)card.Value).ToList());
                confirmed = true;
                drafts.Remove(plugin.Runs.Current.RunId);
                TraceDeck("Done", deck);
                Log("Done: starting deck confirmed (" + cards.Count + " cards); run deck now " + plugin.Runs.Current.Deck.Count
                    + " + treasure " + plugin.Runs.Current.SignatureTreasureId);
                Cleanup();
                done();
            }
            catch (Exception error) { DuelsPlugin.Warn("native deck Done: " + error); DuelsPlugin.Notify("Duels Deck", error.GetBaseException().Message); }
            return false;
        }
    }
}
