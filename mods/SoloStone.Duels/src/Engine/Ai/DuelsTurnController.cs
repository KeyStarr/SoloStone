using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineGame = SabberStoneCore.Model.Game;

namespace SoloStoneMods.Duels.Engine.Ai
{
    /// <summary>Counters of one AI-vs-AI match (headless).</summary>
    public sealed class AiMatchStats
    {
        /// <summary>InvalidActions: the pilot chose an action that is not among the current legal options (0.25: counted here, not as a
        /// pilot error). EngineRefused: a legal option the engine would not process. BudgetOverruns: a decision over the node or
        /// time budget (its action is discarded).</summary>
        public int Decisions, Choices, Fallbacks, InvalidActions, EngineRefused, NoProgress, RepeatedStates, ActionCaps, PilotErrors, BudgetOverruns, Turns, HeroPowers, CardsPlayed, Attacks;
        public int TurnsEnded;
        /// <summary>0.25: the pilot failed to answer an open choice (Discover ...); the first legal option is taken instead.</summary>
        public int ChoiceErrors;
        public long Nodes;
        public double TotalMs, MaxDecisionMs;
        public bool Completed, TurnCap;
        public string Error3;
        public string Result = "", LastAction = "", LastFallback = "", Error = "";
        public readonly List<string> Trace = new List<string>();
        public string Describe()
        {
            return Result + " turns " + Turns + " decisions " + Decisions + " choices " + Choices + " fallbacks " + Fallbacks + " (invalid " + InvalidActions + ", engine-refused " + EngineRefused + ", budget " + BudgetOverruns + ", no-progress "
                + NoProgress + ", repeated " + RepeatedStates + ", action-cap " + ActionCaps + ", pilot errors " + PilotErrors + ", choice errors " + ChoiceErrors + ") max decision "
                + MaxDecisionMs.ToString("0") + " ms" + (Error.Length > 0 ? " ERROR " + Error : "");
        }
    }

    /// <summary>
    /// Guaranteed turn resolution for AI seats (headless harness; the live client runs SoloStone's own NpcTurnRunner, which
    /// has its own deadline and fallback). Each step: ask the seat's pilot with its fair view -> resolve the action against
    /// the engine's CURRENT legal options (an action not in Options() is never processed) -> process -> re-read the state.
    /// Safety: a per-turn action cap, repeated-state detection (same public+private state hash 3 times in one turn), no-progress
    /// detection (a non-end action that changes nothing twice), pilot exceptions and engine refusals all fall back to another
    /// legal action (SoloStone's LocalBot) once and then to End Turn; a choice that cannot be answered falls back to its first
    /// legal option. Every fallback is counted and its reason kept for reproduction (seed + trace).
    /// </summary>
    public sealed class DuelsTurnController
    {
        public int MaxActionsPerTurn = 45, MaxTurns = 70;
        /// <summary>0.25: a decision over these budgets is discarded and replaced by a fallback (0 = off). Nodes as reported by the pilot.</summary>
        public long MaxNodesPerDecision;
        public double DecisionDeadlineMs;
        /// <summary>0.25: repeated-state limit (same state hash N times in one turn) and no-progress limit (N actions that changed nothing).</summary>
        public int RepeatLimit = 3, NoProgressLimit = 2;
        /// <summary>0.25: open choices answered in one turn before the match is stopped as a choice loop, and a wall-clock limit
        /// per match (0 = off). Both end the match with Error set (the cause and the last action), never a freeze.</summary>
        public int MaxChoicesPerTurn = 60;
        public double MaxMatchSeconds;
        /// <summary>Diagnostics: called before every pilot decision and every processed action (null = off).</summary>
        public Action<string> Echo;
        /// <summary>Tests only: replaces the engine's processing of a non-End-Turn task (simulates an engine that accepts an action
        /// but changes nothing, or a state that cycles). Null = the engine.</summary>
        public Func<EngineGame, PlayerTask, bool> ProcessHook;
        /// <summary>Tests: stop when this turn number ends (0 = play to the end).</summary>
        public int StopAfterTurn;
        public bool KeepTrace;
        private static System.Reflection.MethodInfo localBot;

