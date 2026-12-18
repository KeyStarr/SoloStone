using System;
using System.Linq;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SoloStone.Titans
{
    internal static class Anomalies
    {
        private const GameTag Shown = (GameTag)3182;
        private const GameTag Active = (GameTag)33758;
        private const GameTag ReplacedHeroPower = (GameTag)33759;
        private const int TwistReality = 95224, ApproachingNightmare = 95085, OpportunityKnocks = 101740,
            ShiftingFate = 105444, LightInTheDark = 95108, GiftOfGluttony = 95106, ShiftingFutures = 98543,
            ControlTheMakers = 101720, SeveredSouls = 95226, SurgingInspiration = 95096,
            DrivenToGreed = 95222, DrivenToExcess = 95087, UncontrollableGrowth = 95098,
            SeeingDouble = 95225, UnimaginableHorrors = 98121, Fortifications = 98122, FastTrack = 98134,
            YourEyesBetrayYou = 98140, ArmyOfTheCorrupted = 101723, SpreadOfCorruption = 101799;
        private static readonly int[] Pool =
        {
            TwistReality, ApproachingNightmare, OpportunityKnocks, ShiftingFate, LightInTheDark, GiftOfGluttony,
            ShiftingFutures, ControlTheMakers, SeveredSouls, SurgingInspiration, DrivenToGreed, DrivenToExcess,
            UncontrollableGrowth, SeeingDouble, UnimaginableHorrors, Fortifications, FastTrack, YourEyesBetrayYou,
            ArmyOfTheCorrupted, SpreadOfCorruption
        };
        private static readonly CardClass[] HeroClasses =
        {
            CardClass.WARRIOR, CardClass.SHAMAN, CardClass.ROGUE, CardClass.PALADIN, CardClass.HUNTER, CardClass.DRUID,
            CardClass.WARLOCK, CardClass.MAGE, CardClass.PRIEST, CardClass.DEMONHUNTER, CardClass.DEATHKNIGHT
        };

        internal static void Install(Expansion sets)
        {
            var chogall = sets.Script("YOG_530", new Power());
            var definitions = (System.Collections.IDictionary)typeof(StartOfGameRules).GetField("Definitions", Expansion.Any).GetValue(null);
            if (!definitions.Contains(chogall.AssetId))
            {
                // Start of Game: the coin flip happens before the opening hands (the client shows the anomaly in the mulligan);
                // a successful Cho'gall is then revealed with his own effect and the anomaly begins.
                StartOfGameRules.Declare(chogall, source => Activate(source.Game), owner => Corrupts(owner.Game));
                sets.OnDispose(() => definitions.Remove(chogall.AssetId));
            }
            sets.Script("TTN_002t29", new Power
            {
                PowerTask = StateTaskList.Suspendable("titans/anomaly/new-power",
                    new DiscoverThenContinueTask((g, c, s, stack) => ChoosePowers(c)),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        var pick = Engine.Picked(stack);
                        if (pick != null) Engine.Run(new ReplaceHeroPower(pick.Card), g, c, s);
                    }))
            });
        }

        internal static void Patch(Harmony harmony)
        {
            CardRules.Patch(harmony, AccessTools.Method(typeof(Game), "BeginFirst"), "BeforeOpeningDraw",
                handlers: typeof(Anomalies));
            CardRules.Patch(harmony, AccessTools.Method(typeof(Game), "MainBegin"), "AfterMulligan",
                handlers: typeof(Anomalies));
            CardRules.Patch(harmony, AccessTools.Method(typeof(DeckZone), "Draw", new[] { typeof(IPlayable) }), "DrawAffordable",
                handlers: typeof(Anomalies));
            CardRules.Patch(harmony, AccessTools.Method(typeof(Entity), "FromCard"), "NewPremium",
                handlers: typeof(Anomalies));
        }

        private static Card[] ChoosePowers(Controller owner)
        {
            var different = HeroClasses.Select(hero => Cards.FromAssetId(Cards.HeroCard(hero)[GameTag.HERO_POWER]))
                .Where(card => card.Id != owner.Hero.HeroPower.Card.Id).ToList();
            var selected = new Card[3];
            for (int i = 0; i < selected.Length; i++)
            {
                int pick = Engine.Next(owner.Game, different.Count);
                selected[i] = different[pick];
                different.RemoveAt(pick);
            }
            return selected;
        }

        private static readonly GameTag Flipped = (GameTag)33780;

        /// <summary>One 50% flip per Cho'gall; the first success decides the anomaly, later ones have nothing left to corrupt.</summary>
        private static bool Corrupts(Game game)
        {
            if (game[Shown] != 0 && Array.IndexOf(Pool, game[Shown]) >= 0 && game[Flipped] == 0)
            {
                game[Flipped] = 1;      // an anomaly set from outside (a test or a debug scenario) belongs to this Cho'gall
                return true;
            }
            if (game[Shown] != 0 || Engine.Next(game, 2) != 0) return false;
            game[Flipped] = 1;
            game[Shown] = Pool[Engine.Next(game, Pool.Length)];
            if (game.History) game.PowerHistory.Add(PowerHistoryBuilder.TagChange(game.Id, Shown, game[Shown]));
            return true;
        }

        private static void BeforeOpeningDraw(Game __instance)
        {
            var game = __instance;
            if (game[Shown] == YourEyesBetrayYou)
                foreach (var card in Both(game).SelectMany(c => c.DeckZone))
                    card[GameTag.PREMIUM] = 1;
        }

        private static void AfterMulligan(Game __instance)
        {
            var game = __instance;
            // A revealed Cho'gall starts the anomaly from his own Start of Game effect a moment later.
            if (game.IdEntityDic.Values.Any(card => card.Card.Id == "YOG_530" && card[StartOfGameRules.Pending] == 1)) return;
            Activate(game);
        }

        private static void Activate(Game game)
        {
            int anomaly = game[Shown];
            if (anomaly == 0 || game[Active] != 0 || Array.IndexOf(Pool, anomaly) < 0) return;
            game[Active] = anomaly;
            var sides = Both(game);
            if (anomaly == SeeingDouble)
            {
                var first = sides[0].HandZone.ToArray();
                var second = sides[1].HandZone.ToArray();
                CopyTwo(sides[0], second);
                CopyTwo(sides[1], first);
                return;
            }

            foreach (Controller c in sides)
            {
                switch (anomaly)
                {
                    case ApproachingNightmare: Engine.Hand(c, "OG_134"); break;
                    case ShiftingFate: Engine.Hand(c, "TTN_922"); break;
                    case ShiftingFutures: Engine.Hand(c, "OG_123"); Engine.Hand(c, "OG_123"); break;
                    case GiftOfGluttony: Engine.Draw(c, 2); break;
                    case SeveredSouls: Engine.Fx("Health_N", 5).ApplyTo(c.Hero); break;
                    case SurgingInspiration: Upgrade(c); break;
                    case UncontrollableGrowth: c.BaseMana++; break;
                    case FastTrack:
                        foreach (var card in c.HandZone.ToArray()) Engine.Cost(card, -1);
                        break;
                    case YourEyesBetrayYou:
                        foreach (var card in c.HandZone.Concat(c.DeckZone)) card[GameTag.PREMIUM] = 1;
                        break;
                }
            }
        }

        private static Controller[] Both(Game game) { return new[] { game.FirstPlayer, game.FirstPlayer.Opponent }; }

        private static void Upgrade(Controller owner)
        {
            string id = owner.Hero.HeroPower.Card.Id;
            string replacement = id == "HERO_10bp" ? "HERO_10bp2" : id == "HERO_11bp" ? "HERO_11bp2" : null;
            if (replacement != null)
                Engine.Run(new ReplaceHeroPower(Cards.FromId(replacement)), owner.Game, owner, owner.Hero);
            else
                Engine.Run(Cards.FromId("AT_132").Power.PowerTask, owner.Game, owner, owner.Hero);
        }

        private static void CopyTwo(Controller owner, IPlayable[] from)
        {
            var pool = from.ToList();
            for (int i = 0; i < 2 && pool.Count != 0 && !owner.HandZone.IsFull; i++)
            {
                int index = Engine.Next(owner.Game, pool.Count);
                Engine.CopyToHand(owner, owner.Hero, pool[index]);
                pool.RemoveAt(index);
            }
        }

        internal static void Played(Controller owner, IPlayable card)
        {
            if (owner.Game[Active] == TwistReality && owner.Game.CurrentPlayer == owner &&
                owner.NumCardsPlayedThisTurn == 1 && !owner.DeckZone.IsFull)
                Generic.ShuffleIntoDeck(owner, card, Engine.Create(owner, card.Card), true);
        }

        internal static int Discount(Controller owner, IPlayable card)
        {
            var game = owner.Game;
            int anomaly = game[Active];
            if (anomaly == LightInTheDark && card is HeroPower) return 1;
            if (game.CurrentPlayer != owner) return 0;
            if (anomaly == ArmyOfTheCorrupted && card is Minion && owner.NumMinionsPlayedThisTurn == 0) return 1;
            if (anomaly == SpreadOfCorruption && card is Spell &&
                !game.HistoryFacts.Query.Casts().Any(fact => fact.ControllerId == owner.Id && fact.Turn == game.Turn &&
                    fact.Outcome != HistoryCastOutcome.Started)) return 1;
            return 0;
        }

        internal static int HeroAttack(Controller owner)
        {
            return owner.Game[Active] == ControlTheMakers && owner.Game.CurrentPlayer == owner ? 1 : 0;
        }

        internal static void StartTurn(Controller owner)
        {
            if (owner.Game[Active] != UnimaginableHorrors || owner[ReplacedHeroPower] != 0) return;
            owner[ReplacedHeroPower] = 1;
            var choice = Engine.Create(owner, Cards.FromAssetId(UnimaginableHorrors), owner.SetasideZone);
            Engine.Run(choice.Power.PowerTask, owner.Game, owner, choice);
        }

        internal static void EndTurn(Controller owner)
        {
            switch (owner.Game[Active])
            {
                case DrivenToGreed:
                    if (owner.RemainingMana > 0) Engine.Hand(owner, "GAME_005");
                    break;
                case DrivenToExcess:
                    if (owner.RemainingMana > 0) Engine.Draw(owner);
                    break;
                case Fortifications:
                    var minion = Engine.Pick(owner.Game, Engine.Board(owner));
                    if (minion != null) Engine.Stats(minion, 0, 1);
                    break;
            }
        }

        private static void DrawAffordable(DeckZone __instance, ref IPlayable cardToDraw)
        {
            var owner = __instance.Controller;
            if (cardToDraw != null || owner.Game[Active] != OpportunityKnocks || owner.Game.CurrentPlayer != owner ||
                owner.NumCardsDrawnThisTurn != 0) return;
            var possible = __instance.Where(card => card.Cost <= owner.RemainingMana).ToArray();
            cardToDraw = possible.LastOrDefault();
        }

        private static void NewPremium(Controller __0, Card __1, ref System.Collections.Generic.IDictionary<GameTag, int> __2)
        {
            if (__0.Game[Shown] != YourEyesBetrayYou || !(__1.Type == CardType.SPELL || __1.Type == CardType.MINION ||
                __1.Type == CardType.WEAPON || __1.Type == CardType.LOCATION || __1.Type == CardType.HERO)) return;
            __2 = __2 ?? new System.Collections.Generic.Dictionary<GameTag, int>();
            __2[GameTag.PREMIUM] = 1;
        }
    }
}
