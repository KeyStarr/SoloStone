using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Engine;
using EngineGame = SabberStoneCore.Model.Game;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// 0.29: Duels on SoloStone's real progression (user rulings 2026-11-21):
    ///  - every legitimate Duels match settles as a SoloStone Casual match (LocalProfile.Settle: SoloStone's own gold, pack,
    ///    class XP, class rewards and Casual rating; the match slot is the Duels class's starter deck, so class XP and class
    ///    rewards go to that class). Until 0.28 every Duels match was flagged a debug scenario and SoloStone dropped it;
    ///  - Duels wins also count toward SoloStone card mastery (golden / signature / diamond) for the collectible cards of
    ///    the run deck, although SoloStone itself only counts personal decks (DuelsRewardLedger keeps the Duels points);
    ///  - the end-of-run chest (its existing table) is granted for real through the profile, once (DuelsRewardLedger).
    /// Not settled / not granted: automated tests, runs changed in Debug Mode, matches where a DebugToolkit cheat touched the
    /// engine game, config Rewards.SoloStoneProgression = false. The event log says why for each.
    /// </summary>
    internal static class DuelsProgression
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static DuelsPlugin plugin;
        internal static DuelsRewardLedger Ledger;
        internal static ConfigEntry<bool> Progression, RunRewards, MatchCurrency;
        internal static ConfigEntry<string> LadderGold, LadderDust;
        internal static ConfigEntry<int> Rerolls, BucketRerolls, EmptyFromWins;
        internal static string InstallError;

        // the Duels match whose SoloStone record is pending
        private static string recordId, recordRunId, taint;
        private static List<string> recordDeck = new List<string>();
        private static WeakReference recordGame;
        private static float nextProcessAt;
        internal static string LastSummary = "";

        internal static void Install(DuelsPlugin owner, Harmony harmony)
        {
            plugin = owner;
            Progression = owner.Config.Bind("Rewards", "SoloStoneProgression", true,
                "0.29: Duels matches settle as SoloStone Casual matches (SoloStone's own gold, packs, class XP and class rewards) and Duels wins count toward SoloStone card mastery. Off = 0.28 behaviour (matches are never settled).");
            RunRewards = owner.Config.Bind("Rewards", "GrantRunRewards", true,
                "0.29: the end-of-run chest contents are added to the SoloStone profile (once per run). Off = the chest is shown but nothing is granted (recorded as Ignored).");
            MatchCurrency = owner.Config.Bind("Rewards", "MatchCurrency", false,
                "0.29.3: false = no Gold or Dust after individual Duels matches (SoloStone's settlement amount is taken back at once; class XP, card mastery and packs stay). The run's chest pays the ladder instead.");
            LadderGold = owner.Config.Bind("Rewards", "LadderGold", string.Join(",", SimulatedRewards.LadderGold.Select(v => v.ToString()).ToArray()),
                "0.29.3: end-of-run Gold for 0,1,...,12 wins (13 non-decreasing numbers).");
            LadderDust = owner.Config.Bind("Rewards", "LadderDust", string.Join(",", SimulatedRewards.LadderDust.Select(v => v.ToString()).ToArray()),
                "0.29.3: end-of-run Arcane Dust for 0,1,...,12 wins (13 non-decreasing numbers).");
            var lg = SimulatedRewards.ParseLadder(LadderGold.Value); var ld = SimulatedRewards.ParseLadder(LadderDust.Value);
            if (lg != null) SimulatedRewards.LadderGold = lg; else DuelsPlugin.Warn("Rewards.LadderGold is not 13 non-decreasing numbers; the default ladder is used");
            if (ld != null) SimulatedRewards.LadderDust = ld; else DuelsPlugin.Warn("Rewards.LadderDust is not 13 non-decreasing numbers; the default ladder is used");
            Rerolls = owner.Config.Bind("Rewards", "TreasureRerolls", 1,
                "0.29: rerolls on each treasure reward screen (0 hides the Reroll button).");
            BucketRerolls = owner.Config.Bind("Rewards", "BucketRerolls", 1,
                "0.29.1: rerolls on each card bucket reward screen (separate from the treasure rerolls; 0 hides the button).");
            EmptyFromWins = owner.Config.Bind("Rewards", "EmptyBucketFromWins", 4,
                "0.29.1: from this many wins every card bucket screen offers exactly one empty bucket (0 = never).");
            try
            {
                Ledger = new DuelsRewardLedger(System.IO.Path.Combine(owner.Folder, owner.AutoTestMode || owner.NativeTestMode ? "runs-autotest" : "runs"));
                if (Ledger.Data.SinceUtc == null) { Ledger.Data.SinceUtc = DuelsRunState.Now(); Ledger.Save(); }
                if (Ledger.LoadError != null) DuelsPlugin.Warn("reward ledger: " + Ledger.LoadError + " (renamed .corrupt-*, started empty)");
                var profile = SoloStoneProfileSink.ProfileType;
                var settle = profile.GetMethods(All).First(m => m.Name == "Settle" && m.GetParameters().Length > 3 && m.GetParameters()[0].ParameterType == typeof(string));
                harmony.Patch(settle, prefix: new HarmonyMethod(typeof(DuelsProgression), "BeforeSettle"), postfix: new HarmonyMethod(typeof(DuelsProgression), "AfterSettle"));
                var observe = SoloStoneProfileSink.SoloType("LocalLadder").GetMethods(All).First(m => m.Name == "Observe" && m.GetParameters().Length >= 1);
                harmony.Patch(observe, prefix: new HarmonyMethod(typeof(DuelsProgression), "BeforeObserve"));
            }
            catch (Exception e) { InstallError = e.GetBaseException().Message; DuelsPlugin.Warn("SoloStone progression unavailable (Duels matches stay unsettled): " + InstallError); }
        }

        /// <summary>Why the next Duels match must NOT settle (it is then launched as a SoloStone debug scenario), or null.</summary>
        internal static string UnsettledReason()
        {
            if (InstallError != null) return "progression hooks unavailable: " + InstallError;
            if (Progression == null || !Progression.Value) return "Rewards.SoloStoneProgression is off";
            if (plugin.AutoTestMode || plugin.NativeTestMode) return "automated Duels test";
            if (plugin.Scenarios != null && plugin.Scenarios.Active) return "Duels scenario test";
            var run = plugin.Runs == null ? null : plugin.Runs.Current;
            if (run != null && !string.IsNullOrEmpty(run.DebugTainted)) return "run changed in Debug Mode (" + run.DebugTainted + ")";
            return null;
        }

        /// <summary>The SoloStone starter slot of the Duels hero's class (its record's DeckHero gets the class XP), else null.</summary>
        internal static string ClassSlot(IEnumerable<string> keys, Func<string, bool> hidden, Func<string, string> heroOf)
        {
            var run = plugin.Runs == null ? null : plugin.Runs.Current;
            string cls = run == null || run.HeroClasses.Count == 0 ? null : run.HeroClasses[0];
            if (cls == null) return null;
            return keys.FirstOrDefault(k => !hidden(k) && ClassOf(heroOf(k)) == cls);
        }

        internal static string ClassOf(string heroCardId)
        {
            try { var c = heroCardId == null ? null : SabberStoneCore.Model.Cards.FromId(heroCardId); return c == null ? null : c.Class.ToString(); } catch { return null; }
        }

        /// <summary>The Duels match's SoloStone record exists (called when SoloStone captured the local match).</summary>
        internal static void OnCaptured(MatchSetup setup)
        {
            try
            {
                var profile = SoloStoneProfileSink.SignedIn();
                var pending = profile == null ? null : profile.GetType().GetProperty("Pending").GetValue(profile, null);
                recordId = pending == null ? null : (string)SoloStoneProfileSink.F(pending, "Id");
                recordRunId = setup.RunId;
                recordDeck = new List<string>(setup.PlayerDeck);
                recordGame = null; taint = null;
                bool debug = pending != null && (bool)SoloStoneProfileSink.F(pending, "DebugScenario");
                Log("Match", recordId, null, "match " + setup.MatchNumber + " record " + (recordId ?? "-") + " deck hero " + (pending == null ? "-" : SoloStoneProfileSink.F(pending, "DeckHero")),
                    !debug, debug ? "launched unsettled: " + (UnsettledReason() ?? "debug scenario") : "will settle as a SoloStone Casual match");
            }
            catch (Exception e) { DuelsPlugin.Warn("progression: reading the match record failed: " + e.GetBaseException().Message); }
        }

        /// <summary>Every frame of a Duels match: notices a DebugToolkit edit of this engine game (one taints the match).</summary>
        internal static void Watch(EngineGame game)
        {
            if (game == null || recordId == null) return;
            recordGame = new WeakReference(game);
            if (taint == null) taint = ToolkitTaint(game);
        }

        private static FieldInfo toolkitField; private static bool toolkitTried;
        /// <summary>DebugToolkit 0.6+ marks every engine game it edited (Run, Auto Win, Unlimited Mana): ToolkitEngine.EditedGame.</summary>
        internal static string ToolkitTaint(EngineGame game)
        {
            if (!toolkitTried)
            {
                toolkitTried = true;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type t = null; try { t = a.GetType("SoloStoneMods.DebugToolkit.ToolkitEngine", false); } catch { }
                    if (t != null) { toolkitField = t.GetField("EditedGame", All); break; }
                }
            }
            if (toolkitField == null || game == null) return null;
            var w = toolkitField.GetValue(null) as WeakReference;
            return w != null && ReferenceEquals(w.Target, game) ? "a Debug Mode action changed this match" : null;
        }

        /// <summary>
        /// 0.29.1 fix of the victory softlock: LocalLadder.Observe prefix. Observe picks "debug scenario" or "settled result"
        /// from LocalLadder's own record copy before it calls Settle, so a match a Debug Mode action touched (or a run changed
        /// in Debug Mode) is turned into a debug scenario HERE, on both copies, every frame until the game is complete.
        /// Then it ends exactly like every 0.28 Duels match (no SoloStone result screen, nothing settled).
        /// </summary>
        private static void BeforeObserve(object match)
        {
            try
            {
                if (recordId == null || match == null) return;
                var gp = match.GetType().GetProperty("Game", All);
                var game = gp == null ? null : gp.GetValue(match, null) as EngineGame;
                if (game == null) return;
                string why = taint ?? ToolkitTaint(game) ?? UnsettledReason();
                if (why == null) return;
                if (taint == null) taint = why;
                string done = SoloStoneLadder.Suppress(recordId);
                if (done != null) Log("Match", recordId, null, "settlement suppressed (" + done + ")", false, why);
            }
            catch (Exception e) { DuelsPlugin.Warn("progression: observe guard failed: " + e.GetBaseException().Message); }
        }

        /// <summary>Settle prefix: diagnostics only. It never changes the record any more (that caused the 0.29.0 softlock).</summary>
        private static void BeforeSettle(object __instance, string id)
        {
            try
            {
                if (id == null || id != recordId) return;
                var game = recordGame == null ? null : recordGame.Target as EngineGame;
                string why = taint ?? ToolkitTaint(game) ?? UnsettledReason();
                var data = SoloStoneProfileSink.F(__instance, "data");
                var pending = data == null ? null : SoloStoneProfileSink.F(data, "Pending");
                if (why != null && pending != null && (string)SoloStoneProfileSink.F(pending, "Id") == id && !(bool)SoloStoneProfileSink.F(pending, "DebugScenario"))
                    DuelsPlugin.Warn("progression: match " + id + " settles although " + why + " (the Observe guard did not run before the result); it is settled normally rather than left half-finished");
            }
            catch (Exception e) { DuelsPlugin.Warn("progression: settle check failed: " + e.GetBaseException().Message); }
        }

        private static void AfterSettle(object __instance, string id, object __result)
        {
            if (id == null || id != recordId || __result == null) return;
            string match = recordId; recordId = null;
            try
            {
                Func<string, object> f = n => SoloStoneProfileSink.F(__result, n);
                if ((bool)f("DebugScenario")) { Log("Match", match, null, "not settled (debug scenario)", false, taint ?? UnsettledReason() ?? "debug scenario"); return; }
                string result = (string)f("Result"); int turns = (int)f("Turns"); bool conceded = (bool)f("Conceded");
                int gold = (int)f("Gold") + (int)f("BonusGold") + (int)f("RivalGold");
                int? before = (int?)f("ClassXpBefore"), after = (int?)f("ClassXpAfter");
                var unlocked = f("UnlockedCardIds") as IEnumerable;
                string hero = (string)f("DeckHero");
                var sb = new StringBuilder();
                sb.Append(result + " in " + turns + " turns; +" + gold + " gold" + ((bool)f("PackReward") ? ", +1 pack" : "") + ((int)f("DustReward") > 0 ? ", +" + f("DustReward") + " dust" : ""));
                Log("MatchSettled", match, null, sb.ToString(), true, "SoloStone Casual settlement saved");
                if (MatchCurrency != null && !MatchCurrency.Value)
                {
                    int dustNow = (int)f("DustReward");
                    try
                    {
                        string back = new SoloStoneProfileSink(__instance).ReverseMatchCurrency(gold, dustNow);
                        Log("MatchCurrency", match, null, back, true, "no Gold/Dust per Duels match (the run's chest pays the ladder)");
                        foreach (var n in new[] { "Gold", "BonusGold", "RivalGold" }) SoloStoneProfileSink.SetF(__result, n, 0);   // the result screen's copy only
                        SoloStoneProfileSink.SetF(__result, "DustReward", 0);
                        sb = new StringBuilder(result + " in " + turns + " turns" + ((bool)f("PackReward") ? ", +1 pack" : ""));
                    }
                    catch (Exception e) { Log("MatchCurrency", match, null, gold + " gold", false, "could not take back the match gold (it stays): " + e.GetBaseException().Message); }
                }
                string xp = hero == null || before == null ? "no class (deck hero unknown)" : hero + " class XP " + before + " -> " + after;
                Log("ClassXp", match, null, xp + (unlocked == null ? "" : "; unlocked " + string.Join(",", unlocked.Cast<object>().Select(o => o.ToString()).ToArray())), after > before, after > before ? "recorded by SoloStone" : "no class XP for this result");
                // card mastery (Duels points, then SoloStone's own tiers)
                var sink = new SoloStoneProfileSink(__instance);
                string problem = DuelsMasteryRules.WinProblem(result, conceded, turns);
                var mastery = new List<string>();
                if (problem != null) Log("Mastery", match, null, "", false, problem);
                else
                {
                    var hosts = new HashSet<string>(ContentRegistry.CustomNames.Keys, StringComparer.Ordinal);
                    foreach (var d in CustomTreasures.Defs) hosts.Add(d.Host);
                    foreach (var d in CustomActiveTreasures.Defs) hosts.Add(d.Host);
                    var cards = DuelsMasteryRules.Cards(recordDeck, hosts);
                    int per = SoloStoneProfileSink.MasteryPointsPerWin((string)f("GrindTier"));
                    if (Ledger.CreditMastery(sink.ProfileKey, match, cards, per, recordRunId))
                    {
                        var points = Ledger.Data.Mastery.Where(m => m.Profile == sink.ProfileKey).ToDictionary(m => m.CardId, m => m.Points, StringComparer.Ordinal);
                        var wins = Ledger.Data.Mastery.Where(m => m.Profile == sink.ProfileKey).ToDictionary(m => m.CardId, m => m.Wins, StringComparer.Ordinal);
                        try
                        {
                            mastery = sink.GrantMastery(match, points.Where(p => cards.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value), wins);
                            foreach (var g in mastery) Log("MasteryUnlock", match, g.Split(' ')[0], g, true, "granted through SoloStone's mastery ledger");
                        }
                        catch (Exception e) { Log("MasteryUnlock", match, null, "", false, "grant failed (nothing saved): " + e.GetBaseException().Message); }
                    }
                }
                LastSummary = "Duels match: " + sb + "\n" + xp + (mastery.Count > 0 ? "\nUnlocked: " + string.Join(", ", mastery.Select(Pretty).ToArray()) : "");
                Ledger.Save();
                // SoloStone's own result screen only knows its personal-deck mastery: Duels unlocks get their own notice
                if (mastery.Count > 0) DuelsPlugin.Notify("Card mastery unlocked", string.Join("\n", mastery.Select(Pretty).ToArray()) + "\nAdded to your collection.");
            }
            catch (Exception e) { DuelsPlugin.Warn("progression: after-settle failed: " + e.GetBaseException().Message); }
        }

        private static string Pretty(string grant)
        {
            var parts = grant.Split(' ');
            return (ContentRegistry.CustomNames.ContainsKey(parts[0]) ? parts[0] : CardName(parts[0])) + " " + string.Join(" ", parts.Skip(1).ToArray());
        }

        private static string CardName(string id)
        {
            try { var c = SabberStoneCore.Model.Cards.FromId(id); return c == null ? id : c.Name; } catch { return id; }
        }

        private static void Log(string kind, string matchId, string cardId, string detail, bool applied, string reason)
        {
            if (Ledger == null) return;
            Ledger.AddEvent(kind, recordRunId, matchId, cardId, detail, applied, reason);
            try { Ledger.Save(); } catch (Exception e) { DuelsPlugin.Warn("reward ledger save failed: " + e.Message); }
            DuelsPlugin.Log("progression " + kind + (applied ? "" : " (not applied)") + ": " + detail + " - " + reason);
        }

        /// <summary>RunManager.RunEnded: records the finished run's chest as a Pending (or Ignored) transaction at once.</summary>
        internal static void RecordRun(DuelsRunState run)
        {
            if (Ledger == null || run == null || !run.IsOver || Ledger.Find(run.RunId) != null) return;
            if (string.CompareOrdinal(run.EndedUtc ?? "", Ledger.Data.SinceUtc ?? "") < 0) return;   // ended before 0.29: never paid retroactively
            if (string.IsNullOrEmpty(run.DebugTainted))
            {
                if (RunRewards != null && !RunRewards.Value) run.DebugTainted = "Rewards.GrantRunRewards is off";
                else if (plugin.AutoTestMode || plugin.NativeTestMode || (plugin.Scenarios != null && plugin.Scenarios.Active)) run.DebugTainted = "automated Duels test";
            }
            var tx = Ledger.Record(run, plugin.Rules.MaxWins, run.HeroClasses.FirstOrDefault());
            if (tx != null) DuelsPlugin.Log("run reward " + tx.Id + ": " + tx.Describe() + " -> " + tx.Status + (tx.DebugReason == null ? "" : " (" + tx.DebugReason + ")"));
        }

        /// <summary>Records the chest of a run that just ended (fallback) and delivers pending chests (outside gameplay, every 2 s).</summary>
        internal static void Tick()
        {
            if (Ledger == null || Time.realtimeSinceStartup < nextProcessAt) return;
            nextProcessAt = Time.realtimeSinceStartup + 2f;
            try
            {
                var run = plugin.Runs == null ? null : plugin.Runs.Current;
                if (plugin.Runs != null && plugin.Runs.RunEnded == null) plugin.Runs.RunEnded = RecordRun;
                RecordRun(run);
                if (!Ledger.Data.Transactions.Any(t => t.Status == "Pending" || t.Status == "Committing")) return;
                if (SceneMgr.IsInitialized() && (SceneMgr.Get().GetMode() == SceneMgr.Mode.GAMEPLAY || SceneMgr.Get().IsTransitioning())) return;
                var profile = SoloStoneProfileSink.SignedIn();
                if (profile == null) return;
                foreach (var tx in Ledger.Process(new SoloStoneProfileSink(profile)))
                {
                    if (tx.Status == "Claimed") { DuelsPlugin.Log("run reward " + tx.Id + " claimed: " + tx.Describe() + " (" + tx.Verified + ")"); DuelsPlugin.Notify("Duels rewards received", tx.Describe() + "\nAdded to your collection."); }
                    else if (tx.Status == "Failed" || tx.Status == "NeedsReview") { DuelsPlugin.Warn("run reward " + tx.Id + " " + tx.Status + ": " + tx.Error); DuelsPlugin.Notify("Duels rewards not delivered", tx.Describe() + "\n" + tx.Error); }
                    else DuelsPlugin.Warn("run reward " + tx.Id + " " + tx.Status + ": " + tx.Error);
                }
            }
            catch (Exception e) { DuelsPlugin.Warn("run rewards: " + e.GetBaseException().Message); }
        }

        /// <summary>One line for the run screens: what the last finished run's chest holds and whether it was delivered.</summary>
        internal static string RewardLine(DuelsRunState run)
        {
            if (Ledger == null || run == null) return null;
            var tx = Ledger.Find(run.RunId);
            if (tx == null) return null;
            return "Rewards: " + tx.Describe() + " - " + (tx.Status == "Claimed" ? "received" : tx.Status == "Ignored" ? "not granted (" + tx.DebugReason + ")" : tx.Status.ToLowerInvariant() + (tx.Error == null ? "" : ": " + tx.Error));
        }

        /// <summary>0.29.3: "Estimated reward" for the run overview (the ladder value for the current wins; nothing is granted).</summary>
        internal static string Preview(DuelsRunState run, int maxWins)
        {
            if (run == null) return null;
            int w = Math.Min(run.Wins, maxWins);
            return "Current run: " + w + " win" + (w == 1 ? "" : "s") + ". Estimated reward: " + SimulatedRewards.GoldFor(w) + " Gold, " + SimulatedRewards.DustFor(w) + " Arcane Dust"
                + (w < maxWins ? " (next win: " + SimulatedRewards.GoldFor(w + 1) + " Gold, " + SimulatedRewards.DustFor(w + 1) + " Dust; " + maxWins + " wins: " + SimulatedRewards.GoldFor(maxWins) + " Gold, " + SimulatedRewards.DustFor(maxWins) + " Dust)" : "")
                + (string.IsNullOrEmpty(run.DebugTainted) ? "" : " - not granted: Debug Mode run");
        }

        /// <summary>The class's SoloStone class XP (for the run overview), or -1.</summary>
        internal static int ClassXp(string heroClass)
        {
            try
            {
                var profile = SoloStoneProfileSink.SignedIn();
                if (profile == null || heroClass == null) return -1;
                var map = profile.GetType().GetProperty("ClassXp").GetValue(profile, null) as IEnumerable;
                if (map == null) return -1;
                foreach (var row in map)
                {
                    var key = row.GetType().GetProperty("Key").GetValue(row, null) as string;
                    if (ClassOf(key) == heroClass) return (int)row.GetType().GetProperty("Value").GetValue(row, null);
                }
                return -1;
            }
            catch { return -1; }
        }

        /// <summary>Debug tab: Reward Diagnostics (DebugToolkit reads this by reflection).</summary>
        public static string Diagnostics()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Mode: Casual Duels (SoloStone progression " + (Progression != null && Progression.Value && InstallError == null ? "ON" : "OFF" + (InstallError == null ? "" : ": " + InstallError)) + ", run rewards " + (RunRewards != null && RunRewards.Value ? "ON" : "OFF") + ")");
            var run = plugin == null || plugin.Runs == null ? null : plugin.Runs.Current;
            if (run != null)
            {
                sb.AppendLine("Run: " + run.RunId + "  " + run.Wins + "-" + run.Losses + "  " + run.Phase + "  " + (run.HeroName ?? "-") + " (" + string.Join("/", run.HeroClasses.ToArray()) + ")" + (run.DebugTainted == null ? "" : "  DEBUG: " + run.DebugTainted));
                var offer = plugin.Runs.CurrentOffer;
                if (offer != null && offer.Kind == "Bucket") sb.AppendLine("Bucket offer: round " + offer.Round + " [" + string.Join(", ", offer.Buckets.Select(b => b.Title + " (" + b.Cards.Count + ")").ToArray()) + "]  rerolls " + offer.RerollsUsed + " used, " + plugin.Runs.RerollsLeft + " left");
                if (offer != null && offer.Kind != "Bucket") sb.AppendLine("Treasure offer: round " + offer.Round + " " + offer.Kind + " [" + string.Join(", ", offer.Treasures.ToArray()) + "]  rerolls " + offer.RerollsUsed + " used, " + plugin.Runs.RerollsLeft + " left" + (offer.OriginalTreasures == null ? "" : "  (originally " + string.Join(", ", offer.OriginalTreasures.ToArray()) + ")"));
            }
            else sb.AppendLine("Run: none");
            if (Ledger == null) return sb.ToString();
            var txs = Ledger.Data.Transactions;
            sb.AppendLine("Run rewards: " + txs.Count(t => t.Status == "Pending" || t.Status == "Committing") + " pending, " + txs.Count(t => t.Status == "Claimed") + " claimed, " + txs.Count(t => t.Status == "Failed" || t.Status == "NeedsReview") + " failed, " + txs.Count(t => t.Status == "Ignored") + " ignored");
            foreach (var t in txs.Skip(Math.Max(0, txs.Count - 5)).Reverse())
                sb.AppendLine("  " + t.Id + "  " + t.Status + "  " + t.Wins + "-" + t.Losses + " " + (t.Hero ?? "") + "  " + t.Describe() + (t.Verified == null ? "" : "  collection update: " + t.Verified) + (t.Error == null ? "" : "  error: " + t.Error) + (t.DebugReason == null ? "" : "  ignored: " + t.DebugReason) + "  " + (t.ClaimedUtc ?? t.CreatedUtc));
            sb.AppendLine("Progression events (newest first):");
            foreach (var e in Ledger.Data.Events.Skip(Math.Max(0, Ledger.Data.Events.Count - 14)).Reverse())
                sb.AppendLine("  " + (e.Utc ?? "").Replace('T', ' ').Substring(0, Math.Min(19, (e.Utc ?? "").Length)) + "  " + e.Kind + "  " + (e.Applied ? "YES" : "NO ") + "  " + e.Detail + (string.IsNullOrEmpty(e.Reason) ? "" : "  - " + e.Reason));
            try
            {
                var profile = SoloStoneProfileSink.SignedIn();
                if (profile != null)
                {
                    var sink = new SoloStoneProfileSink(profile);
                    var solo = sink.SoloStoneCounts("PointCounts");
                    var claimed = sink.ClaimedTiers();
                    var near = new List<string>();
                    foreach (var m in Ledger.Data.Mastery.Where(x => x.Profile == sink.ProfileKey))
                    {
                        int total = m.Points + (solo.ContainsKey(m.CardId) ? solo[m.CardId] : 0);
                        var next = SoloStoneProfileSink.Tiers(m.CardId, total).FirstOrDefault(t => t.Points < t.Threshold && !claimed.Contains(t.CardId + ":" + t.Premium));
                        if (next != null) near.Add(CardName(m.CardId) + " (" + m.CardId + ") " + (next.Premium == 1 ? "Golden" : next.Premium == 3 ? "Signature" : "Diamond") + " " + total + "/" + next.Threshold);
                    }
                    sb.AppendLine("Card mastery from Duels: " + Ledger.Data.Mastery.Count(x => x.Profile == sink.ProfileKey) + " cards; closest: " + (near.Count == 0 ? "-" : string.Join("; ", near.OrderByDescending(s => s).Take(5).ToArray())));
                }
            }
            catch (Exception e) { sb.AppendLine("Card mastery: unavailable (" + e.GetBaseException().Message + ")"); }
            if (LastSummary.Length > 0) sb.AppendLine("Last match: " + LastSummary.Replace("\n", " | "));
            return sb.ToString();
        }
    }
}
