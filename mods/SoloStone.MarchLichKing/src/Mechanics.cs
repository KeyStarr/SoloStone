using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.MarchLichKing
{
    internal static class Mechanics
    {
        // State belongs to the engine entities so that game copies and snapshots see the same state.
        internal const GameTag FirstWisdom = (GameTag)39500, RommathUsed = (GameTag)39501,
            TrainingTurn = (GameTag)39502, ArcanistUntil = (GameTag)39503, ScourgeDraw1 = (GameTag)39504,
            HandEntryCasts = (GameTag)39507, Mirror = (GameTag)39508, ArmorTurn = (GameTag)39509,
            ArmorUses = (GameTag)39510, PaladinHealthTurn = (GameTag)39511, DragonExpiry = (GameTag)39512,
            DragonSource = (GameTag)39513, DragonSeen = (GameTag)39514, FutureReturn = (GameTag)39515,
            FuturePosition = (GameTag)39516, BonelordDeathTurn = (GameTag)39517, PeddlerTurn = (GameTag)39518,
            PeddlerOffer1 = (GameTag)39519, PeddlerAnswer = (GameTag)39522, ReplayDepth = (GameTag)39523,
            VisionFromHand = (GameTag)39524, PendingHaunt = (GameTag)39525, Consumed = (GameTag)39526,
            HauntShown = (GameTag)39527, TrainingPending = (GameTag)39528;

        private const string PeddlerRecipe = "march-lich-king/peddler-guess";
        private static readonly MethodInfo RunEffect = typeof(Game).Assembly.GetType("SabberStoneCore.Model.Events.ResolutionScheduler", true)
            .GetMethod("RunEffect", Expansion.Any);
        private static readonly MethodInfo SpendMana = typeof(Generic).GetMethod("SpendMana", Expansion.Any);
        private static readonly MethodInfo RefreshCosts = typeof(CostRules).GetMethod("RefreshHandAuras", Expansion.Any);
        private static readonly PropertyInfo Availability = typeof(Card).GetProperty("TargetingAvailabilityPredicate", Expansion.Any);

        internal static bool IsPrivateTag(GameTag tag) { return (int)tag >= 39500 && (int)tag <= 39528; }

        internal static void TemporaryAttack(Power power, int value)
        {
            power.Enchant = new Enchant(Effects.Stat("Attack_N", value)) { IsOneTurnEffect = true };
        }

        internal static void DoubleStats(IPlayable source, Minion minion, string id)
        {
            Effects.Attach(source, minion, id);
            Effects.Stats(minion, minion.AttackDamage, minion.BaseHealth);
        }

        internal static void RemoveOne(IPlayable target, string id)
        {
            var enchantment = target.AppliedEnchantments == null ? null : target.AppliedEnchantments.FirstOrDefault(e => e.Card.Id == id);
            if (enchantment != null) enchantment.Remove();
        }

        internal static int CountEnchants(IPlayable target, string id)
        {
            return target.AppliedEnchantments == null ? 0 : target.AppliedEnchantments.Count(e => e.Card.Id == id);
        }

        internal static void ClearEnchants(IPlayable target, string id)
        {
            if (target.AppliedEnchantments == null) return;
            foreach (var enchantment in target.AppliedEnchantments.Where(e => e.Card.Id == id).ToArray()) enchantment.Remove();
        }

        internal static void HoldTrigger(Power power)
        {
            // No effect on the enchanted card itself. Retaining the actor makes the state visible
            // and lets silence or a zone transfer detach the effect through the engine.
            power.Trigger = new SabberStoneCore.Triggers.Trigger(TriggerType.NONE);
        }

        internal static void DeclareChooseOne(Card card, params string[] options)
        {
            if (!card.ChooseOne || options.Any(id => !id.StartsWith(card.Id, StringComparison.Ordinal)))
                throw new InvalidOperationException("Invalid Choose One linkage for " + card.Id);
        }

        internal static void TargetOnlyWhen(Card card, Func<Controller, Card, bool> condition)
        {
            // The exact delegate type is part of the installed SabberStone API.
            AvailabilityPredicate predicate = (c, source) => condition(c, source);
            Availability.SetValue(card, predicate, null);
        }

        internal static bool PlayedLastTurn(Controller owner, Func<CardPlayedFact, bool> condition)
        {
            var history = owner.Game.HistoryFacts.Query;
            return history.CompletedPlays(history.PreviousTurnOf(owner.Id)).Any(f => f.ControllerId == owner.Id && condition(f));
        }

        internal static bool IsOtherClass(Card definition, Controller owner)
        {
            return definition.Class != CardClass.NEUTRAL && definition.Class != CardClass.INVALID
                && !CardClassRules.IsAllowedInDeck(definition, owner.HeroClass);
        }

        /// <summary>
        /// Completed player casts since this card entered the hand. The engine's own hand residence is the start, so it does not
        /// matter how the card got there; a card that became this one in hand starts at the change (<see cref="HandEntryCasts"/>).
        /// </summary>
        internal static int SpellsWhileHeld(IPlayable card)
        {
            var history = card.Game.HistoryFacts.Query;
            var residence = history.Residences(card.Id, Zone.HAND).LastOrDefault();
            long from = Math.Max(residence.EntrySequence, card[HandEntryCasts]);
            int owner = card.Controller.Id;
            long to = residence.ExitSequence ?? long.MaxValue;
            return history.Casts().Count(f => f.ControllerId == owner && f.Sequence > from && f.Sequence < to &&
                f.CasterKind == HistoryCastKind.Player && f.Outcome == HistoryCastOutcome.Completed);
        }

        /// <summary>The card became another one in hand: what was cast before that does not count for it.</summary>
        internal static void Changed(IPlayable card)
        {
            if (card == null || card.Zone != card.Controller.HandZone || card.Card.Id != "NX2_026" && card.Card.Id != "NX2_035") return;
            var last = card.Game.HistoryFacts.Query.Casts().LastOrDefault();
            card[HandEntryCasts] = last == null ? 0 : checked((int)last.Sequence);
            Displays.Entered(card);
        }

        internal static void HandEntry(IPlayable card)
        {
            if (card == null || card.Zone != card.Controller.HandZone) return;
            switch (card.Card.Id)
            {
                case "RLK_567":
                    card[Mirror] = 1;
                    break;
                case "NX2_005":
                    card[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
                    break;
                case "NX2_011":
                    card[GameTag.TAG_SCRIPT_DATA_NUM_1] = 6;
                    break;
            }
            MixPotions(card);
            if (card.Zone != card.Controller.HandZone) return;
            Displays.Entered(card);
            SyncHaunt(card);
        }

        // EVIL_GLOW is the client's own hand visual for a card that carries a lingering effect (spell 92).
        private const GameTag EvilGlow = (GameTag)401;

        internal static void ShowHaunt(IPlayable card)
        {
            if (card == null || card.Zone != card.Controller.HandZone) return;
            card[HauntShown] = 1;
            if (card[EvilGlow] == 0) card[EvilGlow] = 1;
        }

        /// <summary>The glow belongs to the entity: it follows it in hand and goes with the enchantment.</summary>
        internal static void SyncHaunt(IPlayable card)
        {
            bool held = card.Zone == card.Controller.HandZone && CountEnchants(card, "RLK_822e2") > 0;
            if (held) ShowHaunt(card);
            else if (card[HauntShown] != 0)
            {
                card[HauntShown] = 0;
                card[EvilGlow] = 0;
            }
        }

        internal static void DeathInPlay(Minion dead)
        {
            var owner = dead.Controller;
            foreach (var held in owner.HandZone.Where(item => item.Card.Id == "NX2_005" || item.Card.Id == "NX2_011").ToArray())
            {
                int remaining = held[GameTag.TAG_SCRIPT_DATA_NUM_1];
                if (remaining <= 0) continue;
                held[GameTag.TAG_SCRIPT_DATA_NUM_1] = remaining - 1;
                if (remaining != 1) continue;
                var upgraded = Cards.FromId(held.Card.Id + "t");

                var before = held as Minion;
                int attackDelta = before == null ? 0 : before.AttackDamage - before.Card.ATK;
                int healthDelta = before == null ? 0 : before.BaseHealth - before.Card.Health;
                var replacement = Generic.ChangeEntityBlock(owner, held, upgraded, false);
                if (replacement.Cost != upgraded.Cost)
                    Effects.ChangeCost(replacement, upgraded.Cost, true);
                var minion = replacement as Minion;
                if (minion != null)
                {
                    minion.AttackDamage = upgraded.ATK + attackDelta;
                    minion.BaseHealth = upgraded.Health + healthDelta;
                }
                replacement[GameTag.TAG_SCRIPT_DATA_NUM_1] = upgraded[GameTag.TAG_SCRIPT_DATA_NUM_1];
            }
        }

        private static void MixPotions(IPlayable added)
        {
            int incoming = Scripts.Ingredient(added.Card.Id);
            if (incoming < 0) return;
            var owner = added.Controller;
            var previous = owner.HandZone.FirstOrDefault(card => card != added && Scripts.Ingredient(card.Card.Id) >= 0);
            if (previous == null) return;
            var mixed = Cards.FromId(Scripts.Mixture(Scripts.Ingredient(previous.Card.Id), incoming));
            owner.SetasideZone.Add(owner.HandZone.Remove(added));
            Generic.ChangeEntityBlock(owner, previous, mixed, true);
        }

        internal static void GrantArmorMinions(Controller owner, IPlayable source)
        {
            owner[ArmorTurn] = owner.Game.Turn + 1;
            owner[ArmorUses] = 3;
            AttachArmorPayment(owner, source);
        }

        internal static void AttachArmorPayment(Controller owner, IPlayable source)
        {
            var actor = Effects.Attach(source, owner.Hero, "RLK_659e");
            CostRules.AddNextCardRule(owner, CostPaymentKind.Armor, CardType.MINION, expiryTurn: owner.Game.Turn,
                enchantmentId: actor == null ? 0 : actor.Id);
        }

        internal static void GrantPaladinHealth(Controller owner, IPlayable source)
        {
            owner[PaladinHealthTurn] = owner.Game.Turn + 1;
            RefreshCosts.Invoke(null, new object[] { owner.Game });
        }

        internal static void WatchDragons(Controller owner, IPlayable source)
        {
            owner[DragonExpiry] = 2;
            owner[DragonSource] = source.Id;
        }

        internal static void ApplyDragonBlessing(Minion minion)
        {
            if (!Effects.Live(minion) || minion[DragonSeen] != 0 || !Effects.Is(minion.Card, Race.DRAGON)) return;
            var owner = minion.Controller;
            if (owner[DragonExpiry] == 0) return;
            IPlayable source;
            if (!owner.Game.IdEntityDic.TryGetValue(owner[DragonSource], out source)) return;
            minion[DragonSeen] = 1;
            Effects.Attach(source, minion, "RLK_527e2");
            minion.HasDivineShield = true;
            minion[GameTag.TAUNT] = 1;
        }

        internal static void SendToFuture(IPlayable source)
        {
            var game = source.Game;
            foreach (var owner in new[] { game.Player1, game.Player2 })
            {
                foreach (var minion in Effects.Board(owner).Where(m => m != source).OrderByDescending(m => m.ZonePosition))
                {
                    minion[FuturePosition] = minion.ZonePosition + 1;
                    minion[FutureReturn] = game.Turn + 3;
                    owner.SetasideZone.Add(owner.BoardZone.Remove(minion));
                }
            }
        }

        internal static void ReturnFromFuture(Game game)
        {
            foreach (var owner in new[] { game.CurrentPlayer, game.CurrentPlayer.Opponent })
            {
                var due = owner.SetasideZone.OfType<Minion>().Where(m => m[FutureReturn] == game.Turn + 1)
                    .OrderBy(m => m[FuturePosition]).ToArray();
                foreach (var minion in due)
                {
                    int position = minion[FuturePosition] - 1;
                    minion[FutureReturn] = 0;
                    minion[FuturePosition] = 0;
                    if (owner.BoardZone.IsFull) owner.GraveyardZone.Add(owner.SetasideZone.Remove(minion));
                    else Generic.SummonBlock(game, (Minion)owner.SetasideZone.Remove(minion), Math.Min(position, owner.BoardZone.Count), owner.Hero);
                }
            }
        }

        private static readonly MethodInfo CopyDisplay = typeof(DiscoverRealRules).GetMethod("CopyDisplay", Expansion.Any);

        /// <summary>A choice between real entities. The offers are the engine's display proxies, each bound to its own entity.</summary>
        internal static ISimpleTask OfferEntities(Func<IPlayable, IPlayable[]> entities)
        {
            return new DiscoverThenContinueTask((g, c, s, stack) =>
            {
                var source = (IPlayable)s;
                var offered = entities(source);
                if (offered.Length > 3) offered = Effects.Sample(g, offered, 3);
                for (int i = 0; i < 3; i++) source[(GameTag)((int)ScourgeDraw1 + i)] = i < offered.Length ? offered[i].Id : 0;
                return offered.Select(entity => entity.Card).ToArray();
            }, (s, offer) =>
            {
                int index = s.Controller.Choice.Choices.IndexOf(offer.Id);
                IPlayable entity;
                if (index < 0 || index > 2 || !s.Game.IdEntityDic.TryGetValue(s[(GameTag)((int)ScourgeDraw1 + index)], out entity)) return;
                offer[DiscoverRealRules.BoundEntity] = entity.Id;
                if (CopyDisplay != null) CopyDisplay.Invoke(null, new object[] { offer, entity });
            });
        }

        internal static IPlayable Bound(IPlayable offer)
        {
            IPlayable entity;
            return offer != null && offer.Game.IdEntityDic.TryGetValue(offer[DiscoverRealRules.BoundEntity], out entity) ? entity : null;
        }

        internal static IPlayable[] SuppliesDrawn(IPlayable source)
        {
            var selected = new List<IPlayable>(3);
            for (int i = 0; i < 3; i++)
            {
                IPlayable item;
                if (source.Game.IdEntityDic.TryGetValue(source[(GameTag)((int)ScourgeDraw1 + i)], out item)
                    && item.Zone == source.Controller.HandZone) selected.Add(item);
            }
            return selected.ToArray();
        }

        internal static void SoulBarrage(IPlayable source)
        {
            Effects.Split(source, SpellDamageRules.Amount(source, 5), source.Controller.Opponent);
        }

        internal static void RunRecipe(Game game, string key, Controller owner, IPlayable source)
        {
            RunEffect.Invoke(game.Resolution, new object[] { game, key, owner, source, null, new TaskStack() });
        }

        internal static bool Idle(Game game)
        {
            return game.State == State.RUNNING && !game.Resolution.HasSuspendedEffect && game.Player1.Choice == null && game.Player2.Choice == null;
        }

        internal static void SpendAvailableMana(Controller owner, IPlayable source, int amount)
        {
            SpendMana.Invoke(null, new object[] { owner, source, amount, null, false });
        }

        internal static Card[] PeddlerOffers(IPlayable source)
        {
            var offers = Effects.Offers(source.Controller, c => c.Cost == 1, source);
            for (int index = 0; index < 3; index++)
                source[(GameTag)((int)PeddlerOffer1 + index)] = index < offers.Length ? offers[index].AssetId : 0;
            return offers;
        }

        internal static void QueuePeddlerGuess(IPlayable source, Card answer)
        {
            var opponent = source.Controller.Opponent;
            var watcher = Effects.Create(opponent, source.Card, opponent.SetasideZone, source);
            watcher[PeddlerTurn] = source.Game.HistoryFacts.Query.TurnsTaken(opponent.Id) + 1;
            watcher[PeddlerAnswer] = answer.AssetId;
            for (int index = 0; index < 3; index++)
            {
                var tag = (GameTag)((int)PeddlerOffer1 + index);
                watcher[tag] = source[tag];
            }
        }

        internal static void RegisterPeddler()
        {
            new DecisionSpellTask(PeddlerRecipe, new DiscoverThenContinueTask((g, c, s, stack) =>
                Enumerable.Range(0, 3).Select(i => s[(GameTag)((int)PeddlerOffer1 + i)]).Where(id => id > 0)
                    .Select(Cards.FromAssetId).Where(card => card != null).ToArray()),
                new CustomTask((g, c, s, t, stack) =>
                {
                    var choice = stack.Playables.LastOrDefault();
                    if (choice != null && choice.Card.AssetId == s[PeddlerAnswer]) Effects.Receive(c, choice);
                    s[PeddlerAnswer] = 0;
                }));
        }

        internal static void PendingPeddler(Game game)
        {
            if (game.State != State.RUNNING || game.Resolution.HasSuspendedEffect || game.Player1.Choice != null || game.Player2.Choice != null) return;
            var owner = game.CurrentPlayer;
            int turn = game.HistoryFacts.Query.TurnsTaken(owner.Id);
            var pending = owner.SetasideZone.FirstOrDefault(w => w.Card.Id == "NX2_044" && w[PeddlerTurn] > 0 && w[PeddlerTurn] <= turn);
            if (pending == null) return;
            pending[PeddlerTurn] = 0;
            RunEffect.Invoke(game.Resolution, new object[] { game, PeddlerRecipe, owner, pending, null, new TaskStack() });
        }
    }
}
