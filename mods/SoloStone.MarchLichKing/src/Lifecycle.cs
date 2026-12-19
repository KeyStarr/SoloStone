using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.MarchLichKing
{
    /// <summary>
    /// Bonelord Frostwhisper: three complete turns of the owner follow the Deathrattle, each announced by the client's own
    /// "3/2/1 turns left" start-of-turn effect, and the hero dies at the end of the third. Turns are counted as turns taken, so an
    /// extra turn counts. A second Deathrattle adds nothing: the first deadline is the earlier one and the discount is one card.
    /// </summary>
    internal static class Bonelord
    {
        internal static void Grant(Controller owner, IPlayable source)
        {
            if (owner[Mechanics.BonelordDeathTurn] != 0) return;
            var game = owner.Game;
            // Last turn the owner gets.
            owner[Mechanics.BonelordDeathTurn] = game.HistoryFacts.Query.TurnsTaken(owner.Id) + 3;
            Visuals.SubSpell(game, source, Visuals.LichMissile, new[] { owner.Hero }, () =>
            {
                var counter = Effects.Attach(source, owner.Hero, "RLK_591e", 3);
                if (counter != null && counter[GameTag.TAG_SCRIPT_DATA_NUM_1] != 3) counter[GameTag.TAG_SCRIPT_DATA_NUM_1] = 3;
            });
            Visuals.SubSpell(game, owner.Hero, Visuals.LichThreeLeft, new[] { owner.Hero }, null);
            if (owner == game.CurrentPlayer && owner.NumCardsPlayedThisTurn == 0) Discount(owner);
        }

        private static void Discount(Controller owner)
        {
            CostRules.AddNextCardRule(owner, setCost: 0, expiryTurn: owner.Game.Turn);
        }

        internal static int TurnsLeft(Controller owner)
        {
            return owner[Mechanics.BonelordDeathTurn] == 0 ? 0
                : owner[Mechanics.BonelordDeathTurn] - owner.Game.HistoryFacts.Query.TurnsTaken(owner.Id) + 1;
        }

        internal static void StartTurn(Controller owner)
        {
            if (owner[Mechanics.BonelordDeathTurn] == 0) return;
            int left = TurnsLeft(owner);
            if (left <= 0) { Die(owner); return; }      // a skipped end of turn
            Enchantment counter = Counter(owner);
            Visuals.Block(owner.Game, (IEntity)counter ?? owner.Hero, () =>
            {
                if (counter != null && counter[GameTag.TAG_SCRIPT_DATA_NUM_1] != left) counter[GameTag.TAG_SCRIPT_DATA_NUM_1] = left;
                Visuals.SubSpell(owner.Game, owner.Hero, left < Visuals.LichTurnStart.Length ? Visuals.LichTurnStart[left] : null, new[] { owner.Hero }, null);
            });
            Discount(owner);
        }

        internal static void EndTurn(Controller owner)
        {
            if (owner[Mechanics.BonelordDeathTurn] != 0 && TurnsLeft(owner) <= 1) Die(owner);
        }

        private static Enchantment Counter(Controller owner)
        {
            return owner.Hero.AppliedEnchantments == null ? null : owner.Hero.AppliedEnchantments.FirstOrDefault(e => e.Card.Id == "RLK_591e");
        }

        private static void Die(Controller owner)
        {
            var game = owner.Game;
            Visuals.Block(game, (IEntity)Counter(owner) ?? owner.Hero, () =>
                Visuals.SubSpell(game, owner.Hero, Visuals.LichImpact, new[] { owner.Hero }, () => owner.Hero.Destroy()));
            game.DeathProcessingAndAuraUpdate();
        }
    }

    /// <summary>
    /// Devourer of Souls reacts after the death, when the engine has already taken the dead minion's enchantments. What a dying minion
    /// was granted (a given or inherited Deathrattle, with what it stores) is therefore captured while it is still in play.
    /// </summary>
    internal static class Devourer
    {
        private const string Id = "RLK_538";
        private static int Key { get { return Expansion.Active.Definition(Id).AssetId; } }

        internal static void Capture(Game game)
        {
            if (Expansion.Active == null || game.DeadMinions.Count == 0) return;
            foreach (var donor in game.DeadMinions.ToArray())
            {
                var owner = donor.Controller;
                if (donor.Zone != owner.BoardZone || !owner.BoardZone.Any(m => m.Card.Id == Id && m != donor)) continue;
                foreach (var old in Ledgers(owner, donor)) PayloadRules.Remove(old);
                if (donor.AppliedEnchantments == null || !donor.AppliedEnchantments.Any(e => e.Power != null && e.Power.DeathrattleTask != null)) continue;
                var ledger = PayloadRules.StoreCard(owner, Key, donor.Card, 0);
                ledger[PayloadRules.Value] = donor.Id;
                PayloadRules.GainDeathrattles(ledger, donor, "RLK_538e");
            }
        }

        internal static void Gain(IPlayable devourer, Minion donor)
        {
            var ledger = Ledgers(devourer.Controller, donor).LastOrDefault();
            if (ledger != null) PayloadRules.GainDeathrattles(devourer, ledger, "RLK_538e", false);
            else if (!donor.IsSilenced) PayloadRules.GainDeathrattles(devourer, donor, "RLK_538e");
        }

        internal static void Forget(Game game)
        {
            foreach (var owner in new[] { game.Player1, game.Player2 })
                foreach (var ledger in PayloadRules.Entries(owner, Key)) PayloadRules.Remove(ledger);
        }

        private static IPlayable[] Ledgers(Controller owner, IPlayable donor)
        {
            return PayloadRules.Entries(owner, Key).Where(e => e[PayloadRules.Value] == donor.Id).ToArray();
        }
    }

    /// <summary>
    /// Training Session. The chosen minion carries the turn it must be played in; playing it queues a new Discover for its owner, which
    /// opens as a real choice once the play has finished. An effect-cast copy of the spell would let the engine pick for the player.
    /// </summary>
    internal static class Training
    {
        private const string Recipe = "march-lich-king/training-again";

        internal static Card[] Offers(Controller owner, IPlayable source)
        {
            return Effects.Offers(owner, d => Effects.Minion(d) && d[GameTag.TAUNT] != 0, source);
        }

        internal static void Taken(Game game, Controller owner, IPlayable source, IPlayable choice)
        {
            var hand = Effects.Receive(owner, choice);
            if (hand == null) return;
            hand[Mechanics.TrainingTurn] = game.Turn + 1;
            var actor = Effects.Attach(source, hand, "NX2_029e");
            if (actor != null) actor.ExpireAtEndOfTurn();
        }

        internal static void Register()
        {
            new DecisionSpellTask(Recipe, new DiscoverThenContinueTask((g, c, s, stack) => Offers(c, s as IPlayable)),
                new CustomTask((g, c, s, t, stack) =>
                {
                    var choice = stack.Playables.LastOrDefault();
                    if (choice != null) Taken(g, c, s as IPlayable, choice);
                }));
        }

        internal static void Played(Controller owner, IPlayable card)
        {
            int turn = card[Mechanics.TrainingTurn];
            if (turn == 0) return;
            card[Mechanics.TrainingTurn] = 0;
            Mechanics.ClearEnchants(card, "NX2_029e");
            if (turn != owner.Game.Turn + 1) return;
            var session = Effects.Create(owner, Cards.FromId("NX2_029"), owner.SetasideZone, card);
            session[Mechanics.TrainingPending] = owner.Game.Turn + 1;
        }

        /// <summary>After a finished action or answer: one queued Discover at a time.</summary>
        internal static void Continue(Game game)
        {
            while (Mechanics.Idle(game))
            {
                var owner = game.CurrentPlayer;
                var session = owner.SetasideZone.FirstOrDefault(s => s.Card.Id == "NX2_029" && s[Mechanics.TrainingPending] != 0);
                if (session == null) return;
                bool due = session[Mechanics.TrainingPending] == game.Turn + 1;
                session[Mechanics.TrainingPending] = 0;
                if (due) Visuals.Block(game, session, () => Mechanics.RunRecipe(game, Recipe, owner, session));
            }
        }
    }

    /// <summary>
    /// Souleater's Scythe. Its three minions are picked before the opening hand is dealt and stay out of it; they are consumed after
    /// every other Start of Game effect, and three Bound Souls are shuffled into the deck. A Discovered minion leaves the pool of the
    /// Souls that follow (hearthstone.wiki.gg, Souleater's Scythe).
    /// </summary>
    internal static class Scythe
    {
        internal const int Priority = 1000;
        private static int key;
        private static MethodInfo excluded;

        internal static void Install(Expansion owner)
        {
            key = owner.Definition("RLK_214").AssetId;
            excluded = AccessTools.Method(typeof(StartOfGameRules), "Excluded");
            Hooks.Patch(owner.Harmony, AccessTools.Method(typeof(StartOfGameRules), "Capture"), after: "Reserve", container: typeof(Scythe));
            Hooks.Patch(owner.Harmony, AccessTools.Method(typeof(StartOfGameRules), "OpeningPick"), after: "OpeningPick", container: typeof(Scythe));
            Hooks.Patch(owner.Harmony, AccessTools.Method(typeof(StartOfGameRules), "OpeningBlocked"), after: "OpeningBlocked", container: typeof(Scythe));
        }

        internal static IPlayable[] Souls(Controller owner) { return PayloadRules.Entries(owner, key); }

        private static IEnumerable<Minion> Pick(Game game, Controller owner)
        {
            return Effects.Sample(game, owner.DeckZone.OfType<Minion>().Where(m => m[Mechanics.Consumed] == 0)
                .GroupBy(m => m.Card.Identity).Select(group => group.First()), 3);
        }

        private static void Reserve(Game __0)
        {
            foreach (var owner in new[] { __0.Player1, __0.Player2 })
                foreach (var scythe in owner.DeckZone.Where(p => p.Card.Id == "RLK_214" && p[StartOfGameRules.Pending] == 1).ToArray())
                    foreach (var minion in Pick(__0, owner)) minion[Mechanics.Consumed] = scythe.Id;
        }

        private static bool Kept(IPlayable card)
        {
            return card[Mechanics.Consumed] != 0 || excluded != null && (bool)excluded.Invoke(null, new object[] { card });
        }

        private static void OpeningPick(Controller __0, ref IPlayable __result)
        {
            if (!__0.DeckZone.Any(p => p[Mechanics.Consumed] != 0)) return;
            var open = __0.DeckZone.Where(p => !Kept(p)).ToArray();
            if (open.Length == 0) return;
            __result = __0.DeckZone.DrawWithRandom ? open[Effects.Next(__0.Game, open.Length)] : open[open.Length - 1];
        }

        private static void OpeningBlocked(Controller __0, ref bool __result)
        {
            if (!__result && __0.DeckZone.Any(p => p[Mechanics.Consumed] != 0)) __result = __0.DeckZone.All(Kept);
        }

        internal static void Consume(IPlayable source)
        {
            var owner = source.Controller;
            var game = owner.Game;
            var minions = owner.DeckZone.OfType<Minion>().Where(m => m[Mechanics.Consumed] == source.Id).ToArray();
            if (minions.Length == 0) minions = Pick(game, owner).ToArray();      // staged without a deal
            foreach (var minion in minions)
            {
                minion[Mechanics.Consumed] = 0;
                PayloadRules.StoreCard(owner, key, minion.Card);
                owner.SetasideZone.Add(owner.DeckZone.Remove(minion));
            }
            Visuals.Shuffles(game, Visuals.ScytheSpawnToDeck, source, () =>
            {
                foreach (var minion in minions)
                {
                    if (owner.DeckZone.IsFull) break;
                    var soul = Effects.Create(owner, Cards.FromId("RLK_214t"), null, source);
                    // The client's effect reads the consumed minion's database id from each Soul and shows that minion first.
                    soul[FxData] = minion.Card.AssetId;
                    Generic.ShuffleIntoDeck(owner, source, soul, true);
                }
            });
        }

        private const GameTag FxData = (GameTag)1436;
    }
}
