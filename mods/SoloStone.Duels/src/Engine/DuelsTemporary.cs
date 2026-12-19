using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;

    /// <summary>
    /// 0.13 (Archwitch Willow): Temporary cards in Duels matches. The engine already has the whole mechanic
    /// (TemporaryRules: TEMPORARY tag 3630, the client's GBL_999e "Discarded at the end of your turn." helper enchantment,
    /// expiry at its owner's turn end, the client's discard reveal). Two Duels rules sit on top of it:
    ///
    ///  1. EXPIRY IS NOT A DISCARD (user ruling 2026-11-14). The engine expires a Temporary card through the ordinary
    ///     discard path (Generic.DiscardBlock): discard triggers, Controller.DiscardedEntities, LAST_CARD_DISCARDED and a
    ///     "card discarded" history fact. In a Duels match, while TemporaryRules.CaptureControllerEnd expires the owner's
    ///     Temporary cards, the discard trigger and the discard fact are skipped for those cards, and they are taken out of
    ///     DiscardedEntities / LAST_CARD_DISCARDED again. The card still leaves the hand the engine's way (same rows, so the
    ///     client keeps its native Temporary expiry presentation). Killmox, the Banished One and every "whenever you discard"
    ///     card therefore never count an expiry. Normal SoloStone games keep the engine's behaviour (nothing changes there).
    ///  2. "IF YOU'VE PLAYED A TEMPORARY CARD THIS TURN" (Gift of the Old Gods): recorded when a card is PLAYED from hand
    ///     while still Temporary (DuelsEngineHooks' play capture, before the card leaves the hand and loses the tag). Kept
    ///     as two private controller tags, so it belongs to one game, resets by turn number and is copied into AI search
    ///     clones. Generated, expired or discarded Temporary cards are not plays.
    /// </summary>
    public static class DuelsTemporary
    {
        /// <summary>Private controller tags (above the client's range; the engine writes no history row for them).</summary>
        public const GameTag PlayedTurn = (GameTag)32960, PlayedCount = (GameTag)32961;

        [ThreadStatic] private static Controller expiring;
        [ThreadStatic] private static List<int> expired;
        [ThreadStatic] private static int lastBefore;
        public static int ExpiriesNotDiscards;
        public static string InstallError;
        private static bool installed;

        public static bool Install(Harmony harmony)
        {
            if (installed) return true;
            try
            {
                var capture = AccessTools.Method(typeof(TemporaryRules), "CaptureControllerEnd", new[] { typeof(Controller) });
                var manager = typeof(Game).Assembly.GetType("SabberStoneCore.Model.TriggerManager", true);
                var onDiscard = AccessTools.Method(manager, "OnDiscardTrigger");
                var recorder = typeof(Game).Assembly.GetType("SabberStoneCore.Model.HistoryRecorder", true);
                var discarded = AccessTools.Method(recorder, "Discarded", new[] { typeof(IPlayable) });
                if (capture == null || onDiscard == null || discarded == null) throw new MissingMethodException("TemporaryRules.CaptureControllerEnd / TriggerManager.OnDiscardTrigger / HistoryRecorder.Discarded");
                harmony.Patch(capture, prefix: new HarmonyMethod(typeof(DuelsTemporary), "BeforeExpiry"), postfix: new HarmonyMethod(typeof(DuelsTemporary), "AfterExpiry"));
                harmony.Patch(onDiscard, prefix: new HarmonyMethod(typeof(DuelsTemporary), "BeforeDiscardTrigger"));
                harmony.Patch(discarded, prefix: new HarmonyMethod(typeof(DuelsTemporary), "BeforeDiscardFact"), postfix: new HarmonyMethod(typeof(DuelsTemporary), "AfterDiscardFact"));
                installed = true;
                return true;
            }
            catch (Exception error) { InstallError = error.GetBaseException().Message; return false; }
        }

        /// <summary>A Duels match: one of the heroes is a Duels hero card (normal SoloStone games never have one).</summary>
        public static bool IsDuels(Game g)
        {
            if (g == null) return false;
            return IsDuelsHero(g.Player1) || IsDuelsHero(g.Player2);
        }

        private static bool IsDuelsHero(Controller c)
        {
            return c != null && c.Hero != null && c.Hero.Card != null && c.Hero.Card.Id.StartsWith("PVPDR_Hero", StringComparison.Ordinal);
        }

        private static void BeforeExpiry(Controller __0)
        {
            try
            {
                if (__0 == null || !IsDuels(__0.Game)) return;
                expiring = __0;
                expired = new List<int>();
                lastBefore = __0.LastCardDiscarded;
            }
            catch (Exception) { expiring = null; }
        }

        private static void AfterExpiry(Controller __0)
        {
            try
            {
                if (expiring == null || expiring != __0) return;
                foreach (var id in expired)
                {
                    __0.DiscardedEntities.Remove(id);
                    ExpiriesNotDiscards++;
                }
                if (expired.Contains(__0.LastCardDiscarded))
                {
                    // the last REAL discard (or none); the client already saw the expiry rows, the engine value is what counts
                    int last = __0.DiscardedEntities.Count > 0 ? __0.DiscardedEntities[__0.DiscardedEntities.Count - 1] : lastBefore;
                    __0.LastCardDiscarded = expired.Contains(last) ? 0 : last;
                }
            }
            catch (Exception) { }
            finally { expiring = null; expired = null; }
        }

        private static bool IsExpiry(IEntity card)
        {
            var p = card as IPlayable;
            return expiring != null && p != null && p.Controller == expiring && TemporaryRules.IsTemporary(p) && p.Zone == expiring.HandZone;
        }

        private static bool BeforeDiscardTrigger(IEntity __0)
        {
            try
            {
                if (!IsExpiry(__0)) return true;
                if (!expired.Contains(__0.Id)) expired.Add(__0.Id);
                return false;   // no "whenever you discard" trigger for an expiry
            }
            catch (Exception) { return true; }
        }

        private static bool BeforeDiscardFact(IPlayable __0)
        {
            try { return expired == null || __0 == null || !expired.Contains(__0.Id); }
            catch (Exception) { return true; }
        }

        /// <summary>0.13.1: raised after every REAL discard (not a Duels Temporary expiry), once the engine has counted it
        /// (Generic.DiscardBlock records the fact after DiscardedEntities). Killmox's stats follow it.</summary>
        public static event Action<IPlayable> RealDiscard;

        private static void AfterDiscardFact(IPlayable __0)
        {
            try
            {
                if (__0 == null || (expired != null && expired.Contains(__0.Id))) return;
                var handler = RealDiscard;
                if (handler != null) handler(__0);
            }
            catch (Exception) { }
        }

        // ---- "played a Temporary card this turn" ----------------------------------------------------------------------

        /// <summary>Called for every card played from hand, before it leaves the hand (DuelsEngineHooks.BeforeCapture).</summary>
        public static void RecordPlay(IPlayable card)
        {
            if (card == null || card.Controller == null || !TemporaryRules.IsTemporary(card)) return;
            var c = card.Controller;
            int turn = c.Game.Turn;
            c[PlayedCount] = c[PlayedTurn] == turn ? c[PlayedCount] + 1 : 1;
            c[PlayedTurn] = turn;
            card[TemporaryWasPlayed] = turn;
        }

        /// <summary>Temporary cards this controller played from hand this turn ('except' = a card that should not count
        /// itself, e.g. a Temporary Gift of the Old Gods).</summary>
        public static int PlayedThisTurn(Controller c, IPlayable except = null)
        {
            if (c == null || c[PlayedTurn] != c.Game.Turn) return 0;
            int n = c[PlayedCount];
            if (except != null && except.Controller == c && except[TemporaryWasPlayed] == c.Game.Turn) n--;
            return Math.Max(0, n);
        }

        /// <summary>Marks a played Temporary card with the turn it was played (for 'except').</summary>
        public const GameTag TemporaryWasPlayed = (GameTag)32962;
    }
}
