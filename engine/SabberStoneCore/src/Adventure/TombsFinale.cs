// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Completion;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.Adventure
{
    public sealed class TombsFinaleExplorer
    {
        public string Hero { get; set; }
        public IReadOnlyList<string> Powers { get; set; }
        public IReadOnlyList<string> Deck { get; set; }
    }

    internal static class TombsFinale
    {
        internal const int Scenario = 3432;
        internal const int HeroicScenario = 3437;
        internal static bool IsScenario(long id) => id == Scenario || id == HeroicScenario;
        internal const string BossId = "ULDA_BOSS_67h";
        // A persistent entry for the selection and each explorer. Each explorer owns the entries for their loadout.
        private const int ChoiceKey = 19013, ExplorerKey = 19014, PowerKey = 19015, DeckKey = 19016;
        internal static readonly ISimpleTask PickExplorerOrPower = new CustomTask((g, c, source, target, stack) =>
        {
            if (target == null) return;
            var encounter = (IPlayable)source;
            var party = PayloadRules.Entries(c, ExplorerKey);
            if (target.Card.Type == CardType.HERO)
            {
                var next = party.Single(member => member.Card == target.Card);
                encounter[PayloadRules.Link] = next.Id;
                var powers = PayloadRules.Entries(next, PowerKey).Select(entry => entry.Card).ToArray();
                if (powers.Length == 1) TakeOver(c, encounter, next, powers[0]);
                else Offer(c, encounter, powers);
            }
            else if (target.Card.Type == CardType.HERO_POWER)
            {
                var next = party.Single(member => member.Id == encounter[PayloadRules.Link]);
                TakeOver(c, encounter, next, target.Card);
            }
        });

        internal static void Initialize(Game game, MatchSetup setup)
        {
            var explorers = setup.TombsFinaleParty;
            if (explorers == null) return;
            var c = game.Player1;
            var encounter = PayloadRules.StoreCard(c, ChoiceKey, Cards.FromId("ULDA_BOSS_67d"), 0);
            encounter[PayloadRules.Value] = 1;
            if (setup.ScenarioId == HeroicScenario)
            {
                encounter[GameTag.TAG_SCRIPT_DATA_NUM_2] = 1;
                game.Player2.Hero.HeroPower.Cost = 0;
            }
            foreach (var explorer in explorers)
            {
                var member = PayloadRules.StoreCard(c, ExplorerKey, Cards.FromId(explorer.Hero), 0);
                foreach (var id in explorer.Powers) PayloadRules.StoreCard(member, PowerKey, Cards.FromId(id), 0);
                foreach (var id in explorer.Deck) PayloadRules.StoreCard(member, DeckKey, Cards.FromId(id), 0);
            }
            c.Hero.IsImmune = true;
        }

        internal static void ApplyPhaseCost(Game game)
        {
            if (!game.Player2.Hero.Card.IsSameCardAs(Cards.FromId(BossId))) return;
            if (PayloadRules.Entries(game.Player1, ChoiceKey).Any(e => e[GameTag.TAG_SCRIPT_DATA_NUM_2] != 0))
                game.Player2.Hero.HeroPower.Cost = 0;
        }

        internal static void RescueExplorer(Game game)
        {
            var c = game.Player1;
            var hero = c?.Hero;
            if (hero == null || !hero.ToBeDestroyed || game.Player2?.Hero?.Card.IsSameCardAs(Cards.FromId(BossId)) != true) return;
            var encounter = PayloadRules.Entries(c, ChoiceKey).FirstOrDefault();
            if (encounter == null || !PayloadRules.Entries(c, ExplorerKey).Any(member => member[PayloadRules.Value] == 0)) return;
            encounter[PayloadRules.Value] = 1;
            hero.Damage = Math.Max(0, hero.BaseHealth - 1);
            hero.ToBeDestroyed = false;
            hero.IsImmune = true;
        }

        internal static bool OfferExplorer(Game game)
        {
            var c = game.Player1;
            if (game.CurrentPlayer != c || game.Player2?.Hero?.Card.IsSameCardAs(Cards.FromId(BossId)) != true) return false;
            var encounter = PayloadRules.Entries(c, ChoiceKey).FirstOrDefault();
            if (encounter == null || encounter[PayloadRules.Value] == 0) return false;
            if (c.Hero.Card.Id == "ULDA_Explorers" && encounter[PayloadRules.Generation] == 0)
            {
                encounter[PayloadRules.Generation] = 1;
                var boss = c.Opponent;
                var rakanishu = boss.DeckZone.FirstOrDefault(card => card.Card.Id == "ULDA_033");
                if (rakanishu != null && !boss.HandZone.Any(card => card.Card.Id == "ULDA_033"))
                {
                    var replaced = boss.HandZone.FirstOrDefault(card => card.Card.Id != "GAME_005");
                    if (replaced != null) boss.DeckZone.Add(boss.HandZone.Remove(replaced));
                    Generic.AddHandPhase(boss, boss.DeckZone.Remove(rakanishu));
                    boss.DeckZone.Shuffle();
                }
            }
            Offer(c, encounter, PayloadRules.Entries(c, ExplorerKey).Where(member => member[PayloadRules.Value] == 0)
                .Select(member => member.Card).ToArray());
            return true;
        }

        private static void Offer(Controller c, IPlayable encounter, Card[] options) =>
            Generic.CreateChoiceCards.Invoke(c, encounter, null, ChoiceType.GENERAL, ChoiceAction.STACK, options, PickExplorerOrPower);

        private static void TakeOver(Controller c, IPlayable encounter, IPlayable member, Card power)
        {
            bool first = c.Hero.Card.Id == "ULDA_Explorers";
            var oldHero = c.Hero;
            oldHero.IsImmune = false;
            oldHero.HeroPower.ActivatedTrigger?.Remove();
            oldHero.HeroPower.OngoingEffect?.Remove();
            c.AddHeroAndPower(member.Card, power);
            c.BaseClass = c.HeroClass;
            c.Hero.BaseHealth = 50;
            HeroSwapRules.RebindAuras(c, oldHero, c.Hero);
            HeistRules.ActivateHeroPower(c);
            foreach (var old in c.DeckZone.GetAll()) c.SetasideZone.Add(c.DeckZone.Remove(old));
            foreach (var card in PayloadRules.Entries(member, DeckKey))
                Entity.FromCard(c, card.Card, new EntityData { [GameTag.CREATOR] = encounter.Id }, c.DeckZone);
            c.DeckZone.Shuffle();
            member[PayloadRules.Value] = 1;
            encounter[PayloadRules.Link] = 0;
            encounter[PayloadRules.Value] = 0;
            for (int i = 0; i < (first ? 4 : 1); i++) Generic.Draw(c);
        }
    }
}
