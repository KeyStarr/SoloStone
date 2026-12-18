using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;

    /// <summary>
    /// Facts the engine does not keep but Duels cards need (Stelina, 0.7):
    ///  - Mo'arg Outcast: "After you play the left- or right-most card" - ANY card played from either end of the hand
    ///    (the engine only remembers the edge for cards with the Outcast keyword);
    ///  - Outlander: "If you played an Outcast card this turn".
    /// Both are read at the one place the engine looks at hand position before a played card leaves the hand:
    /// OutcastRules.Capture (PlayCard, every card). Postfix only, read-only on the game. Per game instance, so
    /// matches never share state; bot search clones start empty (documented AI limitation).
    /// </summary>
    public static class DuelsEngineHooks
    {
        private sealed class State
        {
            public readonly HashSet<int> FromEdge = new HashSet<int>();
            public readonly Dictionary<int, int> OutcastTurn = new Dictionary<int, int>();   // controller id -> game turn
            public readonly Dictionary<long, List<string>> Played = new Dictionary<long, List<string>>();   // (controller, turn) -> card ids played from hand
        }

        private static readonly ConditionalWeakTable<Game, State> states = new ConditionalWeakTable<Game, State>();
        private static bool installed;
        public static string InstallError;

        public static bool Install(Harmony harmony)
        {
            if (installed) return true;
            try
            {
                var rules = typeof(Game).Assembly.GetType("SabberStoneCore.Actions.OutcastRules", true);
                var capture = AccessTools.Method(rules, "Capture");
                if (capture == null) throw new MissingMethodException("OutcastRules.Capture");
                harmony.Patch(capture, prefix: new HarmonyMethod(typeof(DuelsEngineHooks), "BeforeCapture"));
                // Choose One sub-options of Duels cards (0.10): the engine resolves them as "<id>a"/"<id>b"; Duels cards name
                // theirs differently (Nature's Gifts -> ...p3s1 / ...p3s3). Only ids registered in ChooseOne are touched.
                var options = typeof(Game).Assembly.GetType("SabberStoneCore.Loader.ChooseOneOptions", true);
                var resolve = AccessTools.Method(options, "Resolve");
                if (resolve == null) throw new MissingMethodException("ChooseOneOptions.Resolve");
                harmony.Patch(resolve, prefix: new HarmonyMethod(typeof(DuelsEngineHooks), "BeforeResolve"));
                // PLAY block SubOption of Duels cards (0.10, presentation): see AfterProcess.
                var process = AccessTools.Method(typeof(Game), "Process", new[] { typeof(SabberStoneCore.Tasks.PlayerTasks.PlayerTask), typeof(bool) });
                if (process == null) throw new MissingMethodException("Game.Process(PlayerTask, bool)");
                harmony.Patch(process, prefix: new HarmonyMethod(typeof(DuelsEngineHooks), "BeforeProcess"), postfix: new HarmonyMethod(typeof(DuelsEngineHooks), "AfterProcess"));
                // Choose One Hero Powers get their sub-options in the client's option list (0.11, see AfterAllOptions).
                var allOptions = AccessTools.Method(typeof(SabberStoneCore.Kettle.PowerOptionsBuilder), "AllOptions");
                if (allOptions == null) throw new MissingMethodException("PowerOptionsBuilder.AllOptions");
                harmony.Patch(allOptions, postfix: new HarmonyMethod(typeof(DuelsEngineHooks), "AfterAllOptions"));
                // Combined Choose One effects in printed order, each fully resolved (0.11, see BeforeActivate).
                var activate = AccessTools.Method(typeof(Playable), "ActivateTask");
                if (activate == null) throw new MissingMethodException("Playable.ActivateTask");
                harmony.Patch(activate, prefix: new HarmonyMethod(typeof(DuelsEngineHooks), "BeforeActivate"));
                // SoloStone's option matcher (0.12, see BeforeResolveTask). It lives in SoloStone.Plugin.dll; when it is
                // missing only this fix is lost (reported in MatcherError), not the other hooks.
                try
                {
                    var match = AccessTools.TypeByName("NativeMatch") ?? System.Type.GetType("NativeMatch, SoloStone.Plugin", false);
                    var resolveTask = match == null ? null : AccessTools.Method(match, "ResolveTask", new[] { typeof(SabberStoneCore.Kettle.PowerAllOptions), typeof(int), typeof(int), typeof(int), typeof(int) });
                    if (resolveTask == null) throw new MissingMethodException("NativeMatch.ResolveTask(PowerAllOptions, int, int, int, int)");
                    harmony.Patch(resolveTask, prefix: new HarmonyMethod(typeof(DuelsEngineHooks), "BeforeResolveTask"));
                    MatcherInstalled = true;
                }
                catch (Exception error) { MatcherError = error.GetBaseException().Message; }
                // Duels passive Hero Powers follow the power that is actually installed (0.12, see DuelsPassivePowers).
                DuelsPassivePowers.Install(harmony);
                // Temporary cards in Duels matches: expiry is not a discard (0.13, see DuelsTemporary).
                DuelsTemporary.Install(harmony);
                // Revive (Inexorable Ghoul, 0.16, see DuelsRevive).
                DuelsRevive.Install(harmony);
                // Game copies never run "left the hand" cleanup; failed Duels requests recover (0.17, see DuelsStability).
                DuelsStability.Install(harmony);
                // 0.21: shared events of the final-season treasures (school Spell Damage, Corpses, Discover)
                DuelsTreasureHooks.Install(harmony);
                // 0.35: Reno Jackson's Imbue choice (Reno only) and The Gatling Wand's live @
                RenoImbue.Install(harmony);
                // 0.25: a Rewind whose snapshot a treasure's callback blocks resolves without Rewind (see DuelsRewindGuard)
                DuelsRewindGuard.Install(harmony);
                // 0.30: treasure callbacks travel through the Rewind snapshot instead (see DuelsSnapshotContinuations); the guard
                // stays as the fallback for anything else a snapshot cannot hold
                DuelsSnapshotContinuations.Install(harmony);
                // 0.33: an overloaded player's negative mana no longer breaks the AI's search (see AiManaGuard)
                Ai.AiManaGuard.Install(harmony);
                Ai.AiPassiveView.Install(harmony);
                installed = true;
                return true;
            }
            catch (Exception error) { InstallError = error.GetBaseException().Message; return false; }
        }

        /// <summary>0.33: a copied game (the AI's search) knows what its original knew: cards played from the ends of the hand, Outcast
        /// cards this turn. Without it the search offered Outlander in the view and refused it in the next copy (the pilot failed with
        /// "Sequence contains no matching element" on every decision of that turn).</summary>
        internal static void CopyState(Game from, Game to)
        {
            State s, t;
            if (from == null || to == null || !states.TryGetValue(from, out s) || states.TryGetValue(to, out t)) return;
            t = new State();
            t.FromEdge.UnionWith(s.FromEdge);
            foreach (var kv in s.OutcastTurn) t.OutcastTurn[kv.Key] = kv.Value;
            foreach (var kv in s.Played) t.Played[kv.Key] = new List<string>(kv.Value);
            states.Add(to, t);
        }

        private static void BeforeCapture(IPlayable source)
        {
            try
            {
                if (source == null || source.Controller == null) return;
                var c = source.Controller;
                var state = states.GetOrCreateValue(c.Game);
                bool inHand = source.Zone == c.HandZone;
                int pos = source.ZonePosition, count = c.HandZone.Count;
                if (inHand && (pos == 0 || pos == count - 1)) state.FromEdge.Add(source.Id); else state.FromEdge.Remove(source.Id);
                if (inHand && source.Card[GameTag.OUTCAST] == 1) state.OutcastTurn[c.Id] = c.Game.Turn;
                if (inHand) DuelsTemporary.RecordPlay(source);   // 0.13: "if you've played a Temporary card this turn"
                if (inHand)
                {
                    long key = ((long)c.Id << 32) | (uint)c.Game.Turn;
                    List<string> list;
                    if (!state.Played.TryGetValue(key, out list)) state.Played[key] = list = new List<string>();
                    list.Add(source.Card.Id);
                }
            }
            catch (Exception) { }
        }

        /// <summary>Every card the Duels content scripts (filled by ContentRegistry).</summary>
        public static readonly HashSet<string> DuelsCards = new HashSet<string>(StringComparer.Ordinal);
        public static int PlayRowsFixed;

        private static void BeforeProcess(Game __instance, out int __state)
        {
            __state = __instance != null && __instance.History ? __instance.PowerHistory.Full.Count : -1;
        }

        /// <summary>
        /// The engine writes the PLAY block of a Hero Power with Index 0 always, and of a played card with Index 0 unless a
        /// Choose One option was picked; the transport sends Index as the client's SubOption. Retail sends SubOption -1
        /// (34/34 Hero Power PLAY blocks in the user's 2026 logs) and the chosen option for Choose One. With 0 the client's
        /// PowerSpellController plays the card's m_SubOptionEffectDefs[0] instead of its play effect - for Wyrm Bolt the
        /// Mana Wyrm spawn instead of the bolt, for Nature's Gifts always the first option. Corrected here for the Duels
        /// cards only (history rows; normal SoloStone cards are untouched).
        /// </summary>
        private static void AfterProcess(Game __instance, SabberStoneCore.Tasks.PlayerTasks.PlayerTask __0, int __state)
        {
            try
            {
                if (__state < 0 || __0 == null || DuelsCards.Count == 0) return;
                var full = __instance.PowerHistory.Full;
                for (int i = __state; i < full.Count; i++)
                {
                    var b = full[i] as SabberStoneCore.Kettle.PowerHistoryBlockStart;
                    if (b == null || b.BlockType != BlockType.PLAY || b.Index != 0) continue;
                    IPlayable source;
                    if (!__instance.IdEntityDic.TryGetValue(b.Source, out source) || !DuelsCards.Contains(source.Card.Id)) continue;
                    bool chose = source.ChooseOne && __0.ChooseOne > 0 && !SabberStoneCore.Actions.Generic.UsesChooseBoth(source);
                    b.Index = chose ? __0.ChooseOne - 1 : -1;
                    PlayRowsFixed++;
                }
            }
            catch (Exception) { }
        }

        public static int HeroPowerSubOptionsAdded, CombinedOrdered;

        /// <summary>
        /// The engine's option builder (PowerOptionsBuilder.AllOptions) gives Choose One CARDS their sub-options but not
        /// Choose One HERO POWERS: the client then shows no choice for Nature's Gifts and sends the power with sub=-1, which
        /// matches no engine task (only choices 1 and 2 exist), so clicking did nothing (user log 2026-11-14, 7 clicks).
        /// For the Duels Choose One Hero Powers the two sub-options are added here, built exactly like the card ones
        /// (entity = the power's ChooseOnePlayables[i-1], targets of that choice's tasks).
        /// </summary>
        private static void AfterAllOptions(Game game, SabberStoneCore.Kettle.PowerAllOptions __result, List<SabberStoneCore.Tasks.PlayerTasks.PlayerTask> list)
        {
            try
            {
                if (__result == null || list == null || game == null) return;
                foreach (var option in __result.PowerOptionList)
                {
                    if (option.MainOption == null || option.SubOptions.Count > 0) continue;
                    IPlayable power;
                    if (!game.IdEntityDic.TryGetValue(option.MainOption.EntityId, out power) || !(power is HeroPower)) continue;
                    // hero power tasks may carry no Source (the builder groups them by the controller's power)
                    var tasks = list.Where(t => t.PlayerTaskType == SabberStoneCore.Tasks.PlayerTasks.PlayerTaskType.HERO_POWER
                        && (t.Source != null ? t.Source.Id : t.Controller.Hero.HeroPower.Id) == power.Id).ToList();
                    if (tasks.Count == 0) continue;
                    if (!power.ChooseOne || power.ChooseOnePlayables == null || !DuelsCards.Contains(power.Card.Id)) continue;
                    for (int i = 1; i < 3; i++)
                    {
                        var choice = tasks.Where(t => t.ChooseOne == i).ToList();
                        if (choice.Count == 0) continue;
                        var targets = choice.Where(t => t.ActionTarget != null).Select(t => t.ActionTarget.Id).ToList();
                        option.SubOptions.Add(new SabberStoneCore.Kettle.PowerSubOption { EntityId = power.ChooseOnePlayables[i - 1].Id, Targets = targets.Count > 0 ? targets : null });
                        HeroPowerSubOptionsAdded++;
                    }
                }
            }
            catch (Exception) { }
        }

        public static bool MatcherInstalled;
        public static string MatcherError;
        public static int HeroPowerChoicesResolved;

        /// <summary>
        /// 0.12 (user session 2026-11-14, Nature's Gifts: the two choice cards showed but neither click did anything; the
        /// log has 30 LOCAL_OPTION rows with sub=0/1 and no history after them). SoloStone's NativeMatch.ResolveTask narrows
        /// the candidate tasks to the chosen Choose One branch only for PlayCardTask; a Choose One HERO POWER has one
        /// HeroPowerTask per branch, so both matched, the matcher threw "Option target, sub-option, or board position is
        /// not legal" and the client stayed in its choice state. For the Duels Choose One Hero Powers only, this prefix
        /// resolves the clicked sub-option to the HeroPowerTask of exactly that branch (same rules as the original: the
        /// sub-option entity must be one of the power's ChooseOnePlayables, target and position must match, and exactly one
        /// task must remain). Anything else, including an illegal choice, goes to the original matcher unchanged.
        /// </summary>
        private static bool BeforeResolveTask(SabberStoneCore.Kettle.PowerAllOptions __0, int __1, int __2, int __3, int __4, ref SabberStoneCore.Tasks.PlayerTasks.PlayerTask __result)
        {
            try
            {
                var task = ResolveHeroPowerChoice(__0, __1, __2, __3, __4);
                if (task == null) return true;
                __result = task;
                HeroPowerChoicesResolved++;
                return false;
            }
            catch (Exception) { return true; }
        }

        /// <summary>The HeroPowerTask a client option (index, target, sub, position) names for a Duels Choose One Hero Power,
        /// or null when the option is not one (the original matcher then decides, and rejects what is illegal).</summary>
        public static SabberStoneCore.Tasks.PlayerTasks.PlayerTask ResolveHeroPowerChoice(SabberStoneCore.Kettle.PowerAllOptions options, int index, int target, int sub, int position)
        {
            if (options == null || options.PowerOptionList == null || options.PlayerTaskList == null) return null;
            if (index < 0 || index >= options.PowerOptionList.Count || sub < 0 || position != 0) return null;
            var option = options.PowerOptionList[index];
            if (option.OptionType != OptionType.POWER || option.MainOption == null || sub >= option.SubOptions.Count) return null;
            var any = options.PlayerTaskList.FirstOrDefault(t => t != null && t.Controller != null);
            if (any == null) return null;
            var game = any.Controller.Game;
            IPlayable entity;
            if (!game.IdEntityDic.TryGetValue(option.MainOption.EntityId, out entity)) return null;
            var power = entity as HeroPower;
            if (power == null || !power.ChooseOne || power.ChooseOnePlayables == null || !DuelsCards.Contains(power.Card.Id)) return null;
            int branch = Array.FindIndex(power.ChooseOnePlayables, p => p != null && p.Id == option.SubOptions[sub].EntityId) + 1;
            if (branch <= 0) return null;
            var matches = options.PlayerTaskList.Where(t => t.PlayerTaskType == SabberStoneCore.Tasks.PlayerTasks.PlayerTaskType.HERO_POWER
                && (t.Source != null ? t.Source.Id : t.Controller.Hero.HeroPower.Id) == power.Id
                && (t.ActionTarget != null ? t.ActionTarget.Id : 0) == target && t.ChooseOne == branch).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        /// <summary>Cards whose engine definition already handles "both" itself (Playable.ActivateTask's own list).</summary>
        private static readonly HashSet<string> OwnBoth = new HashSet<string>(StringComparer.Ordinal) { "EX1_165", "BRM_010", "AT_042", "UNG_101", "ICC_051", "ICC_047" };

        /// <summary>Order of combined effects per card when it is not the sub-card order a -> b (none known so far). The
        /// default is the order of the card's two option cards (client data / engine "a","b"), which is the order the
        /// client shows them and the order Fandral-style "both" resolves them: Wisps of the Old Gods = summon, then +2/+2;
        /// Power of the Wild = Panther ("a"), then +1/+1.</summary>
        public static readonly Dictionary<string, int[]> CombinedOrder = new Dictionary<string, int[]>(StringComparer.Ordinal);

        private static System.Reflection.MethodInfo processTasks;
        private static System.Reflection.MethodInfo activateTask;

        /// <summary>
        /// "Both effects combined" (Marvelous Mycelium's CHOOSE_BOTH entity tag): the engine enqueues option A's and
        /// option B's tasks one after the other, so an option that itself enqueues (Many Wisps: seven queued summons)
        /// resolves AFTER the other one (Big Wisps' +2/+2 missed the Wisps). Rule used: the options resolve in the order of
        /// the card's option cards (a, then b), each completely. Here option A is activated and its queue processed before option B starts.
        /// Only entities carrying CHOOSE_BOTH themselves (Duels); a Fandral-style controller rule keeps the engine's path.
        /// </summary>
        private static bool BeforeActivate(Playable __instance, ref PowerActivation activation, ref IPlayable target, ref int chooseOne, ref IPlayable source, bool fromDeath)
        {
            try
            {
                if (__instance == null || !__instance.ChooseOne || __instance[GameTag.CHOOSE_BOTH] <= 0 || __instance.ChooseOnePlayables == null
                    || __instance.ChooseOnePlayables.Length < 2 || OwnBoth.Contains(__instance.Card.Id)) return true;
                var game = __instance.Game;
                int[] order;
                if (!CombinedOrder.TryGetValue(__instance.Card.Id, out order)) order = new[] { 0, 1 };
                if (processTasks == null) processTasks = typeof(Game).GetMethod("ProcessTasks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                for (int k = 0; k < order.Length; k++)
                {
                    if (activateTask == null) activateTask = AccessTools.Method(typeof(Playable), "ActivateTask");   // 'in' parameters: not callable from C# 5
                    activateTask.Invoke(__instance.ChooseOnePlayables[order[k]], new object[] { activation, target, chooseOne, __instance, fromDeath });
                    if (k < order.Length - 1)
                    {
                        processTasks.Invoke(game, null);
                        game.DeathProcessingAndAuraUpdate();
                    }
                }
                CombinedOrdered++;
                return false;
            }
            catch (Exception) { return true; }
        }

        /// <summary>Duels Choose One cards: parent id -> its two sub-option card ids (client data).</summary>
        public static readonly Dictionary<string, string[]> ChooseOne = new Dictionary<string, string[]>(StringComparer.Ordinal);

        private static bool BeforeResolve(SabberStoneCore.Model.Card parent, ref SabberStoneCore.Model.Card[] __result)
        {
            string[] ids;
            if (parent == null || !ChooseOne.TryGetValue(parent.Id, out ids)) return true;
            __result = new[] { SabberStoneCore.Model.Cards.FromId(ids[0]), SabberStoneCore.Model.Cards.FromId(ids[1]) };
            return false;
        }

        /// <summary>The card was played from the left- or right-most position of its owner's hand.</summary>
        public static bool PlayedFromEdge(IPlayable card)
        {
            State state;
            return card != null && states.TryGetValue(card.Game, out state) && state.FromEdge.Contains(card.Id);
        }

        /// <summary>The card ids this controller played from hand on that game turn (Ace in the Hole), in order.</summary>
        public static List<string> PlayedOnTurn(Controller c, int turn)
        {
            State state; List<string> list;
            return c != null && states.TryGetValue(c.Game, out state) && state.Played.TryGetValue(((long)c.Id << 32) | (uint)turn, out list)
                ? new List<string>(list) : new List<string>();
        }

        /// <summary>The controller played a card with Outcast this turn (from any position).</summary>
        public static bool PlayedOutcastThisTurn(Controller c)
        {
            State state; int turn;
            return c != null && states.TryGetValue(c.Game, out state) && state.OutcastTurn.TryGetValue(c.Id, out turn) && turn == c.Game.Turn;
        }

        public static bool Installed { get { return installed; } }
    }
}
