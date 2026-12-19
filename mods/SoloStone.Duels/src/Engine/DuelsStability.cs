using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;

    /// <summary>
    /// 0.17: the Forbidden Bargain / Escape the Underfel softlock (user session 2026-11-14 22:29 and 22:36, client logs
    /// local diagnostic logs).
    ///
    /// ROOT CAUSE. SoloStone refreshes the human's options after every action (NativeMatch.SendHumanOptions). When a
    /// location-style action is available - the Underfel Rift is activated like a location - it asks the engine for pending
    /// decisions (Game.GetPendingDecisions), which copies the game (Game.CloneExact). The copy re-creates every entity listed in
    /// each zone and sets its zone from "none". For a TEMPORARY card that zone change runs TemporaryRules.OnHandExit, and
    /// OnHandExit removes the card's helper enchantment on a half-built copy: NullReferenceException in Enchantment.Remove.
    /// A Temporary card was listed in SETASIDE because Duels created Forbidden Bargain's card in the SETASIDE zone's list and
    /// then put it in the hand (the list keeps it; fixed by TaskRunner.CreateLoose). The exception escaped SendOption, so no
    /// new option set reached the client: every further click failed with "Option set is stale or unknown" and Escape could
    /// not help (the client was waiting for the server, not showing a modal).
    ///
    /// This class adds two safety nets on top of that fix:
    ///  1. CopyGuard (all games): while the engine is copying a game, OnHandExit is skipped for an entity that had no zone
    ///     yet. A copy never "leaves a hand"; real zone changes always come from a zone, so real games are unchanged.
    ///  2. Recovery (Duels matches only): if NativeMatch.SendOption still throws, the failure is logged with the Duels
    ///     context (hero, Hero Power, option, choice, quests) and SoloStone's own DriveUntilHumanInput is run once more, so
    ///     the client receives a fresh, valid option set (or the open choice) instead of waiting forever. A rejected or
    ///     duplicate request therefore never locks the match; the engine stays the authority on what is legal.
    /// </summary>
    public static class DuelsStability
    {
        public static string InstallError, RecoveryError;
        public static bool CopyGuardInstalled, RecoveryInstalled;
        /// <summary>Log sink (the plugin sets it; tests read Diagnostics).</summary>
        public static Action<string> Log;
        public static readonly List<string> Diagnostics = new List<string>();
        public static int Recoveries, CopyGuardSkips, RefusedHeroPowers, OptionsSeen;

        [ThreadStatic] private static int copyDepth;
        private static System.Type matchType;
        private static PropertyInfo gameProperty;
        private static MethodInfo driveMethod;

        public static bool Install(Harmony harmony)
        {
            try
            {
                var copy = AccessTools.Constructor(typeof(Game), new[] { typeof(Game), typeof(bool), typeof(bool), typeof(bool), typeof(long?), typeof(bool) });
                var exit = AccessTools.Method(typeof(TemporaryRules), "OnHandExit", new[] { typeof(SabberStoneCore.Model.Entities.IPlayable) });
                if (copy == null || exit == null) throw new MissingMethodException("Game(Game, bool, bool, bool, long?, bool) / TemporaryRules.OnHandExit(IPlayable)");
                harmony.Patch(copy, prefix: new HarmonyMethod(typeof(DuelsStability), "BeforeCopy"),
                    finalizer: new HarmonyMethod(typeof(DuelsStability), "AfterCopy"));
                harmony.Patch(exit, prefix: new HarmonyMethod(typeof(DuelsStability), "BeforeHandExit"));
                var heroPower = AccessTools.Method(typeof(SabberStoneCore.Tasks.PlayerTasks.HeroPowerTask), "Process");
                if (heroPower == null) throw new MissingMethodException("HeroPowerTask.Process");
                harmony.Patch(heroPower, prefix: new HarmonyMethod(typeof(DuelsStability), "BeforeHeroPowerTask"));
                var options = AccessTools.Method(typeof(SabberStoneCore.Model.Entities.Controller), "Options", new[] { typeof(bool) });
                if (options == null) throw new MissingMethodException("Controller.Options(bool)");
                harmony.Patch(options, postfix: new HarmonyMethod(typeof(DuelsStability), "AfterOptions"));
                CopyGuardInstalled = true;
            }
            catch (Exception error) { InstallError = error.GetBaseException().Message; }
            try
            {
                matchType = AccessTools.TypeByName("NativeMatch") ?? System.Type.GetType("NativeMatch, SoloStone.Plugin", false);
                var send = matchType == null ? null : AccessTools.Method(matchType, "SendOption", new[] { typeof(int), typeof(int), typeof(int), typeof(int), typeof(int) });
                gameProperty = matchType == null ? null : AccessTools.Property(matchType, "Game");
                driveMethod = matchType == null ? null : AccessTools.Method(matchType, "DriveUntilHumanInput");
                if (send == null || gameProperty == null || driveMethod == null) throw new MissingMethodException("NativeMatch.SendOption / Game / DriveUntilHumanInput");
                harmony.Patch(send, finalizer: new HarmonyMethod(typeof(DuelsStability), "AfterSendOption"));
                RecoveryInstalled = true;
            }
            catch (Exception error) { RecoveryError = error.GetBaseException().Message; }
            return CopyGuardInstalled;
        }

        // ---- 1. copy guard -----------------------------------------------------------------------------------------------

        public static bool Copying { get { return copyDepth > 0; } }

        private static void BeforeCopy() { copyDepth++; }

        private static Exception AfterCopy(Game __instance, Game __0, Exception __exception)
        {
            if (copyDepth > 0) copyDepth--;
            if (__exception == null)
                try { DuelsEngineHooks.CopyState(__0, __instance); DuelsUpgradeHooks.CopyState(__0, __instance); SoloStoneMods.Duels.Content.DuelsRunWins.CopyState(__0, __instance); }
                catch (Exception) { }
            return __exception;
        }

        private static bool BeforeHandExit(SabberStoneCore.Model.Entities.IPlayable card)
        {
            if (copyDepth > 0 && card != null && card.Zone == null)
            {
                CopyGuardSkips++;
                return false;
            }
            return true;
        }

        // ---- 1b. authoritative Hero Power validation (Duels) ----------------------------------------------------------------

        /// <summary>The engine builds Hero Power options with SkipPrePhase = true (validated when the option list was made), so
        /// the same task object processed again skips the "already used / enough Mana / valid target" checks: measured in
        /// 0.17, a second Forbidden Bargain then spent 2 more Mana and added a second card. SoloStone's option-set id normally
        /// stops a repeated client request before it reaches the engine; in Duels matches the engine check is now enforced
        /// for every Hero Power task too, so a duplicate can never resolve twice.</summary>
        private static bool BeforeHeroPowerTask(SabberStoneCore.Tasks.PlayerTasks.HeroPowerTask __instance, ref bool __result)
        {
            if (__instance == null || !__instance.SkipPrePhase) return true;
            var g = __instance.Game;
            if (g == null || !DuelsTemporary.IsDuels(g)) return true;
            var power = (__instance.Source as SabberStoneCore.Model.Entities.HeroPower) ?? (__instance.Controller == null || __instance.Controller.Hero == null ? null : __instance.Controller.Hero.HeroPower);
            if (power == null) return true;
            if (power.IsPlayable && TargetAllowed(power, __instance.Target as ICharacter)) return true;
            RefusedHeroPowers++;
            Note("Hero Power request refused (already used this turn, not enough Mana or no valid target): " + power.Card.Id
                + " exhausted " + power.IsExhausted + " mana " + __instance.Controller.RemainingMana);
            __result = false;
            return false;
        }

        /// <summary>0.18: the engine's option builder filters CARD targets by Card.SourceTargetingPredicate but not Hero Power
        /// targets, while the play check (IsValidPlayTarget) uses it: a Duels Hero Power with such a rule (Bruising: no "Can't
        /// attack" minions) would offer targets it then refuses. Duels Hero Power options are filtered the same way.</summary>
        private static void AfterOptions(SabberStoneCore.Model.Entities.Controller __instance, List<SabberStoneCore.Tasks.PlayerTasks.PlayerTask> __result)
        {
            OptionsSeen++;
            if (__result == null || __instance == null || !DuelsTemporary.IsDuels(__instance.Game)) return;
            __result.RemoveAll(task =>
            {
                var hp = task as SabberStoneCore.Tasks.PlayerTasks.HeroPowerTask;
                if (hp == null || hp.Target == null) return false;
                var power = (hp.Source as SabberStoneCore.Model.Entities.HeroPower) ?? (__instance.Hero == null ? null : __instance.Hero.HeroPower);
                return power != null && !TargetAllowed(power, hp.Target as SabberStoneCore.Model.Entities.ICharacter);
            });
        }

        private static System.Reflection.PropertyInfo sourceTargeting;

        /// <summary>The engine's IsValidPlayTarget plus the card's SourceTargetingPredicate (internal; the engine applies it only
        /// to whole target lists, not to one chosen target).</summary>
        public static bool TargetAllowed(SabberStoneCore.Model.Entities.IPlayable power, ICharacter target)
        {
            if (!power.IsValidPlayTarget(target)) return false;
            if (target == null) return true;
            if (sourceTargeting == null) sourceTargeting = typeof(SabberStoneCore.Model.Card).GetProperty("SourceTargetingPredicate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var predicate = sourceTargeting == null ? null : sourceTargeting.GetValue(power.Card, null) as Func<SabberStoneCore.Model.Entities.IPlayable, ICharacter, bool>;
            return predicate == null || predicate(power, target);
        }

        // ---- 2. recovery -------------------------------------------------------------------------------------------------

        private static Exception AfterSendOption(object __instance, Exception __exception, int __0, int __1, int __2, int __3, int __4)
        {
            if (__exception == null) return null;
            Game g = null;
            try { g = gameProperty.GetValue(__instance, null) as Game; } catch { }
            if (g == null || !DuelsTemporary.IsDuels(g)) return __exception;
            string context = Describe(g, __0, __1, __2, __3, __4);
            var root = __exception.GetBaseException();
            Note("action failed: " + root.GetType().Name + ": " + root.Message + " | " + context);
            if (g.State != State.RUNNING) return __exception;
            try
            {
                driveMethod.Invoke(__instance, new object[0]);
                Recoveries++;
                Note("action recovered: a fresh option set was sent (" + (g.Player1.Choice != null ? "open choice re-sent" : "options") + "); the failed request changed nothing it did not resolve");
                return null;
            }
            catch (Exception again)
            {
                var r2 = again.GetBaseException();
                Note("recovery failed: " + r2.GetType().Name + ": " + r2.Message + "\n" + r2.StackTrace);
                return __exception;
            }
        }

        /// <summary>The Duels context of a failed request (own side only: hidden opponent cards are not named).</summary>
        public static string Describe(Game g, int id, int index, int target, int sub, int pos)
        {
            var me = g.Player1;
            var power = me.Hero == null ? null : me.Hero.HeroPower;
            var quests = me.SecretZone.ModernQuests.Select(q => q.Card.Id + " " + q[GameTag.QUEST_PROGRESS] + "/" + q[GameTag.QUEST_PROGRESS_TOTAL]
                + " reward " + q[(GameTag)1089]).ToArray();
            var stale = me.SetasideZone.Where(e => e.Zone != me.SetasideZone).Select(e => e.Card.Id + "#" + e.Id).ToArray();
            return "request option set " + id + " index " + index + " target " + target + " sub " + sub + " pos " + pos
                + "; turn " + g.Turn + " step " + g.Step + " current P" + (g.CurrentPlayer == me ? 1 : 2)
                + "; hero " + (me.Hero == null ? "-" : me.Hero.Card.Id) + " power " + (power == null ? "-" : power.Card.Id + (power.IsExhausted ? " (used)" : ""))
                + "; mana " + me.RemainingMana + "; hand " + me.HandZone.Count + " (Temporary " + me.HandZone.Count(TemporaryRules.IsTemporary) + ")"
                + "; choice " + (me.Choice == null ? "none" : me.Choice.ChoiceType + " from #" + me.Choice.SourceId)
                + "; quests " + (quests.Length == 0 ? "none" : string.Join(", ", quests))
                + "; pending quest rewards " + PendingQuestRewards(me)
                + "; setaside entries not in SETASIDE " + (stale.Length == 0 ? "none" : string.Join(",", stale));
        }

        /// <summary>Quest rewards waiting for a hand slot (Controller.PendingQuestRewards; its Queue type comes from netstandard, so
        /// C# 5 code reads it through ICollection).</summary>
        public static int PendingQuestRewards(SabberStoneCore.Model.Entities.Controller c)
        {
            var field = typeof(SabberStoneCore.Model.Entities.Controller).GetField("PendingQuestRewards");
            var queue = field == null ? null : field.GetValue(c) as System.Collections.ICollection;
            return queue == null ? 0 : queue.Count;
        }

        private static void Note(string line)
        {
            lock (Diagnostics) { Diagnostics.Add(line); if (Diagnostics.Count > 200) Diagnostics.RemoveAt(0); }
            var log = Log;
            if (log != null) try { log(line); } catch { }
        }
    }
}