        public AiMatchStats Play(EngineGame g, DuelsBrain p1, DuelsBrain p2)
        {
            var st = new AiMatchStats();
            int lastTurn = -1, perTurn = 0, decisionIndex = 0, choicesThisTurn = 0;
            var clock = Stopwatch.StartNew();
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            int noProgressThisTurn = 0;
            try
            {
                while (g.State == State.RUNNING)
                {
                    if (g.Turn > MaxTurns) { st.TurnCap = true; break; }
                    if (MaxMatchSeconds > 0 && clock.Elapsed.TotalSeconds > MaxMatchSeconds)
                    { st.Error = "match time limit " + MaxMatchSeconds + " s at turn " + g.Turn + " (last action " + st.LastAction + ", last fallback " + st.LastFallback + ")"; break; }
                    if (StopAfterTurn > 0 && g.Turn > StopAfterTurn) break;
                    if (g.Turn != lastTurn) { lastTurn = g.Turn; perTurn = 0; seen.Clear(); noProgressThisTurn = 0; choicesThisTurn = 0; }
                    // ---- open choices (Discover, Choose One cards, ...) -----------------------------------------------
                    var open = g.GetPendingDecisions().FirstOrDefault(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
                    if (open != null)
                    {
                        st.Choices++;
                        if (++choicesThisTurn > MaxChoicesPerTurn)
                        { st.Error = "choice loop: " + choicesThisTurn + " open choices in turn " + g.Turn + " (" + open.Kind + ", last action " + st.LastAction + ")"; break; }
                        var who = g.Player1.Id == open.ControllerId ? g.Player1 : g.Player2;
                        var brain = who == g.Player1 ? p1 : p2;
                        if (!AnswerWithPilot(g, who, brain, open, st, ref decisionIndex)) AnswerFirst(g, open, st);
                        continue;
                    }
                    var actor = g.CurrentPlayer;
                    var seat = actor == g.Player1 ? p1 : p2;
                    var options = actor.Options();
                    var end = options.OfType<EndTurnTask>().FirstOrDefault();
                    string before = StateHash(g);
                    int count; seen.TryGetValue(before, out count); seen[before] = ++count;
                    PlayerTask task = null; string fallback = null;
                    if (perTurn >= MaxActionsPerTurn) { st.ActionCaps++; fallback = "action-cap"; task = end; }
                    else if (noProgressThisTurn >= NoProgressLimit) { st.NoProgress++; fallback = "no-progress"; task = end; }
                    else if (count >= RepeatLimit) { st.RepeatedStates++; fallback = "repeated-state"; task = end; }
                    else
                    {
                        if (Echo != null) Echo("decide t" + g.Turn + " p" + actor.PlayerId + " options " + options.Count + " hand " + actor.HandZone.Count + " board " + actor.BoardZone.Count);
                        task = Decide(g, actor, seat, options, st, ref decisionIndex, out fallback);
                    }
                    if (task == null) { task = end; fallback = fallback ?? "no-action"; }
                    if (task == null) { st.Error = "no legal action and no End Turn (turn " + g.Turn + ")"; break; }
                    if (fallback != null) { st.Fallbacks++; st.LastFallback = fallback + " @t" + g.Turn; }
                    perTurn++;
                    if (task is HeroPowerTask) st.HeroPowers++; else if (task is PlayCardTask) st.CardsPlayed++; else if (task is MinionAttackTask || task is HeroAttackTask) st.Attacks++;
                    st.LastAction = task.FullPrint();
                    if (Echo != null) Echo("process t" + g.Turn + " p" + actor.PlayerId + " " + st.LastAction + (fallback != null ? " [" + fallback + "]" : ""));
                    if (KeepTrace) st.Trace.Add("t" + g.Turn + " p" + actor.PlayerId + " " + st.LastAction + (fallback != null ? " [" + fallback + "]" : ""));
                    bool processed = ProcessHook != null && !(task is EndTurnTask) ? ProcessHook(g, task) : g.Process(task);
                    if (task is EndTurnTask && processed) st.TurnsEnded++;
                    if (!processed)
                    {
                        st.EngineRefused++; st.Fallbacks++; st.LastFallback = "engine refused " + st.LastAction;
                        if (task is EndTurnTask || end == null || !g.Process(end)) { st.Error = "engine refused End Turn (turn " + g.Turn + ")"; break; }
                        st.TurnsEnded++;
                        continue;
                    }
                    if (!(task is EndTurnTask) && g.State == State.RUNNING && StateHash(g) == before) noProgressThisTurn++;
                }
            }
            catch (Exception e) { st.Error = e.GetBaseException().GetType().Name + ": " + e.GetBaseException().Message; if (st.Error3 == null) st.Error3 = e.GetBaseException().ToString(); }
            st.Turns = g.Turn;
            st.Completed = g.State == State.COMPLETE;
            st.Result = st.Completed ? g.Player1.PlayState.ToString() : st.TurnCap ? "TURN_CAP" : "UNFINISHED";
            return st;
        }

        private PlayerTask Decide(EngineGame g, Controller actor, DuelsBrain seat, List<PlayerTask> options, AiMatchStats st, ref int decisionIndex, out string fallback)
        {
            fallback = null;
            if (options.Count == 1) return options[0];
            var sw = Stopwatch.StartNew();
            try
            {
                var decision = PilotDecide(g, actor, seat, ref decisionIndex);
                st.Decisions++;
                st.Nodes += decision.Nodes;
                double took = sw.Elapsed.TotalMilliseconds;
                if ((MaxNodesPerDecision > 0 && decision.Nodes > MaxNodesPerDecision) || (DecisionDeadlineMs > 0 && took > DecisionDeadlineMs))
                {
                    st.BudgetOverruns++;
                    fallback = "budget: " + decision.Nodes + " nodes, " + took.ToString("0") + " ms";
                    return Alternative(options);
                }
                // an action that cannot be matched to a current legal option is illegal (Resolve may return null or throw for a stale one)
                PlayerTask task = null;
                try { task = decision.Action == null ? null : decision.Action.Resolve(options); } catch (Exception) { task = null; }
                if (task == null)
                {
                    st.InvalidActions++;
                    fallback = "illegal action: " + (decision.Action == null ? "none" : decision.Action.ToString());
                    return Alternative(options);
                }
                return task;
            }
            catch (Exception e)
            {
                st.PilotErrors++;
                fallback = "pilot: " + e.GetBaseException().GetType().Name + ": " + e.GetBaseException().Message;
                if (st.Error3 == null) st.Error3 = e.GetBaseException().ToString();   // 0.33: where it happened (first one)
                return Alternative(options);
            }
            finally
            {
                double ms = sw.Elapsed.TotalMilliseconds;
                st.TotalMs += ms; if (ms > st.MaxDecisionMs) st.MaxDecisionMs = ms;
            }
        }

        /// <summary>Fallback: another legal action (SoloStone's LocalBot heuristic), else End Turn.</summary>
        private static PlayerTask Alternative(List<PlayerTask> options)
        {
            try { var alt = LocalBot(options); if (alt != null && options.Contains(alt)) return alt; } catch (Exception) { }
            return options.OfType<EndTurnTask>().FirstOrDefault();
        }

        /// <summary>One decision of a seat for the current player (tests: fairness, lethal checks).</summary>
        public static GoldenDecision DecideOnce(EngineGame g, DuelsBrain seat, int decisionIndex)
        {
            int i = decisionIndex;
            return PilotDecide(g, g.CurrentPlayer, seat, ref i);
        }

        private static GoldenDecision PilotDecide(EngineGame g, Controller actor, DuelsBrain seat, ref int decisionIndex)
        {
            decisionIndex++;
            int seed = unchecked(997 * g.Turn + decisionIndex * 31 + seat.MatchSeed);
            var host = seat.Pilot as IGoldenPilotHost;
            var factory = host == null || host.Options == null ? null : host.Options.FairViewFactory;
            var view = factory == null ? FairBotState.Create(g, actor.PlayerId, seed, seat.Style) : factory(g, actor.PlayerId, seed, seat.Style);
            var ctx = new GoldenContext(g.Turn, decisionIndex, seed, seat.Profile, host == null ? null : host.PublicInputs);
            return seat.Pilot.Decide(view, ctx);
        }

        private bool AnswerWithPilot(EngineGame g, Controller who, DuelsBrain brain, SabberStoneCore.Model.Decisions.PendingDecision open, AiMatchStats st, ref int decisionIndex)
        {
            try
            {
                var options = who.Options();
                var choice = brain == null ? null : PilotDecide(g, who, brain, ref decisionIndex).Action.Resolve(options) as ChooseTask;
                st.Decisions++;
                if (choice == null) return false;
                string error;
                return g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(open.Id, open.ControllerId, choice.Choices), out error);
            }
            catch (Exception e) { st.ChoiceErrors++; st.LastFallback = "choice pilot: " + e.GetBaseException().Message; return false; }
        }

