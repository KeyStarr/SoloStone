using System;
using Type = System.Type;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SoloStone.MarchLichKing
{
    internal static class Hooks
    {
        private static readonly ConstructorInfo CostQuoteConstructor = typeof(CostQuote).GetConstructor(Expansion.Any, null,
            new[] { typeof(int), typeof(int), typeof(int), typeof(CostPaymentKind), typeof(long[]) }, null);
        private static readonly PropertyInfo CostQuoteRules = typeof(CostQuote).GetProperty("Rules", Expansion.Any);
        private static readonly FieldInfo CostQuoteRulesField = typeof(CostQuote).GetField("Rules", Expansion.Any);

        internal static void Install(Expansion owner)
        {
            var patcher = owner.Harmony;
            TrackRecipes(owner);
            Mechanics.RegisterPeddler();

            Patch(patcher, Generic.AddHandPhase.Method, after: "AfterHand");
            Patch(patcher, AccessTools.Method(typeof(Generic), "ChangeEntity"), after: "AfterChange");
            Patch(patcher, Generic.DiscardBlock.Method, after: "AfterDiscard");
            Patch(patcher, Generic.SummonBlock.Method, after: "AfterSummon");
            Patch(patcher, Generic.CastSpell.Method, before: "BeforeCast");
            Patch(patcher, Generic.PlaySpell.Method, before: "BeforeCast");
            Patch(patcher, AccessTools.Method(typeof(Controller), "Options", new[] { typeof(bool) }), after: "AfterOptions");
            Patch(patcher, AccessTools.Method(typeof(Generic), "FinishCardPlay"), after: "AfterCard");
            Patch(patcher, Generic.PlayCardBlock.Method, before: "BeforeRemoveHand");
            Patch(patcher, AccessTools.Method(typeof(CorpseRules), "RecordDeath"), after: "AfterDeath");
            Patch(patcher, AccessTools.Method(typeof(DeathrattleRules), "Repeats"), after: "RattleRepeats");
            Patch(patcher, AccessTools.Method(typeof(Game), "MainStart"), after: "StartTurn");
            // Game.MainEnd itself returns only after the next player's turn has begun (the step machine is nested); this is its last
            // step inside the ending turn, after the end-of-turn triggers.
            Patch(patcher, AccessTools.Method(typeof(AuraSpellRules), "ExpireEnd"), after: "EndTurn");
            Patch(patcher, AccessTools.Method(typeof(PayloadRules), "CaptureDeaths"), after: "BeforeDeaths");
            Patch(patcher, AccessTools.Method(typeof(Game), "Process", new[] { typeof(PlayerTask) }), after: "AfterAction");
            Patch(patcher, AccessTools.Method(typeof(Game), "TryAnswer"), after: "AfterAnswer");
            Patch(patcher, AccessTools.Method(typeof(CostRules), "AdjustCost"), after: "AdjustCost");
            Patch(patcher, AccessTools.Method(typeof(CostRules), "Quote"), after: "HealthQuote");
            Patch(patcher, AccessTools.Method(typeof(CostRules), "CommitPayment"), after: "AfterPayment");
            Patch(patcher, AccessTools.Method(typeof(Character), "TakeDamage"), before: "BeforeDamage");
            Patch(patcher, AccessTools.Method(typeof(Playable), "IsValidPlayTarget"), after: "AfterTargetCheck");

            var match = AccessTools.TypeByName("NativeMatch");
            if (match != null)
            {
                var privateTag = AccessTools.Method(match, "IsDecisionInternalTag");
                if (privateTag != null) Patch(patcher, privateTag, after: "NativePrivateTag");
            }

            var startRules = typeof(StartOfGameRules).GetField("Definitions", Expansion.Any);
            if (startRules != null)
            {
                var definitions = startRules.GetValue(null) as IDictionary;
                if (definitions != null) owner.Undo(() => definitions.Remove(owner.Definition("RLK_214").AssetId));
            }
        }

        private static void TrackRecipes(Expansion owner)
        {
            var type = typeof(Game).Assembly.GetTypes().First(t => t.Name == "EffectFrameRecipes");
            var field = type.GetField("Recipes", Expansion.Any);
            object recipes = field.GetValue(null);
            var keyType = recipes.GetType().GetGenericArguments()[1];
            var remove = recipes.GetType().GetMethod("TryRemove", new[] { typeof(string), keyType.MakeByRefType() });
            owner.Undo(() =>
            {
                var keys = (IEnumerable)recipes.GetType().GetProperty("Keys").GetValue(recipes, null);
                foreach (string key in keys.Cast<string>().Where(k => k.StartsWith("march-lich-king/", StringComparison.Ordinal)).ToArray())
                    remove.Invoke(recipes, new object[] { key, null });
            });
        }

        internal static void Patch(Harmony patcher, MethodInfo method, string before = null, string after = null, Type container = null)
        {
            if (method == null) throw new MissingMethodException(before ?? after);
            container = container ?? typeof(Hooks);
            patcher.Patch(method, before == null ? null : new HarmonyMethod(container, before),
                after == null ? null : new HarmonyMethod(container, after));
        }

        private static void AfterHand(IPlayable __1, bool __result)
        {
            if (__result) Mechanics.HandEntry(__1);
        }

        private static void AfterChange(IPlayable __result) { Mechanics.Changed(__result); }

        // A block of the discarded card's own: the client finishes the discard before it starts the new step, and the Walking Dead's
        // CardDef names the spawn that puts its body on the battlefield instead of carrying on from the discard.
        private static void AfterDiscard(Controller __0, IPlayable __1, bool __result)
        {
            if (!__result || __1 == null || __0.Game.State == State.COMPLETE) return;
            var game = __0.Game;
            if (__1.Card.Id == "RLK_532" && __1.Zone == __0.GraveyardZone && !__0.BoardZone.IsFull)
                Visuals.Block(game, __1, () => Visuals.SubSpell(game, __1, Visuals.FromGround, new[] { __1 }, () =>
                    Generic.SummonBlock(game, (Minion)__0.GraveyardZone.Remove(__1), -1, __0.Hero)));
            else if (__1.Card.Id == "RLK_534") Visuals.Block(game, __1, () => Mechanics.SoulBarrage(__1));
        }

        private static void AfterSummon(Minion __1) { Mechanics.ApplyDragonBlessing(__1); }

        private static void AfterDeath(Minion __0) { Mechanics.DeathInPlay(__0); }

        private static void RattleRepeats(IEntity __1, ref int __result)
        {
            var troll = __1 as Minion;
            if (troll != null && troll.Card.Id == "RLK_912" && !troll.IsSilenced) __result *= 2;
        }

        private static void BeforeRemoveHand(IPlayable __1)
        {
            if (__1.Zone != __1.Controller.HandZone) return;
            if (__1.Card.Id == "RLK_816t3") __1[Mechanics.VisionFromHand] = 1;
            int haunted = Mechanics.CountEnchants(__1, "RLK_822e2");
            if (haunted > 0) __1[Mechanics.PendingHaunt] = haunted;
            if (__1[Mechanics.HauntShown] != 0)
            {
                __1[Mechanics.HauntShown] = 0;
                __1[(GameTag)401] = 0;
            }
        }

        private static void BeforeCast(Controller __0, Spell __2, ref ICharacter __3)
        {
            if (__2 == null || !(__3 is Minion)) return;
            ICharacter target = __3;
            var redirect = Effects.Board(__0.Opponent).FirstOrDefault(m => m.Card.Id == "RLK_677" && !m.IsSilenced && m != target);
            if (redirect != null)
            {
                __3 = redirect;
                __2.CardTarget = redirect.Id;
            }
        }

        private static void AfterTargetCheck(Playable __instance, ICharacter __0, ref bool __result)
        {
            if (__result && __instance is Spell && __0 is Hero && __instance.Controller[Mechanics.ArcanistUntil] == __instance.Game.Turn + 1)
                __result = false;
        }

        private static void AfterOptions(Controller __instance, List<PlayerTask> __result)
        {
            if (__instance[Mechanics.ArcanistUntil] == __instance.Game.Turn + 1)
                __result.RemoveAll(option => option is PlayCardTask && option.Source is Spell && option.Target is Hero);
        }

        private static void BeforeDamage(Character __instance, ref int __1)
        {
            var game = __instance.Game;
            if (__1 <= 0 || !(__instance is Minion) || game.CurrentPlayer == __instance.Controller) return;
            foreach (var minion in Effects.Board(game.CurrentPlayer))
                if (minion.Card.Id == "RLK_952" && !minion.IsSilenced) __1 = (int)Math.Min(int.MaxValue, 2L * __1);
        }

        private static void AfterCard(Controller __0, IPlayable __1)
        {
            var owner = __0;
            var card = __1;
            var game = owner.Game;
            if (game.State == State.COMPLETE || card == null) return;

            int haunted = card[Mechanics.PendingHaunt];
            if (haunted > 0)
            {
                card[Mechanics.PendingHaunt] = 0;
                Mechanics.ClearEnchants(card, "RLK_822e2");
                Visuals.Block(game, card, () => Effects.Summon(owner, "RLK_822t", card, haunted));
            }

            var minion = card as Minion;
            if (Effects.Live(minion))
            {
                Mechanics.ApplyDragonBlessing(minion);
                if (Mechanics.CountEnchants(owner.Hero, "RLK_823e") > 0 && Effects.Is(minion.Card, Race.UNDEAD)) Effects.Reborn(minion);
                foreach (var rancher in Effects.Board(owner).Where(m => m.Card.Id == "RLK_970" && !m.IsSilenced && m != minion))
                    Effects.Attach(rancher, minion, "RLK_970e");

            }

            Training.Played(owner, card);

            if (card.Card[GameTag.OUTCAST] != 0)
                foreach (var exile in Effects.Board(owner).Where(m => m.Card.Id == "RLK_210" && !m.IsSilenced && m != card))
                    Effects.Give(owner, Effects.Pick(game, Effects.Pool(owner, d => d[GameTag.OUTCAST] != 0, exile)), exile);

            if (card is Spell && game.HistoryFacts.Query.Casts().Any(f => f.EntityId == card.Id && f.Turn == game.Turn &&
                    f.CasterKind == HistoryCastKind.Player && f.Outcome == HistoryCastOutcome.Completed))
                SpellFinished(owner, card);

            if (game.State == State.RUNNING && game.DeadMinions.Count > 0) game.DeathProcessingAndAuraUpdate();
        }

        private static void SpellFinished(Controller owner, IPlayable spell)
        {
            var game = owner.Game;
            foreach (var mirror in owner.HandZone.Where(p => p != spell && p[Mechanics.Mirror] != 0).ToArray())
            {
                var replacement = Generic.ChangeEntityBlock(owner, mirror, spell.Card, true);
                replacement[Mechanics.Mirror] = 1;
                Effects.Attach(spell, replacement, "RLK_567e2");
            }

            foreach (var trainee in Effects.Board(owner).Where(p => p.Card.Id == "NX2_002" && !p.IsSilenced))
                Effects.DealTo(trainee, Effects.Board(owner.Opponent), 1);

            if (Effects.School(spell.Card, Effects.Fire))
            {
                foreach (var champion in Effects.Board(owner).Where(p => p.Card.Id == "RLK_609" && !p.IsSilenced))
                {
                    Effects.DealTo(champion, Effects.Board(owner).Concat(Effects.Board(owner.Opponent)), 1);
                    if (game.State == State.RUNNING && game.DeadMinions.Count > 0) game.DeathProcessingAndAuraUpdate();
                }

                foreach (var egg in owner.BoardZone.Where(m => m.IsDormant && (m.Card.Id == "RLK_604t" || m.Card.Id == "RLK_604t2")).ToArray())
                {
                    string next = egg.Card.Id == "RLK_604t" ? "RLK_604a" : "RLK_604b";
                    egg[GameTag.DORMANT] = 0;
                    var awakened = Generic.ChangeEntityBlock(owner, egg, Cards.FromId(next), true) as Minion;
                    if (awakened != null) Effects.Rush(awakened);
                }
            }


            if (!Effects.School(spell.Card, Effects.Arcane) || owner[Mechanics.ReplayDepth] != 0) return;

            var vexallus = Effects.Board(owner).FirstOrDefault(m => m.Card.Id == "RLK_541" && !m.IsSilenced);
            if (vexallus == null) return;
            IPlayable entity;
            game.IdEntityDic.TryGetValue(spell.CardTarget, out entity);
            owner[Mechanics.ReplayDepth] = 1;
            try
            {
                var target = entity as ICharacter;
                Effects.Cast(owner, spell.Card, vexallus, target != null && !target.IsDead ? target : null);
            }
            finally { owner[Mechanics.ReplayDepth] = 0; }
        }

        private static void StartTurn(Game __instance)
        {
            if (__instance.State != State.RUNNING) return;
            Mechanics.ReturnFromFuture(__instance);
            Bonelord.StartTurn(__instance.CurrentPlayer);
            __instance.DeathProcessingAndAuraUpdate();
            PublishHand(__instance);
            Mechanics.PendingPeddler(__instance);
        }

        private static void BeforeDeaths(Game __0) { Devourer.Capture(__0); }

        private static void EndTurn(Game __0)
        {
            if (__0.State != State.RUNNING) return;
            var owner = __0.CurrentPlayer;
            Bonelord.EndTurn(owner);
            Mechanics.ClearEnchants(owner.Hero, "RLK_218e3");
            Mechanics.ClearEnchants(owner.Hero, "RLK_823e");
            if (owner[Mechanics.DragonExpiry] > 0 && --owner[Mechanics.DragonExpiry] == 0)
                owner[Mechanics.DragonSource] = 0;
            Devourer.Forget(__0);
        }

        private static void AfterAction(Game __instance)
        {
            PublishHand(__instance);
            Training.Continue(__instance);
            Mechanics.PendingPeddler(__instance);
        }

        private static void AfterAnswer(Game __instance, bool __result)
        {
            if (__result) AfterAction(__instance);
        }

        private static void PublishHand(Game game)
        {
            if (game.State != State.RUNNING) return;
            foreach (var owner in new[] { game.Player1, game.Player2 })
                foreach (var card in owner.HandZone.ToArray()) Mechanics.SyncHaunt(card);
        }

        private static void AdjustCost(Playable __0, ref int __result)
        {
            var owner = __0.Controller;
            if (__0.Zone != owner.HandZone) return;
            int turn = owner.Game.Turn;
            if (__0.Card.Id == "RLK_651") __result -= owner.Hero.Armor;
            if ((__result & 1) == (turn & 1))
                __result -= 2 * Effects.Board(owner).Count(m => m.Card.Id == "NX2_033" && !m.IsSilenced);
            if (__0.Card[GameTag.OUTCAST] != 0) __result -= Mechanics.CountEnchants(owner.Hero, "RLK_207e");
            if (Scripts.IsPotion(__0.Card) && Mechanics.CountEnchants(owner.Hero, "RLK_570e4") > 0) __result = 0;
            __result = Math.Max(0, __result);
        }

        private static void HealthQuote(Controller __0, IPlayable __1, ref CostQuote __result)
        {
            if (__1.Zone != __0.HandZone || __1.Card.Type != CardType.MINION || !CardClassRules.IsAllowedInDeck(__1.Card, CardClass.PALADIN) ||
                __1.Card.Class == CardClass.NEUTRAL || __0[Mechanics.PaladinHealthTurn] != __0.Game.Turn + 1) return;
            object rules = CostQuoteRules == null ? CostQuoteRulesField.GetValue(__result) : CostQuoteRules.GetValue(__result, null);
            __result = (CostQuote)CostQuoteConstructor.Invoke(new[] { (object)__1.Id, __0.Id, __result.Amount, CostPaymentKind.Health, rules });
        }

        private static void AfterPayment(Controller __0, IPlayable __1, CostQuote __2, bool __result)
        {
            if (!__result || __1.Zone != __0.HandZone) return;
            var owner = __0;
            var item = __1;
            int turn = owner.Game.Turn + 1;
            if (item.Card[GameTag.OUTCAST] != 0) Mechanics.ClearEnchants(owner.Hero, "RLK_207e");
            if (Scripts.IsPotion(item.Card)) Mechanics.ClearEnchants(owner.Hero, "RLK_570e4");
            if (item.Card.Type != CardType.MINION) return;
            if (owner[Mechanics.PaladinHealthTurn] == turn && item.Card.Class != CardClass.NEUTRAL &&
                CardClassRules.IsAllowedInDeck(item.Card, CardClass.PALADIN))
            {
                owner[Mechanics.PaladinHealthTurn] = 0;
                Mechanics.ClearEnchants(owner.Hero, "RLK_927e");
            }
            if (owner[Mechanics.ArmorTurn] != turn || owner[Mechanics.ArmorUses] <= 0) return;
            owner[Mechanics.ArmorUses]--;
            if (owner[Mechanics.ArmorUses] > 0) Mechanics.AttachArmorPayment(owner, item);
        }

        private static void NativePrivateTag(GameTag __0, ref bool __result)
        {
            if (Mechanics.IsPrivateTag(__0)) __result = true;
        }
    }
}
