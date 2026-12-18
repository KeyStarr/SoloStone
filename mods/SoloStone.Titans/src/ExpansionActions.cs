using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SoloStone.Titans
{
    internal static class ExpansionActions
    {
        internal static readonly GameTag ForgedCount = (GameTag)33700;
        private static readonly MethodInfo GameDecision = AccessTools.PropertyGetter(typeof(Game), "OptionsDecisionId");

        internal static void Install(Harmony harmony)
        {
            Post(harmony, AccessTools.Method(typeof(Controller), "Options", new[] { typeof(bool) }), "Options");
            Post(harmony, AccessTools.Method(typeof(PowerOptionsBuilder), "AllOptions"), "PowerOptions");
            Post(harmony, AccessTools.PropertyGetter(typeof(Minion), "CanAttack"), "CanAttack");
            CardRules.Patch(harmony, AccessTools.Method(typeof(MinionAttackTask), "Process"), "NormalAttack",
                handlers: typeof(ExpansionActions));
            CardRules.Install(harmony);
            MagneticRules.Install(harmony);
            TitanAbilities.Patch(harmony);
            Anomalies.Patch(harmony);
            Ignis.Patch(harmony);

            var client = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(assembly => assembly.GetName().Name == "SoloStone.Plugin");
            if (client == null) return;
            var match = client.GetType("NativeMatch", true);
            var resolve = AccessTools.Method(match, "ResolveTask", new[] { typeof(PowerAllOptions), typeof(int), typeof(int), typeof(int), typeof(int) });
            if (resolve == null) throw new MissingMethodException(match.FullName, "ResolveTask");
            harmony.Patch(resolve, prefix: new HarmonyMethod(typeof(ExpansionActions), "Resolve"),
                finalizer: new HarmonyMethod(typeof(ExpansionActions), "ResolveDone"));
            // Cho'gall's Start of Game: no reveal effect (index past his two trigger effects), then his own first one.
            var slots = AccessTools.Field(match, "StartOfGameEffectSlots");
            var known = slots == null ? null : slots.GetValue(null) as System.Collections.IDictionary;
            if (known != null && !known.Contains("YOG_530"))
                known.Add("YOG_530", Activator.CreateInstance(known.GetType().GetGenericArguments()[1], 2, 0));
            var power = AccessTools.Method(match, "AppendSpellPowerSummary");
            if (power != null)
                harmony.Patch(power, prefix: new HarmonyMethod(typeof(CardRules), "SummaryBegins"),
                    finalizer: new HarmonyMethod(typeof(CardRules), "SummaryEnds"));
            Post(harmony, AccessTools.Method(match, "IsDecisionInternalTag"), "PrivateTag");
        }

        private static void Post(Harmony harmony, MethodInfo original, string name)
        {
            if (original == null) throw new MissingMethodException("TITANS engine binding: " + name);
            harmony.Patch(original, postfix: new HarmonyMethod(typeof(ExpansionActions), name));
        }

        private static void Options(Controller __instance, List<PlayerTask> __result)
        {
            if (!__result.Any(option => option is EndTurnTask)) return;
            __result.RemoveAll(option => option is MinionAttackTask && TitanAbilities.BlocksAttack(option.Source as Minion));
            foreach (var card in __instance.HandZone)
                if (ForgeTask.Eligible(__instance, card)) __result.Add(new ForgeTask(__instance, card));
            foreach (var minion in Engine.Board(__instance))
                __result.AddRange(TitanAbilities.Options(__instance, minion));
        }

        private static void PowerOptions(PowerAllOptions __result)
        {
            foreach (var forge in __result.PlayerTaskList.OfType<ForgeTask>())
            {
                __result.PowerOptionList.Add(new PowerOption { OptionType = OptionType.POWER,
                    MainOption = new PowerSubOption { EntityId = forge.Source.Id, PowerKeyword = (int)Expansion.Forge,
                        Targets = new List<int>() } });
            }
            foreach (var group in __result.PlayerTaskList.OfType<TitanTask>().GroupBy(task => task.Source.Id))
            {
                var option = new PowerOption { OptionType = OptionType.POWER,
                    MainOption = new PowerSubOption { EntityId = group.Key } };
                foreach (var ability in group.GroupBy(task => task.Ability))
                {
                    var actor = TitanAbilities.FindActor((Minion)ability.First().Source, ability.Key);
                    if (actor == null) continue;
                    option.SubOptions.Add(new PowerSubOption { EntityId = actor.Id,
                        Targets = ability.Where(task => task.ActionTarget != null).Select(task => task.ActionTarget.Id).ToList() });
                }
                if (option.SubOptions.Count > 0) __result.PowerOptionList.Add(option);
            }
        }

        /// <summary>
        /// NativeMatch matches a clicked play option against every task of that card except Trade and Prepare, so a Forge task
        /// of the same card made the click ambiguous. Forge tasks are taken out of the list while another option resolves.
        /// </summary>
        private static bool HideForges(PowerAllOptions options, out List<PlayerTask> hidden)
        {
            hidden = options.PlayerTaskList.Where(task => task is ForgeTask).ToList();
            foreach (var forge in hidden) options.PlayerTaskList.Remove(forge);
            return true;
        }

        private static void ResolveDone(PowerAllOptions __0, List<PlayerTask> __state)
        {
            if (__0 != null && __state != null) __0.PlayerTaskList.AddRange(__state);
        }

        private static bool Resolve(PowerAllOptions __0, int __1, int __2, int __3, int __4, ref PlayerTask __result, out List<PlayerTask> __state)
        {
            __state = null;
            if (__1 < 0 || __1 >= __0.PowerOptionList.Count) return true;
            var option = __0.PowerOptionList[__1];
            var main = option.MainOption;
            if (main == null) return true;
            if (main.PowerKeyword == (int)Expansion.Forge)
            {
                if (__2 != 0 || __3 != -1 || __4 != 0) throw new ArgumentException("Invalid Forge option.");
                __result = __0.PlayerTaskList.OfType<ForgeTask>().Single(task => task.Source.Id == main.EntityId && task.Valid());
                return false;
            }
            var actions = __0.PlayerTaskList.OfType<TitanTask>().Where(task => task.Source.Id == main.EntityId).ToArray();
            if (actions.Length == 0) return HideForges(__0, out __state);
            if (__3 < 0 || __3 >= option.SubOptions.Count || __4 != 0) throw new ArgumentException("Invalid Titan option.");
            int chosen = option.SubOptions[__3].EntityId;
            __result = actions.Single(task =>
            {
                var actor = TitanAbilities.FindActor((Minion)task.Source, task.Ability);
                return actor != null && actor.Id == chosen && (task.ActionTarget == null ? 0 : task.ActionTarget.Id) == __2 && task.Valid();
            });
            return false;
        }

        private static void CanAttack(Minion __instance, ref bool __result)
        {
            if (__result && TitanAbilities.BlocksAttack(__instance)) __result = false;
        }

        private static bool NormalAttack(MinionAttackTask __instance, ref bool __result)
        {
            if (!TitanAbilities.BlocksAttack(__instance.Source as Minion)) return true;
            __result = false;
            return false;
        }

        private static void PrivateTag(GameTag tag, ref bool __result)
        {
            if ((int)tag >= 33700 && (int)tag < 33800) __result = true;
        }

        internal static long Decision(Game game)
        {
            return (long)GameDecision.Invoke(game, null);
        }
    }

    internal sealed class ForgeTask : PlayerTask
    {
        private readonly Card expectedCard;
        private readonly long decision;

        internal ForgeTask(Controller owner, IPlayable card)
        {
            PlayerTaskType = (PlayerTaskType)11;
            Controller = owner;
            Game = owner.Game;
            Source = card;
            expectedCard = card.Card;
            decision = ExpansionActions.Decision(Game);
        }

        internal static Card ForgedForm(Card card)
        {
            if (card.Id == "TTN_457") return Cards.FromId("TTN_457t");
            int id = card[Expansion.ForgesInto];
            return id > 0 ? Cards.FromAssetId(id) : null;
        }

        internal static bool Eligible(Controller owner, IPlayable source)
        {
            if (source == null || source.Controller != owner || source.Zone != owner.HandZone || owner.RemainingMana < 2 ||
                owner.Game.CurrentPlayer != owner || owner.Game.Step != Step.MAIN_ACTION || owner.Choice != null ||
                owner.Opponent.Choice != null || owner.Game.Resolution.HasSuspendedEffect || source[Expansion.Forge] == 0 ||
                !source.Card.Implemented) return false;
            var form = ForgedForm(source.Card);
            return form != null && form.Implemented;
        }

        internal bool Valid()
        {
            return ReferenceEquals(Source.Card, expectedCard) && decision == ExpansionActions.Decision(Game) && Eligible(Controller, Source);
        }

        public override bool Process()
        {
            // Game.Process allocates the next decision ID before calling Process().
            if (!ReferenceEquals(Source.Card, expectedCard) || !Eligible(Controller, Source)) return false;
            var form = ForgedForm(Source.Card);
            bool giant = Source.Card.Id == "TTN_724" || Source.Card.Id == "TTN_724t";
            int temporary = Math.Min(2, Controller.TemporaryMana);
            if (Game.History)
                Game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER, Source.Id, "", -1, 0));
            Controller.TemporaryMana -= temporary;
            Controller.UsedMana += 2 - temporary;
            Controller.TotalManaSpentThisGame += 2;
            Controller[ExpansionActions.ForgedCount]++;
            Engine.ReplaceHandIdentity(Source, form);
            if (giant) Engine.Cost(Source, -2);
            foreach (var maker in Engine.Board(Controller).Where(m => !m.IsSilenced && m.Card.Id == "TTN_729"))
            {
                if (Controller.HandZone.IsFull) break;
                Engine.CopyToHand(Controller, maker, Source);
            }
            if (Game.History) Game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd());
            return true;
        }

        public override string FullPrint() { return "Forge " + Source.Card.Id; }
    }

    internal static class Plagues
    {
        internal const GameTag ShuffledCount = (GameTag)33701;
        internal const GameTag Unending = (GameTag)33702;
        private const int FirstPending = 33703;
        internal static readonly string[] Ids = { "TTN_450t", "TTN_450t2", "TTN_450t3" };

        internal static bool IsPlague(string id) { return Array.IndexOf(Ids, id) >= 0; }

        internal static void Install(Expansion sets)
        {
            // Helya's play effect (TTNFX_Helya_SpawnToDeck_Super) is a deck-spawn spell: it shows the Plagues of her POWER block.
            Visuals.PlayEffectSpawnsToDeck(sets, "TTN_850");
        }

        internal static void Shuffle(Controller owner, IPlayable source, int count)
        {
            for (int i = 0; i < count; i++) ShuffleOne(owner, source, Ids[Engine.Next(owner.Game, Ids.Length)]);
        }

        internal static void ShuffleOne(Controller owner, IPlayable source, string id)
        {
            var opponent = owner.Opponent;
            // Plagues are public: the flight shows their faces instead of a card back.
            var plague = Engine.Create(opponent, Cards.FromId(id));
            if (!Generic.ShuffleIntoDeck(opponent, source, plague, true)) return;
            Visuals.RevealFlight(plague);
            owner[ShuffledCount]++;
        }

        internal static void Resolve(Controller drawer, IPlayable plague, int kind)
        {
            Engine.Damage(plague, drawer.Hero, 2);
            if (kind == 0) Engine.Heal(plague, drawer.Opponent.Hero, 2);
            if (kind == 1) Engine.Summon(drawer.Opponent, "RLK_070t", plague);
            if (kind == 2) drawer[(GameTag)33706]++;
            if (drawer[Unending] > 0) drawer[(GameTag)(FirstPending + kind)]++;
        }

        /// <summary>Unending Plagues (Helya) return to the deck; her own deck-spawn effect shows them.</summary>
        internal static void Flush(Controller drawer, IPlayable source = null)
        {
            if (drawer.Choice != null) return;
            Visuals.Shuffles(drawer.Game, Visuals.HelyaSpawnToDeck, () =>
            {
                for (int i = 0; i < Ids.Length; i++)
                {
                    var tag = (GameTag)(FirstPending + i);
                    int count = drawer[tag];
                    if (count == 0) continue;
                    drawer[tag] = 0;
                    for (int n = 0; n < count; n++)
                        Visuals.RevealFlight(drawer.DeckZone.AddGenerated(Cards.FromId(Ids[i]), source ?? drawer.Opponent.Hero, -1, true, true));
                }
            });
        }
    }
}
