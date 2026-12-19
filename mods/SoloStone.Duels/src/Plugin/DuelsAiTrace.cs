using System;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineGame = SabberStoneCore.Model.Game;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// 0.29.3 AI decision trace (config Diagnostics.AiDecisionTrace). A prefix on the engine's Game.Process sees every END_TURN
    /// of the Duels opponent BEFORE it is applied, whatever chose it (the deck-aware brain, SoloStone's pilot or a fallback),
    /// and logs: opponent and archetype, turn, mana, hand, the legal actions the engine offers besides ending the turn
    /// (playable cards, Hero Power, attacks), and why the turn ended. "PASS WITH LEGAL ACTIONS" lines flag turns worth
    /// checking; SoloStone's own LOCAL_AI line (same turn) holds the scores, fallback, timeout and mistake fields.
    /// The 2026-11-21 report (Cinderwolf's first turn): the engine offered only The Coin besides END_TURN; the brain kept the
    /// Coin (END_TURN 67.6 vs Coin 65.6, fallback none) and used it on turn 4 for a 3-Cost minion: a legal, intended pass.
    /// </summary>
    internal static class DuelsAiTrace
    {
        internal static ConfigEntry<bool> Enabled;
        internal static string InstallError;

        internal static void Install(DuelsPlugin plugin, Harmony harmony)
        {
            Enabled = plugin.Config.Bind("Diagnostics", "AiDecisionTrace", true,
                "0.29.3: log every Duels opponent END_TURN with its mana, hand and the legal actions it did not take (DUELS ai-trace lines).");
            try
            {
                var process = AccessTools.Method(typeof(EngineGame), "Process", new[] { typeof(PlayerTask), typeof(bool) });
                harmony.Patch(process, prefix: new HarmonyMethod(typeof(DuelsAiTrace), "BeforeProcess"));
            }
            catch (Exception e) { InstallError = e.GetBaseException().Message; DuelsPlugin.Warn("AI decision trace unavailable: " + InstallError); }
        }

        private static void BeforeProcess(EngineGame __instance, PlayerTask __0)
        {
            try
            {
                if (Enabled == null || !Enabled.Value || !(__0 is EndTurnTask)) return;
                var bridge = DuelsPlugin.Instance == null ? null : DuelsPlugin.Instance.Match;
                if (bridge == null || !ReferenceEquals(bridge.EngineGame, __instance)) return;     // the live Duels match only, never AI search clones
                var p = __instance.Player2;
                if (__0.Controller != p || __instance.CurrentPlayer != p) return;
                var legal = p.Options().Where(o => !(o is EndTurnTask)).ToList();
                var setup = bridge.CurrentSetup;
                var opp = setup == null ? null : setup.Opponent;
                string who = opp == null ? "opponent" : (opp.Name ?? "?") + " [" + (opp.ArchetypeName ?? opp.ArchetypeId ?? "-") + ", " + (opp.Style ?? "-") + "]";
                string mana = (p.RemainingMana) + "/" + p.BaseMana + (p.TemporaryMana > 0 ? " +" + p.TemporaryMana + " temp" : "") + (p.OverloadLocked > 0 ? " locked " + p.OverloadLocked : "");
                string hand = string.Join(",", p.HandZone.Select(c => c.Card.Id + "(" + c.Cost + ")").ToArray());
                var plays = legal.OfType<PlayCardTask>().Select(o => o.Source.Card.Id).Distinct().ToList();
                bool power = legal.OfType<HeroPowerTask>().Any();
                int attacks = legal.Count(o => o is MinionAttackTask || o is HeroAttackTask);
                string verdict = legal.Count == 0 ? "no legal action besides END_TURN"
                    : plays.Count == 1 && plays[0] == "GAME_005" && !power && attacks == 0 ? "only The Coin was playable (kept)"
                    : "PASS WITH LEGAL ACTIONS (check the LOCAL_AI line of this turn: scores, fallback, timeout)";
                string line = "ai-trace " + who + " turn " + __instance.Turn + " mana " + mana + " hand [" + hand + "] legal " + legal.Count
                    + " (cards [" + string.Join(",", plays.ToArray()) + "], hero power " + (power ? "yes" : "no") + ", attacks " + attacks + ") -> END_TURN: " + verdict;
                if (verdict.StartsWith("PASS")) DuelsPlugin.Warn(line); else DuelsPlugin.Log(line);
            }
            catch (Exception e) { DuelsPlugin.Warn("ai-trace failed: " + e.GetBaseException().Message); }
        }
    }
}