        private static void AnswerFirst(EngineGame g, SabberStoneCore.Model.Decisions.PendingDecision open, AiMatchStats st)
        {
            st.Fallbacks++;
            foreach (var option in open.Options)
            {
                string error;
                if (g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(open.Id, open.ControllerId, new[] { option.OptionId }), out error)) return;
            }
            throw new InvalidOperationException("choice could not be answered: " + open.Kind);
        }

        private static PlayerTask LocalBot(List<PlayerTask> options)
        {
            if (localBot == null) localBot = System.Type.GetType("LocalBot, SoloStone.Plugin", true).GetMethod("Choose", new[] { typeof(List<PlayerTask>) });
            return (PlayerTask)localBot.Invoke(null, new object[] { options });
        }

        /// <summary>Hash of everything an action can change (both sides): repeated hashes inside one turn = a loop.</summary>
        public static string StateHash(EngineGame g)
        {
            var sb = new StringBuilder();
            sb.Append(g.Turn).Append('|').Append(g.CurrentPlayer.PlayerId).Append('|').Append(g.IdEntityDic.Count);
            foreach (var p in new[] { g.Player1, g.Player2 })
            {
                sb.Append('|').Append(p.Hero.Health).Append(',').Append(p.Hero.Armor).Append(',').Append(p.RemainingMana).Append(',')
                  .Append(p.HandZone.Count).Append(',').Append(p.DeckZone.Count).Append(',').Append(p.SecretZone.Count).Append(',')
                  .Append(p.GraveyardZone.Count).Append(',').Append(p.Hero.NumAttacksThisTurn).Append(',').Append(p.Hero.HeroPower == null ? 0 : (p.Hero.HeroPower.IsExhausted ? 1 : 0));
                foreach (var m in p.BoardZone) sb.Append(';').Append(m.Id).Append(':').Append(m.AttackDamage).Append('/').Append(m.Health).Append(m.NumAttacksThisTurn);
                foreach (var c in p.HandZone) sb.Append('h').Append(c.Id).Append(':').Append(c.Cost);
            }
            return sb.ToString();
        }
    }
}
