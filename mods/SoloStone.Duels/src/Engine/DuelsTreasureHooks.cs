using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;

    /// <summary>
    /// 0.21: engine events the final-season Passive Treasures need and the engine does not raise as triggers. One hook per
    /// event, shared by every passive (no hook per treasure):
    ///  - school Spell Damage ("Fire Spell Damage +1"): postfix of SpellDamageRules.Bonus - the bonus of the passives the
    ///    spell's controller owns for that spell's school;
    ///  - Corpses gained / spent: postfixes of CorpseRules.Gain / TrySpend;
    ///  - "after you Discover": prefix of the engine's Discover completion record (HistoryRecorder.Discover, called on every
///    pick; HistoryDiscoverId != 0 marks a Discover, as opposed to other choices).
    /// A passive "owns" an effect while its card is in its owner's SETASIDE as a resolved Start of Game source (Duels passive
    /// mechanism), so nothing applies outside Duels matches or to a player without the passive. Handlers never throw into
    /// the engine.
    /// </summary>
    public static class DuelsTreasureHooks
    {
        public static string InstallError;
        private static bool installed;

        /// <summary>Passive card id -> (spell school, bonus) for school Spell Damage.</summary>
        public static readonly Dictionary<string, int> SchoolSpellDamage = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Handlers: (owner, passive entity, amount).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, int>> OnCorpseGain = new Dictionary<string, Action<Controller, IPlayable, int>>(StringComparer.Ordinal);
        public static readonly Dictionary<string, Action<Controller, IPlayable, int>> OnCorpseSpend = new Dictionary<string, Action<Controller, IPlayable, int>>(StringComparer.Ordinal);
        /// <summary>Handlers: (chooser, passive entity, chosen entity).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IPlayable>> OnDiscover = new Dictionary<string, Action<Controller, IPlayable, IPlayable>>(StringComparer.Ordinal);

        /// <summary>Handlers keyed by the card id of the Discover's SOURCE (an active treasure): (chooser, source entity, chosen
        /// entity). Runs as the pick is recorded, before the engine moves the chosen card (its ChoiceAction).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IPlayable>> OnDiscoverAny = new Dictionary<string, Action<Controller, IPlayable, IPlayable>>(StringComparer.Ordinal);

        /// <summary>Handlers for "after you Dredge": (chooser, passive entity, card put on top).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IPlayable>> OnDredge = new Dictionary<string, Action<Controller, IPlayable, IPlayable>>(StringComparer.Ordinal);

        /// <summary>0.26 custom treasures. (owner, passive entity, Imbue source).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IEntity>> OnImbue = new Dictionary<string, Action<Controller, IPlayable, IEntity>>(StringComparer.Ordinal);
        /// <summary>(owner, passive entity, the card that was Prepared).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IPlayable>> OnPrepare = new Dictionary<string, Action<Controller, IPlayable, IPlayable>>(StringComparer.Ordinal);
        /// <summary>(owner, passive entity, the Soldier a Herald summoned).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IPlayable>> OnHeraldSoldier = new Dictionary<string, Action<Controller, IPlayable, IPlayable>>(StringComparer.Ordinal);
        /// <summary>(owner, passive entity, the Old God that used an ability).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IPlayable>> OnOldGodAbility = new Dictionary<string, Action<Controller, IPlayable, IPlayable>>(StringComparer.Ordinal);
        /// <summary>(chooser, passive entity, (chosen, the options it was chosen from)).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, KeyValuePair<IPlayable, List<IPlayable>>>> OnDiscoverOptions =
            new Dictionary<string, Action<Controller, IPlayable, KeyValuePair<IPlayable, List<IPlayable>>>>(StringComparer.Ordinal);
        /// <summary>Passives under which every Kindred clause activates (Call of the Ancestors) / triggers twice (Primal Instinct).</summary>
        public static readonly HashSet<string> KindredAlways = new HashSet<string>(StringComparer.Ordinal), KindredTwice = new HashSet<string>(StringComparer.Ordinal);
        public static string Install026Error;
        /// <summary>0.26.1: (owner, passive, (completed Quest, reward card id or null for a non-card reward)).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, KeyValuePair<IPlayable, string>>> OnQuestComplete =
            new Dictionary<string, Action<Controller, IPlayable, KeyValuePair<IPlayable, string>>>(StringComparer.Ordinal);
        /// <summary>(owner, passive, the combined Shatter card that two fragments formed in hand).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IPlayable>> OnShatterCombine = new Dictionary<string, Action<Controller, IPlayable, IPlayable>>(StringComparer.Ordinal);
        /// <summary>(owner, passive, the Assembled card the Assemble put into the hand).</summary>
        public static readonly Dictionary<string, Action<Controller, IPlayable, IPlayable>> OnAssemble = new Dictionary<string, Action<Controller, IPlayable, IPlayable>>(StringComparer.Ordinal);
        /// <summary>Passives under which a DRAWN Shatter card stays whole (Azeroth's Integrity) / the first Old God ability of a
        /// turn runs twice (Inevitable Prophecy).</summary>
        public static readonly HashSet<string> ShatterStaysWhole = new HashSet<string>(StringComparer.Ordinal), OldGodTwice = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Engine-private tag on a copy: the id of the opponent's entity it was copied from (Generic.Copy).</summary>
        public const GameTag CopyOf = (GameTag)33950;
        public static int AssembleFinishCalls, AssembleSeen, AssembleDepthAtFinish;
        /// <summary>0.26.2: actions queued during a pick (OnDiscover handlers) that must run once the pick has resolved - e.g. a Dark
        /// Gift for the picked minion, which needs the minion in its final zone for its stats to apply.</summary>
        [ThreadStatic] private static List<Action> afterPick;
        public static void AfterPick(Action action) { if (action == null) return; if (afterPick == null) afterPick = new List<Action>(); afterPick.Add(action); }
        public static string AssembleError;
        [ThreadStatic] private static int drawing;
        [ThreadStatic] private static bool oldGodRepeat;

        [ThreadStatic] private static int depth;

        // ---- 0.26.4: effects on a Discovered card wait until that card is in its owner's hand -------------------------------
        // Modern Discovers (DiscoverThenContinueTask) move the pick to the hand in a continuation AFTER ChoicePick returns; a
        // Dark Gift or a cost modifier given while the card is still set aside is lost on that move (client report 0.26.3).
        private sealed class PendingHand { public Game G; public Controller C; public IPlayable Picked; public string CardId; public int Turn; public Action<IPlayable> Act; }
        [ThreadStatic] private static List<PendingHand> pendingHand;
        [ThreadStatic] private static int handPhase;
        public static int PendingHandCount { get { return pendingHand == null ? 0 : pendingHand.Count; } }

        // ---- 0.28: one-shot actions on the next Assembled card of a player (custom actives Titanforge Blueprint, Forbidden Splicing)
        [ThreadStatic] private static List<KeyValuePair<Controller, Action<IPlayable>>> pendingAssemble;
        public static void WhenAssembled(Controller c, Action<IPlayable> act)
        {
            if (c == null || act == null) return;
            if (pendingAssemble == null) pendingAssemble = new List<KeyValuePair<Controller, Action<IPlayable>>>();
            pendingAssemble.Add(new KeyValuePair<Controller, Action<IPlayable>>(c, act));
        }
        private static bool PendingAssembleFor(Controller c) { return pendingAssemble != null && pendingAssemble.Any(x => x.Key == c); }

        /// <summary>Runs 'act' on the picked card once it is in its owner's hand (after the hand phase that put it there). A pick
        /// that never reaches the hand this turn (cast, summoned, burned) is dropped at the end of the turn.</summary>
        public static void WhenInHand(Controller c, IPlayable picked, Action<IPlayable> act)
        {
            if (c == null || picked == null || act == null) return;
            if (pendingHand == null) pendingHand = new List<PendingHand>();
            pendingHand.Add(new PendingHand { G = c.Game, C = c, Picked = picked, CardId = picked.Card.Id, Turn = c.Game.Turn, Act = act });
            // already in hand and no hand phase running (e.g. registered from a choice's after-task): apply now
            if (picked.Zone == c.HandZone && handPhase == 0 && drawing == 0) FlushHand();
        }

        private static void FlushHand()
        {
            if (pendingHand == null || pendingHand.Count == 0) return;
            foreach (var p in pendingHand.ToList())
            {
                if (p.G.Turn != p.Turn || p.G.State == State.COMPLETE) { pendingHand.Remove(p); continue; }
                if (p.Picked.Zone != p.C.HandZone) continue;
                pendingHand.Remove(p);
                try { p.Act(p.Picked); } catch (Exception) { }
            }
        }

        private static void AfterHandAdd(SabberStoneCore.Model.Zones.HandZone __instance, IPlayable entity)
        {
            if (pendingHand == null || pendingHand.Count == 0 || entity == null) return;
            // a deck Discover can deliver the deck original instead of the offered entity: same player, same card
            foreach (var p in pendingHand)
                if (p.C == __instance.Controller && p.Picked != entity && p.Picked.Zone != p.C.HandZone && entity.Card.Id == p.CardId) { p.Picked = entity; break; }
            if (handPhase == 0 && drawing == 0) FlushHand();
        }
        private static void BeforeHandPhase() { handPhase++; }
        private static void AfterHandPhase() { if (handPhase > 0) handPhase--; if (handPhase == 0 && drawing == 0) FlushHand(); }

        // ---- 0.26.4: UNTOUCHABLE minions (Underfel Rift, Nether Portal, ...) are not destroyed or transformed by other cards ---
        // The engine already ignores them for damage, targeting and the EntityType board lists, but card scripts that loop over
        // the whole board (Archmage Rafaam) or call Destroy() directly reached them. A minion's own effect on itself is allowed.
        [ThreadStatic] private static List<IEntity> effectSources;
        [ThreadStatic] private static int transformDepth;
        public static int UntouchableBlocked;

        private static void PushSource(IEntity source) { if (effectSources == null) effectSources = new List<IEntity>(); effectSources.Add(source); }
        private static void PopSource() { if (effectSources != null && effectSources.Count > 0) effectSources.RemoveAt(effectSources.Count - 1); }
        private static void BeforeDestroyTask(ref IEntity source) { PushSource(source); }
        private static void FinallyDestroyTask() { PopSource(); }
        private static void BeforeTransformTask(ref IEntity source) { PushSource(source); transformDepth++; }
        private static void FinallyTransformTask() { PopSource(); if (transformDepth > 0) transformDepth--; }

        public static bool ProtectedUntouchable(IPlayable target)
        {
            var m = target as Minion;
            if (m == null || !m.Card.Untouchable || m.Zone == null || m.Zone.Type != SabberStoneCore.Enums.Zone.PLAY) return false;
            if (!DuelsTemporary.IsDuels(m.Game)) return false;
            var src = effectSources != null && effectSources.Count > 0 ? effectSources[effectSources.Count - 1] : null;
            if (src != null && src.Id == m.Id) return false;   // its own effect (Sherazin-style self transform)
            UntouchableBlocked++;
            return true;
        }
        private static bool BeforeMinionDestroy(Minion __instance) { return !ProtectedUntouchable(__instance); }
        private static bool BeforeTransformBlock(Minion __2, ref bool __result)
        {
            if (transformDepth == 0 || !ProtectedUntouchable(__2)) return true;
            __result = false; return false;
        }
        private static bool BeforeChangeEntity(IPlayable __1, ref IPlayable __result)
        {
            if (transformDepth == 0 || !ProtectedUntouchable(__1)) return true;
            __result = null; return false;
        }

        // ---- 0.26.4: a card reward delivered exactly as the engine delivers a Quest reward ------------------------------------
        private static System.Reflection.MethodInfo grantCardReward;
        /// <summary>QuestRules.GrantCardReward: FULL_ENTITY created in HAND with the Quest as displayed creator (an AddCardTo
        /// inside the reward block was not shown by the client). Returns the new hand card, or null (hand full: the engine keeps
        /// it pending and delivers it later).</summary>
        public static IPlayable GrantQuestRewardCard(Controller c, string cardId, int creatorId)
        {
            if (grantCardReward == null) grantCardReward = AccessTools.Method(typeof(Game).Assembly.GetType("SabberStoneCore.Actions.QuestRules", true), "GrantCardReward");
            int first = IdIndex(c.Game);
            grantCardReward.Invoke(null, new object[] { c, cardId, creatorId });
            return c.HandZone.LastOrDefault(x => x.Id >= first && x.Card.Id == cardId);
        }

        public static bool Install(Harmony harmony)
        {
            if (installed) return true;
            try
            {
                var asm = typeof(Game).Assembly;
                var sdr = asm.GetType("SabberStoneCore.Actions.SpellDamageRules", true);
                harmony.Patch(AccessTools.Method(sdr, "Bonus"), postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterBonus"));
                var corpse = asm.GetType("SabberStoneCore.Actions.CorpseRules", true);
                harmony.Patch(AccessTools.Method(corpse, "Gain"), postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterGain"));
                harmony.Patch(AccessTools.Method(corpse, "TrySpend"), postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterSpend"));
                // the engine's Discover completion record, called on every pick (HistoryRecorder.Discover); prefix: it clears the id
                var rec = asm.GetType("SabberStoneCore.Model.HistoryRecorder", true);
                harmony.Patch(AccessTools.Method(rec, "Discover", new[] { typeof(Choice), typeof(int) }), prefix: new HarmonyMethod(typeof(DuelsTreasureHooks), "BeforeDiscoverRecord"));
                installed = true;
                Install026(harmony, asm);
                return true;
            }
            catch (Exception e) { InstallError = e.GetBaseException().Message; return false; }
        }

        public static bool Installed { get { return installed; } }

        /// <summary>0.26 custom-treasure hooks; each is optional (a missing engine method disables only the treasures that need it).</summary>
        private static void Install026(Harmony harmony, System.Reflection.Assembly asm)
        {
            var errors = new List<string>();
            Action<string, string, string, bool> patch = (type, method, handler, prefix) =>
            {
                try
                {
                    var t = asm.GetType(type, true);
                    var m = AccessTools.Method(t, method);
                    if (m == null) { errors.Add(type + "." + method + " missing"); return; }
                    var h = new HarmonyMethod(typeof(DuelsTreasureHooks), handler);
                    if (prefix) harmony.Patch(m, prefix: h); else harmony.Patch(m, postfix: h);
                }
                catch (Exception e) { errors.Add(type + "." + method + ": " + e.GetBaseException().Message); }
            };
            patch("SabberStoneCore.Actions.ImbueRules", "Imbue", "AfterImbue", false);
            patch("SabberStoneCore.Actions.PrepareRules", "Prepare", "AfterPrepare", false);
            patch("SabberStoneCore.Actions.HeraldRules", "Resolve", "AfterHerald", false);
            patch("SabberStoneCore.Actions.OldGodRules", "Activate", "AfterOldGod", false);
            patch("SabberStoneCore.Actions.KindredRules", "Match", "AfterKindredMatch", false);
            patch("SabberStoneCore.Actions.KindredRules", "BeginMatchedClause", "AfterKindredClause", false);
            patch("SabberStoneCore.Actions.KindredRules", "HandDiscount", "AfterKindredDiscount", false);
            patch("SabberStoneCore.Actions.QuestRules", "GrantReward", "AfterQuestReward", false);
            patch("SabberStoneCore.Actions.ShatterRules", "StabilizeHand", "BeforeStabilize", true);
            patch("SabberStoneCore.Actions.ShatterRules", "StabilizeHand", "AfterStabilize", false);
            patch("SabberStoneCore.Actions.ShatterRules", "Split", "BeforeSplit", true);
            patch("SabberStoneCore.Actions.ShatterRules", "Split", "AfterSplit", false);
            patch("SabberStoneCore.Actions.AssembleRules", "Finish", "BeforeAssembleFinish", true);
            patch("SabberStoneCore.Actions.AssembleRules", "Finish", "AfterAssembleFinish", false);
            try
            {
                var gen = asm.GetType("SabberStoneCore.Actions.Generic", true);
                foreach (var m in gen.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).Where(m => m.Name == "Draw"))
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(DuelsTreasureHooks), "BeforeDraw"), postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterDraw"));
                }
                var copy = gen.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).FirstOrDefault(m => m.Name == "Copy" && m.ReturnType == typeof(IPlayable));
                if (copy == null) errors.Add("Generic.Copy missing"); else harmony.Patch(copy, postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterCopy"));
                // the Old God ability effect closure inside OldGodRules.Power (one compiled method for every ability)
                var og = asm.GetType("SabberStoneCore.Actions.OldGodRules", true);
                var closure = og.GetNestedTypes(System.Reflection.BindingFlags.NonPublic).SelectMany(t => t.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
                    .FirstOrDefault(m => m.Name.StartsWith("<Power>", StringComparison.Ordinal));
                if (closure == null) errors.Add("OldGodRules.Power closure missing");
                else harmony.Patch(closure, postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterOldGodPower"));
            }
            catch (Exception e) { errors.Add("0.26.1 hooks: " + e.GetBaseException().Message); }
            try
            {
                // Generic.ChoicePick is a delegate field: patch the method behind it
                var gen = asm.GetType("SabberStoneCore.Actions.Generic", true);
                var field = gen.GetField("ChoicePick", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                var prop = gen.GetProperty("ChoicePick", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);   // a property returning the delegate
                var del = (field != null ? field.GetValue(null) : prop != null ? prop.GetValue(null, null) : null) as Delegate;
                if (del == null) errors.Add("Generic.ChoicePick missing");
                else harmony.Patch(del.Method, postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterChoicePick"));
            }
            catch (Exception e) { errors.Add("ChoicePick: " + e.GetBaseException().Message); }
            try
            {
                var gen = asm.GetType("SabberStoneCore.Actions.Generic", true);
                Func<string, Delegate> del = name =>
                {
                    var prop = gen.GetProperty(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                    var field = gen.GetField(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                    return (prop != null ? prop.GetValue(null, null) : field != null ? field.GetValue(null) : null) as Delegate;
                };
                var hand = del("AddHandPhase");
                if (hand == null) errors.Add("Generic.AddHandPhase missing");
                else harmony.Patch(hand.Method, prefix: new HarmonyMethod(typeof(DuelsTreasureHooks), "BeforeHandPhase"), finalizer: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterHandPhase"));
                var add = AccessTools.Method(typeof(SabberStoneCore.Model.Zones.HandZone), "Add", new[] { typeof(IPlayable), typeof(int) });
                if (add == null) errors.Add("HandZone.Add missing"); else harmony.Patch(add, postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterHandAdd"));
                var destroyTask = asm.GetType("SabberStoneCore.Tasks.SimpleTasks.DestroyTask", true);
                harmony.Patch(AccessTools.Method(destroyTask, "Process"), prefix: new HarmonyMethod(typeof(DuelsTreasureHooks), "BeforeDestroyTask"), finalizer: new HarmonyMethod(typeof(DuelsTreasureHooks), "FinallyDestroyTask"));
                var transformTask = asm.GetType("SabberStoneCore.Tasks.SimpleTasks.TransformTask", true);
                harmony.Patch(AccessTools.Method(transformTask, "Process"), prefix: new HarmonyMethod(typeof(DuelsTreasureHooks), "BeforeTransformTask"), finalizer: new HarmonyMethod(typeof(DuelsTreasureHooks), "FinallyTransformTask"));
                harmony.Patch(AccessTools.Method(typeof(Minion), "Destroy"), prefix: new HarmonyMethod(typeof(DuelsTreasureHooks), "BeforeMinionDestroy"));
                var tb = del("TransformBlock");
                if (tb == null) errors.Add("Generic.TransformBlock missing"); else harmony.Patch(tb.Method, prefix: new HarmonyMethod(typeof(DuelsTreasureHooks), "BeforeTransformBlock"));
                var ce = del("ChangeEntityBlock");
                if (ce == null) errors.Add("Generic.ChangeEntityBlock missing"); else harmony.Patch(ce.Method, prefix: new HarmonyMethod(typeof(DuelsTreasureHooks), "BeforeChangeEntity"));
            }
            catch (Exception e) { errors.Add("0.26.4 hooks: " + e.GetBaseException().Message); }
            try
            {
                var gen = asm.GetType("SabberStoneCore.Actions.Generic", true);
                // ResolveHeroPower marks the Hero Power exhausted after each use (every Hero Power path goes through it)
                var resolveHp = AccessTools.Method(gen, "ResolveHeroPower");
                if (resolveHp == null) errors.Add("Generic.ResolveHeroPower missing"); else harmony.Patch(resolveHp, postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterHeroPowerBlock"));
                patch("SabberStoneCore.Actions.LocationRules", "Activate", "AfterLocationActivate", false);
                // the one-argument Process is a tiny wrapper (inlined by the runtime): patch the overload that does the work, and the
                // decisions API the client answers choices with
                var process = AccessTools.Method(typeof(Game), "Process", new[] { typeof(SabberStoneCore.Tasks.PlayerTasks.PlayerTask), typeof(bool) });
                if (process == null) errors.Add("Game.Process(task, bool) missing"); else harmony.Patch(process, postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterGameProcess"));
                var answer = typeof(Game).GetMethods().FirstOrDefault(m => m.Name == "TryAnswer" && m.GetParameters().Length == 2);
                if (answer == null) errors.Add("Game.TryAnswer missing"); else harmony.Patch(answer, postfix: new HarmonyMethod(typeof(DuelsTreasureHooks), "AfterGameProcess"));
                patch("SabberStoneCore.Actions.EitherSideRules", "Place", "AfterEitherSidePlace", false);
                patch("SabberStoneCore.Loader.ChooseOneOptions", "Resolve", "BeforeChooseOneResolve", true);
            }
            catch (Exception e) { errors.Add("0.28 hooks: " + e.GetBaseException().Message); }
            Install026Error = errors.Count == 0 ? null : string.Join("; ", errors.ToArray());
        }

        private static bool Owns(Controller c, ICollection<string> ids) { return c != null && ids.Count > 0 && Owned(c, ids).Any(); }

        private static void AfterQuestReward(SabberStoneCore.Model.Entities.Spell spell, QuestDefinition definition)
        {
            if (spell == null || OnQuestComplete.Count == 0) return;
            string reward = definition != null && definition.RewardKind == QuestRewardKind.CardToHand ? definition.RewardCardId : null;
            Fire(OnQuestComplete, spell.Controller, new KeyValuePair<IPlayable, string>(spell, reward));
        }

        private static void BeforeStabilize(Controller controller, out HashSet<int> __state)
        {
            __state = null;
            if (controller == null || OnShatterCombine.Count == 0) return;
            __state = new HashSet<int>(controller.HandZone.Select(x => x.Id));
        }

        private static void AfterStabilize(Controller controller, HashSet<int> __state)
        {
            if (__state == null || controller == null) return;
            foreach (var card in controller.HandZone.ToList())
                if (!__state.Contains(card.Id) && card.Card.Shatter != null && card.Card.Shatter.ParentId == card.Card.Id)
                    Fire(OnShatterCombine, controller, card);
        }

        // Azeroth's Integrity: a DRAWN Shatter card splits as usual, then its fragments are reassembled at once (retired, and the
        // combined card given by the engine's ShatterRules.GiveCombined). This is a combine, so OnShatterCombine handlers (World
        // Restoration) see it.
        private static void BeforeSplit(IPlayable parent, out int __state)
        {
            __state = -1;
            try { if (drawing > 0 && parent != null && Owns(parent.Controller, ShatterStaysWhole)) __state = IdIndex(parent.Game); }
            catch (Exception) { }
        }

        private static System.Reflection.MethodInfo retire;
        private static void AfterSplit(IPlayable parent, int __state)
        {
            if (__state < 0 || parent == null) return;
            try
            {
                var c = parent.Controller; var def = parent.Card.Shatter;
                if (c == null || def == null) return;
                var halves = c.HandZone.Where(x => x.Id >= __state && (x.Card.Id == def.FirstHalfId || x.Card.Id == def.SecondHalfId)).ToList();
                if (halves.Count == 0) return;
                if (retire == null) retire = AccessTools.Method(typeof(Game).Assembly.GetType("SabberStoneCore.Actions.ShatterRules"), "Retire");
                if (retire == null) return;
                foreach (var h in halves) retire.Invoke(null, new object[] { h });
                var combined = SabberStoneCore.Actions.ShatterRules.GiveCombined(c, def.ParentId, parent);
                if (combined != null && combined.Zone == c.HandZone) { ShatterReassembled++; Fire(OnShatterCombine, c, combined); }
            }
            catch (Exception e) { AssembleError = "reassemble: " + e.GetBaseException().Message; }
        }

        public static int ShatterReassembled;

        private static void AfterChoicePick()
        {
            if (afterPick != null && afterPick.Count != 0)
            {
                var run = afterPick.ToList(); afterPick.Clear();
                foreach (var a in run) { try { a(); } catch (Exception) { } }
            }
            if (handPhase == 0 && drawing == 0) FlushHand();
        }

        private static void BeforeDraw() { drawing++; }
        private static void AfterDraw() { if (drawing > 0) drawing--; if (drawing == 0 && handPhase == 0) FlushHand(); }

        // The Assembled card is created inside AssembleRules.Finish (Entity.FromCard + the hand phase; the hand entry itself may be
        // deferred past Finish) or an existing hand card is changed into it (stack.Number1). Event = every entity with Assembled
        // halves that Finish created (id above the highest id before it) or changed, for that player.
        private static System.Reflection.FieldInfo idIndex;
        /// <summary>The id the next new entity will get (Game._idIndex; Game.NextId would advance it).</summary>
        private static int IdIndex(Game g)
        {
            if (idIndex == null) idIndex = AccessTools.Field(typeof(Game), "_idIndex");
            return idIndex == null ? 0 : (int)idIndex.GetValue(g);
        }

        private static void BeforeAssembleFinish(Controller controller, out int __state)
        {
            AssembleFinishCalls++;
            __state = -1;
            try { if (controller != null && (OnAssemble.Count > 0 || PendingAssembleFor(controller))) __state = IdIndex(controller.Game); }
            catch (Exception e) { AssembleError = "before: " + e.GetBaseException().Message; }
        }

        private static void AfterAssembleFinish(Controller controller, SabberStoneCore.Model.TaskStack stack, int __state)
        {
            if (__state < 0 || controller == null) return;
            var game = controller.Game;
            try {
            var hits = new List<IPlayable>();
            for (int id = __state; id < IdIndex(game); id++)
            {
                IPlayable e;
                if (game.IdEntityDic.TryGetValue(id, out e) && e != null && e.Controller == controller && e[SabberStoneCore.Actions.AssembleRules.FirstHalf] != 0) hits.Add(e);
            }
            IPlayable changed;
            if (stack != null && stack.Number1 != 0 && game.IdEntityDic.TryGetValue(stack.Number1, out changed) && changed != null && changed[SabberStoneCore.Actions.AssembleRules.FirstHalf] != 0 && !hits.Contains(changed))
                hits.Add(changed);
            foreach (var e in hits) { AssembleSeen++; Fire(OnAssemble, controller, e); }
            if (hits.Count > 0 && pendingAssemble != null)
                foreach (var p in pendingAssemble.Where(x => x.Key == controller).ToList())
                {
                    pendingAssemble.Remove(p);
                    var built = hits[hits.Count - 1];
                    WhenInHand(controller, built, p.Value);
                }
            } catch (Exception e) { AssembleError = "after: " + e.GetBaseException().GetType().Name + " " + e.GetBaseException().Message + " " + e.GetBaseException().StackTrace; }
        }

        private static void AfterCopy(IPlayable __result, object[] __args)
        {
            try
            {
                if (__result == null || __args == null || __args.Length < 3) return;
                var controller = __args[0] as Controller; var source = __args[2] as IPlayable;
                if (controller == null || source == null || source.Controller == null || source.Controller == controller) return;
                __result.NativeTags[CopyOf] = source.Id;
            }
            catch (Exception) { }
        }

        private static System.Reflection.FieldInfo oldGodEffect;
        private static void AfterOldGodPower(object __instance, Game g, Controller c, IEntity s, IPlayable t, SabberStoneCore.Model.TaskStack stack)
        {
            if (oldGodRepeat || c == null || OldGodTwice.Count == 0) return;
            try
            {
                var owner = Owned(c, OldGodTwice).FirstOrDefault();
                if (owner == null) return;
                int turn = g.Turn;
                if (owner[GameTag.TAG_SCRIPT_DATA_NUM_2] == turn) return;   // the first Old God ability of the turn only
                owner[GameTag.TAG_SCRIPT_DATA_NUM_2] = turn;
                if (oldGodEffect == null) oldGodEffect = __instance.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                    .FirstOrDefault(f => typeof(Delegate).IsAssignableFrom(f.FieldType));
                var effect = oldGodEffect == null ? null : oldGodEffect.GetValue(__instance) as Delegate;
                if (effect == null) return;
                oldGodRepeat = true;
                try { effect.DynamicInvoke(g, c, s, t, stack); g.DeathProcessingAndAuraUpdate(); }
                finally { oldGodRepeat = false; }
            }
            catch (Exception) { }
        }

        private static void AfterImbue(Controller controller, IEntity source, int times)
        {
            if (OnImbue.Count == 0 || controller == null || depth > 0) return;
            depth++;
            try { foreach (var p in Owned(controller, OnImbue.Keys)) { try { OnImbue[p.Card.Id](controller, p, source); } catch (Exception) { } } }
            finally { depth--; }
        }

        private static void AfterPrepare(IPlayable source, int discount) { if (source != null) Fire(OnPrepare, source.Controller, source); }

        private static void AfterHerald(Controller controller, IEntity source, int __result)
        {
            if (__result <= 0 || controller == null) return;
            IPlayable soldier; if (!controller.Game.IdEntityDic.TryGetValue(__result, out soldier)) return;
            Fire(OnHeraldSoldier, controller, soldier);
        }

        private static void AfterOldGod(Controller owner, Minion source, bool __result) { if (__result) Fire(OnOldGodAbility, owner, source); }

        private static void AfterKindredMatch(IPlayable source, ref bool __result)
        {
            try
            {
                if (__result || source == null) return;
                if (source[SoloStoneMods.Duels.Content.CustomActiveTreasures.ForceKindred] != 0) { __result = true; return; }   // 0.28 Kindred Catalyst
                if (Owns(source.Controller, KindredAlways)) __result = true;
            }
            catch (Exception) { }
        }

        private static void AfterKindredClause(IPlayable source, ref int __result)
        {
            try { if (__result == 1 && source != null && Owns(source.Controller, KindredTwice)) __result = 2; } catch (Exception) { }
        }

        private static void AfterKindredDiscount(IPlayable source, int amount, ref int __result)
        {
            try { if (__result > 0 && __result == amount && source != null && Owns(source.Controller, KindredTwice)) __result = amount * 2; } catch (Exception) { }
        }

        /// <summary>Resolved passive entities of these ids the controller owns (its SETASIDE).</summary>
        public static IEnumerable<IPlayable> Owned(Controller c, ICollection<string> ids)
        {
            if (c == null || ids.Count == 0) return Enumerable.Empty<IPlayable>();
            return c.SetasideZone.Where(e => ids.Contains(e.Card.Id) && e[SabberStoneCore.Actions.StartOfGameRules.Pending] != 1).ToList();
        }

        /// <summary>0.27.2: the school Spell Damage this player's passives give spells of that school (the value AfterBonus adds).</summary>
        public static int SchoolBonus(Controller c, int school)
        {
            if (SchoolSpellDamage.Count == 0 || c == null || school == 0) return 0;
            int n = 0;
            foreach (var p in Owned(c, SchoolSpellDamage.Keys)) if (SchoolSpellDamage[p.Card.Id] == school) n++;
            return n;
        }

        private static void AfterBonus(IPlayable source, ref int __result)
        {
            try
            {
                if (SchoolSpellDamage.Count == 0 || !(source is Spell) || source.Controller == null) return;
                int school = source.Card[GameTag.SPELL_SCHOOL];
                if (school == 0) return;
                foreach (var p in Owned(source.Controller, SchoolSpellDamage.Keys))
                    if (SchoolSpellDamage[p.Card.Id] == school) __result += 1;
            }
            catch (Exception) { }
        }

        private static void Fire<T>(Dictionary<string, Action<Controller, IPlayable, T>> handlers, Controller c, T arg)
        {
            if (handlers.Count == 0 || c == null || depth > 0) return;
            depth++;
            try { foreach (var p in Owned(c, handlers.Keys)) { try { handlers[p.Card.Id](c, p, arg); } catch (Exception) { } } }
            finally { depth--; }
        }

        private static void AfterGain(Controller controller, int amount) { if (amount > 0) Fire(OnCorpseGain, controller, amount); }

        private static void AfterSpend(Controller controller, int amount, bool __result) { if (__result && amount > 0) Fire(OnCorpseSpend, controller, amount); }

        private static System.Reflection.FieldInfo discoverId;   // internal long Choice.HistoryDiscoverId
        private static long DiscoverId(Choice c)
        {
            if (discoverId == null) discoverId = AccessTools.Field(typeof(Choice), "HistoryDiscoverId");
            return discoverId == null ? 0 : Convert.ToInt64(discoverId.GetValue(c));
        }

        /// <summary>0.28 custom actives that react to a Discover pick (applied once the pick is in hand).</summary>
        private static void ActiveDiscoverReactions(Controller c, IPlayable source, IPlayable chosen)
        {
            var g = c.Game;
            if (source != null && source[SoloStoneMods.Duels.Content.CustomActiveTreasures.TrailMap] == g.Turn)
            {
                source[SoloStoneMods.Duels.Content.CustomActiveTreasures.TrailMap] = 0;   // the first Discover with it this turn only
                WhenInHand(c, chosen, card => SoloStoneMods.Duels.Content.CustomActiveTreasures.Discount(card, 2, false));
            }
            if (c[SoloStoneMods.Duels.Content.CustomActiveTreasures.EclipseGift] != 0 && chosen is Minion
                && c[SoloStoneMods.Duels.Content.CustomActiveTreasures.EclipseGiftTurn] != g.Turn)
            {
                c[SoloStoneMods.Duels.Content.CustomActiveTreasures.EclipseGiftTurn] = g.Turn;
                WhenInHand(c, chosen, card => { if (card is Minion) DarkGifts.Give(card, card); SoloStoneMods.Duels.Content.CustomActiveTreasures.Discount(card, 2, false); });
            }
        }

        // ---- 0.28 engine hooks of the custom actives --------------------------------------------------------------------------
        /// <summary>Eclipse of the Dream (Hero Power branch): the Hero Power can be used twice each turn.</summary>
        private static void AfterHeroPowerBlock(Controller __0)
        {
            try
            {
                var c = __0;
                if (c == null || c[SoloStoneMods.Duels.Content.CustomActiveTreasures.EclipsePower] == 0) return;
                if (c.HeroPowerActivationsThisTurn < 2 && c.Hero != null && c.Hero.HeroPower != null) c.Hero.HeroPower.IsExhausted = false;
            }
            catch (Exception) { }
        }

        /// <summary>Hidden City Awakened: after you use a Location (this game), Discover a card that costs (3) less.</summary>
        /// <summary>After every player action: a Hidden City discovery deferred during a decision runs now.</summary>
        [ThreadStatic] private static List<KeyValuePair<Game, Action>> afterAction;
        public static int AfterActionRuns, AfterActionQueued; public static string AfterActionError;
        /// <summary>Runs once the current player action (Game.Process) is over - e.g. a cost the engine would still recompute
        /// before the action ends (a combined Shatter card's cost is restabilized during the play).</summary>
        public static void AfterAction(Game g, Action act)
        {
            if (g == null || act == null) return;
            if (afterAction == null) afterAction = new List<KeyValuePair<Game, Action>>();
            afterAction.Add(new KeyValuePair<Game, Action>(g, act)); AfterActionQueued++;
        }

        private static void AfterGameProcess(Game __instance)
        {
            try
            {
                if (__instance == null) return;
                if (afterAction != null && afterAction.Count > 0)
                    foreach (var kv in afterAction.Where(x => x.Key == __instance).ToList())
                    {
                        afterAction.Remove(kv);
                        AfterActionRuns++;
                        try { kv.Value(); } catch (Exception e) { AfterActionError = e.GetBaseException().Message; }
                    }
                SoloStoneMods.Duels.Content.CustomActiveTreasures.SettleHiddenCity(__instance.Player1);
                SoloStoneMods.Duels.Content.CustomActiveTreasures.SettleHiddenCity(__instance.Player2);
            }
            catch (Exception) { }
        }

        [ThreadStatic] private static List<Game> lastGamesList;
        private static List<Game> lastGames { get { if (lastGamesList == null) lastGamesList = new List<Game>(); return lastGamesList; } }
        private static void AfterLocationActivate(Controller controller, IPlayable actor, bool __result)
        {
            try
            {
                if (!__result || controller == null) return;
                if (!lastGames.Contains(controller.Game)) { lastGames.Add(controller.Game); if (lastGames.Count > 4) lastGames.RemoveAt(0); }
                SoloStoneMods.Duels.Content.CustomActiveTreasures.AfterLocationUsed(controller, actor);
            }
            catch (Exception) { }
        }

        /// <summary>Borrowed Uniform: the Discovered Disguised minion placed on the opponent's side this turn draws 2.</summary>
        private static void AfterEitherSidePlace(Controller player, Minion minion, int branch)
        {
            try
            {
                if (branch != 2 || minion == null || player == null) return;
                var tag = SoloStoneMods.Duels.Content.CustomActiveTreasures.UniformTurn;
                if (minion[tag] == 0 || minion[tag] != player.Game.Turn) return;
                minion[tag] = 0;
                SabberStoneCore.Actions.Generic.Draw(player); SabberStoneCore.Actions.Generic.Draw(player);
            }
            catch (Exception) { }
        }

        /// <summary>Eclipse of the Dream's Choose One options (the engine's default would look for host+"a"/"b").</summary>
        private static bool BeforeChooseOneResolve(SabberStoneCore.Model.Card parent, ref SabberStoneCore.Model.Card[] __result)
        {
            try
            {
                var host = SoloStoneMods.Duels.Content.CustomActiveTreasures.EclipseHost;
                var opts = SoloStoneMods.Duels.Content.CustomActiveTreasures.EclipseOptions;
                if (parent == null || host == null || parent.Id != host || opts.Count < 2) return true;
                __result = new[] { Cards.FromId(opts[0][0]), Cards.FromId(opts[1][0]) };
                return false;
            }
            catch (Exception) { return true; }
        }

        private static void BeforeDiscoverRecord(Choice choice, int selected)
        {
            try
            {
                if (choice == null || choice.Controller == null) return;
                IPlayable chosen; choice.Controller.Game.IdEntityDic.TryGetValue(selected, out chosen);
                if (chosen == null) return;
                IPlayable source; Action<Controller, IPlayable, IPlayable> h;
                choice.Controller.Game.IdEntityDic.TryGetValue(choice.SourceId, out source);
                // Dredge uses the same pick record; its source card has the Dredge keyword (client text) - not a Discover
                bool dredge = source != null && (source.Card.Text ?? "").IndexOf("Dredge", StringComparison.Ordinal) >= 0
                    && (source.Card.Text ?? "").IndexOf("Discover", StringComparison.Ordinal) < 0;
                if (dredge) { Fire(OnDredge, choice.Controller, chosen); return; }
                if (DiscoverId(choice) == 0) return;   // 0: another kind of choice, not a Discover
                Fire(OnDiscover, choice.Controller, chosen);
                ActiveDiscoverReactions(choice.Controller, source, chosen);
                if (OnDiscoverOptions.Count > 0 && depth == 0)
                {
                    var options = new List<IPlayable>();
                    foreach (var id in choice.Choices) { IPlayable o; if (id != selected && choice.Controller.Game.IdEntityDic.TryGetValue(id, out o)) options.Add(o); }
                    Fire(OnDiscoverOptions, choice.Controller, new KeyValuePair<IPlayable, List<IPlayable>>(chosen, options));
                }
                if (source != null && OnDiscoverAny.TryGetValue(source.Card.Id, out h))
                { try { h(choice.Controller, source, chosen); } catch (Exception) { } }
            }
            catch (Exception) { }
        }
    }
}
