using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SabberStoneCore.Enums;
using EngineGame = SabberStoneCore.Model.Game;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// 0.29.3 mulligan guard (client report 2026-11-21, Mozaki vs Cinderwolf: two cards shown, a third appeared after
    /// confirming). The ENGINE was right: its mulligan offered three cards (Spirit Gatherer, Runed Orb, Embercaster). The
    /// client built its mulligan list (MulliganManager.GetStartingLists: the friendly hand zone's cards) without Embercaster,
    /// the Signature Treasure; the client's Gameplay.log has "Failed to find controller for entity: Embercaster ... player=0"
    /// for the same card in that session. A card the client does not show is never in the "keep" list it sends back, so the
    /// engine silently mulliganed it away (log: LOCAL_CHOICES picks=11,34; Embercaster shuffled back, Mystic Runesaber drawn).
    ///
    /// Postfix on GetStartingLists: every card the engine's open mulligan offers the human player (except The Coin, which
    /// the client never shows) must be in the client's list. A missing one is repaired: an unowned entity gets the friendly
    /// player as CONTROLLER, its Card joins the friendly hand zone and the starting list, so it is shown, can be kept or
    /// replaced, and is part of the reply the engine reads. Every repair is logged with the client state that caused it.
    /// </summary>
    internal static class DuelsMulliganGuard
    {
        internal static string InstallError, LastReport = "";
        internal static int Repairs;

        internal static void Install(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(MulliganManager), "GetStartingLists"), postfix: new HarmonyMethod(typeof(DuelsMulliganGuard), "AfterStartingLists"));
            }
            catch (Exception e) { InstallError = e.GetBaseException().Message; DuelsPlugin.Warn("mulligan guard unavailable: " + InstallError); }
        }

        private static void AfterStartingLists(MulliganManager __instance)
        {
            try
            {
                var engine = DuelsPlugin.Instance == null || DuelsPlugin.Instance.Match == null ? null : DuelsPlugin.Instance.Match.EngineGame;
                if (engine == null) return;                                            // not a Duels match
                var choice = engine.Player1.Choice;
                if (choice == null || choice.ChoiceType != ChoiceType.MULLIGAN || choice.Choices == null) return;
                var list = AccessTools.Field(typeof(MulliganManager), "m_startingCards").GetValue(__instance) as List<Card>;
                var handZone = AccessTools.Field(typeof(MulliganManager), "friendlySideHandZone").GetValue(__instance) as ZoneHand;
                var state = GameState.Get();
                var me = state == null ? null : state.GetFriendlySidePlayer();
                if (list == null || handZone == null || me == null) return;
                var shown = new HashSet<int>(list.Where(c => c != null && c.GetEntity() != null).Select(c => c.GetEntity().GetEntityId()));
                var offered = choice.Choices.Where(id => engine.IdEntityDic.ContainsKey(id) && engine.IdEntityDic[id].Card.Id != "GAME_005").ToList();
                var missing = offered.Where(id => !shown.Contains(id)).ToList();
                LastReport = "mulligan: engine offers " + offered.Count + " [" + string.Join(",", offered.Select(id => engine.IdEntityDic[id].Card.Id + "#" + id).ToArray()) + "], client shows " + list.Count
                    + ", friendly goes first (client) " + AccessTools.Field(typeof(MulliganManager), "friendlyPlayerGoesFirst").GetValue(__instance) + ", engine first player P" + engine.FirstPlayer.PlayerId;
                if (missing.Count == 0) { DuelsPlugin.Log(LastReport); return; }
                foreach (var id in missing)
                {
                    var entity = state.GetEntity(id);
                    var card = entity == null ? null : entity.GetCard();
                    string before = entity == null ? "no client entity" : "controller " + entity.GetTag(GAME_TAG.CONTROLLER) + ", zone " + entity.GetTag(GAME_TAG.ZONE) + ", pos " + entity.GetTag(GAME_TAG.ZONE_POSITION)
                        + ", card " + (card == null ? "none" : "in zone " + (card.GetZone() == null ? "none" : card.GetZone().GetType().Name));
                    if (card == null) { DuelsPlugin.Warn(LastReport + "; " + engine.IdEntityDic[id].Card.Id + "#" + id + " cannot be repaired (" + before + ")"); continue; }
                    if (entity.GetTag(GAME_TAG.CONTROLLER) != me.GetPlayerId()) entity.SetTag(GAME_TAG.CONTROLLER, me.GetPlayerId());
                    if (!handZone.ContainsCard(card)) handZone.AddCard(card);
                    // the engine's hand order: the repaired card takes its engine position among the shown cards
                    int at = Math.Min(list.Count, offered.IndexOf(id));
                    list.Insert(at, card);
                    Repairs++;
                    DuelsPlugin.Warn(LastReport + "; REPAIRED " + engine.IdEntityDic[id].Card.Id + "#" + id + " (was: " + before + ") -> shown at position " + (at + 1));
                }
            }
            catch (Exception e) { DuelsPlugin.Warn("mulligan guard failed: " + e.GetBaseException().Message); }
        }

        // ---- 0.29.3 hand sync (client report 2026-11-21: "I don't draw the card when my turn starts") ----------------------
        // Same card, same session: the engine drew Embercaster (#40, TurnStartDraw) but the client hand never got it
        // (DebugToolkit: client hand [12,22,87,93,104,110,111] vs engine [12,22,40,87,93,104,110,111]). A card the engine holds
        // in the human hand that the client has had in its HAND zone tag but outside the hand zone for 1.5 s is repaired:
        // owner fixed when it has none, moved into the friendly hand zone, layout updated. Logged with the state found.
        private static readonly Dictionary<int, float> missingSince = new Dictionary<int, float>();
        private static float nextCheck;

        internal static void Tick()
        {
            try
            {
                float now = UnityEngine.Time.realtimeSinceStartup;
                if (now < nextCheck) return;
                nextCheck = now + 0.5f;
                var engine = DuelsPlugin.Instance == null || DuelsPlugin.Instance.Match == null ? null : DuelsPlugin.Instance.Match.EngineGame;
                var state = GameState.Get();
                var me = state == null ? null : state.GetFriendlySidePlayer();
                if (engine == null || me == null || engine.State != State.RUNNING) { missingSince.Clear(); return; }
                // 0.30.1 (client report: mulligan froze after Confirm when going second): never during the mulligan. The client
                // keeps cards outside its hand zone on purpose there (The Coin until the mulligan ends); 0.29.3 forced The Coin
                // into the hand mid-mulligan, the client showed 5 cards for a 4-card offer and its mulligan sequence stalled.
                if (engine.Player1.MulliganState != Mulligan.DONE || engine.Player2.MulliganState != Mulligan.DONE
                    || engine.Step == Step.BEGIN_MULLIGAN || engine.Turn < 1) { missingSince.Clear(); return; }
                var mm = MulliganManager.Get();
                if (mm != null && mm.IsMulliganActive()) { missingSince.Clear(); return; }
                var hand = me.GetHandZone();
                if (hand == null || hand.IsUpdatingLayout()) return;
                var inHand = new HashSet<int>(hand.GetCards().Where(c => c != null && c.GetEntity() != null).Select(c => c.GetEntity().GetEntityId()));
                var engineHand = engine.Player1.HandZone.Select(e => e.Id).ToList();
                foreach (var id in missingSince.Keys.ToList()) if (!engineHand.Contains(id) || inHand.Contains(id)) missingSince.Remove(id);
                foreach (var id in engineHand)
                {
                    if (inHand.Contains(id)) continue;
                    if (engine.IdEntityDic.ContainsKey(id) && engine.IdEntityDic[id].Card.Id == "GAME_005") continue;   // The Coin: the client places it itself
                    var entity = state.GetEntity(id);
                    var card = entity == null ? null : entity.GetCard();
                    if (entity == null || card == null || entity.GetTag(GAME_TAG.ZONE) != 3 || card.IsTransitioningZones()) continue;   // not created / still moving
                    float since;
                    if (!missingSince.TryGetValue(id, out since)) { missingSince[id] = now; continue; }
                    if (now - since < 1.5f) continue;
                    missingSince.Remove(id);
                    string before = "controller " + entity.GetTag(GAME_TAG.CONTROLLER) + " (me " + me.GetPlayerId() + "), zone pos " + entity.GetTag(GAME_TAG.ZONE_POSITION)
                        + ", card zone " + (card.GetZone() == null ? "none" : card.GetZone().GetType().Name);
                    if (entity.GetTag(GAME_TAG.CONTROLLER) != me.GetPlayerId()) entity.SetTag(GAME_TAG.CONTROLLER, me.GetPlayerId());
                    var from = card.GetZone();
                    if (from != null && from != hand) from.RemoveCard(card);
                    hand.AddCard(card);
                    hand.UpdateLayout();
                    Repairs++;
                    DuelsPlugin.Warn("hand sync: REPAIRED " + engine.IdEntityDic[id].Card.Id + "#" + id + " was in the engine hand but not in the client hand (" + before + ")");
                }
            }
            catch (Exception e) { DuelsPlugin.Warn("hand sync failed: " + e.GetBaseException().Message); nextCheck = UnityEngine.Time.realtimeSinceStartup + 5f; }
        }
    }
}
