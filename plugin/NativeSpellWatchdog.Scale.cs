using BepInEx.Logging;
using UnityEngine;

internal static partial class NativeSpellWatchdog
{
    private static readonly SettledScaleRules scaleSamples = new SettledScaleRules();
    private static bool scaleWarned;

    // Only track views that have already appeared at board scale. Check after all
    // Update callbacks, before rendering, even while a spell owns the action queue.
    private struct BoardView
    {
        internal int entity, actor, frame;
        internal Vector3 scale;
    }
    private static readonly BoardView[] views = new BoardView[16];
    private static int lastFrame = -1;
    internal static void ProtectBoardScale()
    {
        var front = GameState.Get();
        int frame = Time.frameCount;
        if (front == null || frame == lastFrame || front.IsGameOver() || front.IsMulliganBusy()) return;
        lastFrame = frame;
        ProtectSide(front.GetFriendlySidePlayer()?.GetBattlefieldZone(), frame, 0);
        ProtectSide(front.GetOpposingSidePlayer()?.GetBattlefieldZone(), frame, 8);
    }

    private static void ProtectSide(ZonePlay zone, int frame, int offset)
    {
        if (zone == null) return;
        var cards = zone.GetCards();
        if (cards == null || cards.Count == 0) return;
        var normal = zone.transform.localScale.sqrMagnitude;
        for (int i = 0; i < cards.Count && i < 8; ++i)
        {
            var card = cards[i];
            if (card == null || card.GetZone() != zone || card.IsTransitioningZones()) continue;
            var entity = card.GetEntity();
            if (entity == null || entity.GetZone() != TAG_ZONE.PLAY || entity.GetCardType() != TAG_CARDTYPE.MINION
                || entity.GetCard() != card || entity.IsDormant() || entity.IsLaunchpad()) continue;
            var actor = card.GetActor();
            if (actor == null) continue;
            var outer = card.transform;
            var size = outer.localScale;
            var id = entity.GetEntityId();
            var view = actor.GetInstanceID();
            ref var prior = ref views[offset + i];
            if (prior.entity == id && prior.actor == view && SettledScaleRules.CopyFlash(size.x, size.y, size.z,
                frame - prior.frame, prior.scale.sqrMagnitude, normal))
                outer.localScale = size = prior.scale;
            prior.entity = id; prior.actor = view; prior.frame = frame; prior.scale = size;
        }
    }

    private static void CheckSettledScales(GameState front, string matchId, double now, ManualLogSource log)
    {
        var processor = front?.GetPowerProcessor();
        if (processor == null || string.IsNullOrEmpty(matchId) || front.IsGameOver() || front.IsMulliganBusy()
            || front.IsMulliganManagerActive() || SceneMgr.Get()?.IsTransitioning() != false || Time.timeScale < 1
            || InputManager.Get()?.GetHeldCard() != null || ChoiceCardMgr.Get()?.HasChoices() != false
            || processor.GetCurrentTaskList() != null || processor.GetPowerQueue()?.Count > 0)
        {
            scaleSamples.Reset();
            return;
        }
        scaleSamples.Begin(matchId, now);
        var friendly = front.GetFriendlySidePlayer();
        CheckMinionZone(friendly?.GetBattlefieldZone(), TAG_ZONE.PLAY, log);
        CheckMinionZone(front.GetOpposingSidePlayer()?.GetBattlefieldZone(), TAG_ZONE.PLAY, log);
        CheckMinionZone(friendly?.GetHandZone(), TAG_ZONE.HAND, log);
    }

    private static void CheckMinionZone(Zone zone, TAG_ZONE expected, ManualLogSource log)
    {
        if (zone == null || zone.IsBlockingLayout() || zone.IsLayoutDirty()) return;
        var cards = zone.GetCards();
        if (cards == null || cards.Count == 0) return;
        var normal = zone is ZoneHand hand ? hand.GetCardScale() : zone.transform.localScale;
        foreach (var card in cards)
        {
            if (card == null || card.GetZone() != zone || card.IsMoving() || card.IsTransitioningZones() || card.IsMousedOver()) continue;
            var entity = card.GetEntity();
            if (entity == null || entity.GetCard() != card || entity.GetZone() != expected
                || entity.GetCardType() != TAG_CARDTYPE.MINION
                || (expected == TAG_ZONE.PLAY && (entity.IsDormant() || entity.IsLaunchpad()))) continue;
            var actor = card.GetActor();
            if (actor == null || !actor.gameObject.activeInHierarchy) continue;
            var root = actor.GetRootObject();
            if (root == null || !root.activeInHierarchy) continue;
            var view = actor.transform;
            var model = root.transform;
            var outer = card.transform;
            int layers = SettledScaleRules.Tiny(outer.localScale.sqrMagnitude, normal.sqrMagnitude) ? 1 : 0;
            if (view != outer && view.IsChildOf(outer) && SettledScaleRules.Tiny(view.localScale.sqrMagnitude, 3f)) layers |= 2;
            if (model != view && model != outer && model.IsChildOf(view) && SettledScaleRules.Tiny(model.localScale.sqrMagnitude, 3f)) layers |= 4;
            if (layers == 0 || !CardIdle(card) || TweenCount == null
                || (int)TweenCount.Invoke(null, new object[] { actor.gameObject }) != 0
                || (int)TweenCount.Invoke(null, new object[] { root }) != 0
                || !scaleSamples.Claim(entity.GetEntityId(), actor.GetInstanceID(), layers)) continue;
            // Match Card.OnSpellFinished_HandToPlay_SummonIn for the inner model.
            // ZonePlay.UpdateLayout may skip a card or tween position only. Restore the actual
            // outer scale, using a settled neighbour so crowded boards retain their sizing.
            if ((layers & 1) != 0)
            {
                var before = outer.localScale;
                var restore = normal;
                if (expected == TAG_ZONE.PLAY)
                {
                    foreach (var peer in cards)
                    {
                        if (peer == null || peer == card || peer.GetZone() != zone || peer.IsMoving()
                            || peer.IsTransitioningZones() || peer.IsMousedOver()
                            || peer.GetEntity()?.GetCardType() != TAG_CARDTYPE.MINION) continue;
                        var size = peer.transform.localScale;
                        if (size.sqrMagnitude < normal.sqrMagnitude * .49f || size.sqrMagnitude > normal.sqrMagnitude * 1.45f) continue;
                        restore = size;
                        break;
                    }
                }
                outer.localScale = restore;
                log?.LogInfo("MINION_SCALE_APPLIED entity=" + entity.GetEntityId() + " before=" + before
                    + " expected=" + restore + " actual=" + outer.localScale);
            }
            if ((layers & 4) != 0)
            {
                model.localScale = Vector3.one;
                model.localPosition = Vector3.zero;
                model.localRotation = Quaternion.identity;
            }
            if ((layers & 2) != 0) view.localScale = Vector3.one;
            log?.LogInfo("MINION_SCALE_RESTORE card=" + entity.GetCardId() + " entity=" + entity.GetEntityId()
                + " zone=" + expected + " layers=" + layers);
        }
    }
}
