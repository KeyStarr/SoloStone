// SPDX-License-Identifier: AGPL-3.0-only
// Opening spell order follows OpenHS Server, Actions/DalaranHeistGroup4.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Completion;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.Adventure
{
    public static class AdventureScenario
    {
        /// <summary>Call on the newly created game, before StartGame.</summary>
        public static void Apply(Game game, MatchSetup setup)
        {
            if (game == null || setup == null) throw new ArgumentNullException(game == null ? nameof(game) : nameof(setup));
            if (AdventureRunDeck.HasRunDeck(game.Player1)) return;
            if (game.CurrentPlayer != null) throw new InvalidOperationException("Apply the scenario before Game.StartGame.");
            var deck = game.Player1.DeckZone.OrderBy(card => card.Id).ToArray();
            var ids = setup.PlayerDeck;
            if (game.StartingDeckWasReversed) Array.Reverse(deck);
            if (ids != null && !deck.Select(p => p.Card.Id).SequenceEqual(ids))
                throw new ArgumentException("Game's starting deck does not match MatchSetup.PlayerDeck.");
            SetHero(game.Player1, setup.PlayerHeroCardId, setup.PlayerHeroPowerCardId, setup.PlayerStartHealth);
            SetHero(game.Player2, setup.BossHeroCardId, setup.BossHeroPowerCardId, setup.BossHealth);
            HeistRules.ActivateHeroPower(game.Player1);
            HeistRules.ActivateHeroPower(game.Player2);
            game.Player2.BaseMana = setup.BossBonusMana;
            if (setup.PlayerBonusMana > 0) game.Player1.BaseMana = Math.Min(Controller.MaxResources, setup.PlayerBonusMana);
            if (setup.ExtraGameTags != null)
                foreach (var tag in setup.ExtraGameTags) game[(GameTag)tag.Key] = tag.Value;
            game[GameTag.IS_ADVENTURE_SCENARIO] = 1;
            if (setup.IsTavern)
            {
                game[GameTag.PUZZLE_MODE] = 1;
                game.Player1.HeroPowerDisabled = game.Player2.HeroPowerDisabled = true;
            }
            var passives = (setup.PlayerPassives ?? Array.Empty<string>()).Select(id => Stage(game, id)).ToArray();
            AdventureRunDeck.Initialize(game.Player1, deck, passives, setup);
            RunProgressRules.Apply(game.Player1, Math.Max(0, setup.BossesDefeated));
            StorePhases(game, setup.BossPhases);
            TombsFinale.Initialize(game, setup);
            if (setup.PlotTwistCardId == "ULDA_801")
                Stage(game, setup.PlotTwistCardId)[GameTag.TAG_SCRIPT_DATA_NUM_1] = 1;
            else if (setup.PlotTwistCardId != null) PlayOpeningSpell(game, setup.PlotTwistCardId);
            if (setup.AnomalyCardId != null) PlayOpeningSpell(game, setup.AnomalyCardId);
        }

        private static void SetHero(Controller c, string heroId, string powerId, int health)
        {
            var hero = heroId == null ? c.Hero?.Card : Cards.FromId(heroId);
            if (hero?.Type != CardType.HERO) throw new ArgumentException("A starting hero is required for each side.");
            var power = powerId == null ? TavernHostPower(hero) : Cards.FromId(powerId);
            if (power != null && power.Type != CardType.HERO_POWER) throw new ArgumentException("Invalid starting hero power.");
            if (c.Hero?.Card != hero)
            {
                c.AddHeroAndPower(hero, power);
                c.BaseClass = c.HeroClass;
            }
            else if (power != null && c.Hero.HeroPower.Card != power)
                new ReplaceHeroPower(power).Process(c.Game, c, c.Hero, null);
            if (health > 0) c.Hero.BaseHealth = health;
        }

        private static IPlayable Stage(Game game, string id) => Entity.FromCard(game.Player1, Cards.FromId(id),
            new EntityData { [GameTag.CREATOR] = game.Id }, game.Player1.SetasideZone);

        internal static Card TavernHostPower(Card hero) => HeistRules.IsTavernHost(hero) ? Cards.FromId("CS2_034") : null;

        internal static bool IsTavern(Game game) =>
            game[GameTag.IS_ADVENTURE_SCENARIO] != 0 && game[GameTag.PUZZLE_MODE] != 0;

        private static void PlayOpeningSpell(Game game, string id)
        {
            // Spell resolution may read STEP before the opening state machine has emitted its first step.
            bool hadStep = game.NativeTags.ContainsKey(GameTag.STEP);
            if (!hadStep) game.NativeTags[GameTag.STEP] = (int)Step.INVALID;
            try { CastCopy(game, Stage(game, id)); }
            finally { if (!hadStep) game.NativeTags.Remove(GameTag.STEP); }
        }

        private static void CastCopy(Game game, IPlayable original)
        {
            var spell = (Spell)Entity.FromCard(original.Controller, original.Card,
                new EntityData { [GameTag.CREATOR] = game.Id }, original.Controller.SetasideZone);
            game.TaskQueue.StartEvent();
            try { Generic.CastSpell(original.Controller, game, spell, null, 0); }
            finally { game.TaskQueue.EndEvent(); }
            game.DeathProcessingAndAuraUpdate();
        }

        /// <summary>MainBegin calls this when both players have finished the mulligan.
        /// The SETASIDE originals and their played flags survive a restored match.</summary>
        public static void AfterMulligan(Game game)
        {
            if (!AdventureRunDeck.HasRunDeck(game.Player1) || game.CurrentPlayer == null) return;
            if (game[GameTag.STEP] < (int)Step.MAIN_BEGIN &&
                (game.Player1.MulliganState != Mulligan.DONE || game.Player2.MulliganState != Mulligan.DONE)) return;
            var plague = game.Player1.SetasideZone.FirstOrDefault(p => p.Card.Id == "ULDA_801"
                && p[GameTag.CREATOR] == game.Id && p[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1);
            if (plague != null)
            {
                plague[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
                CastCopy(game, plague);
            }
            var passives = game.Player1.SetasideZone.Where(p => p.Card[GameTag.DUNGEON_PASSIVE_BUFF] != 0 &&
                AdventureRunDeck.Slot(p) > 0 && p[GameTag.CREATOR] == game.Id && p[GameTag.EXHAUSTED] == 0).OrderBy(p => p.Id).ToArray();
            foreach (var passive in passives)
            {
                passive[GameTag.EXHAUSTED] = 1;
                if (!StartOfGameRules.TryResolveNow(passive)) CastCopy(game, passive);
            }
            if (!AdventureRunDeck.TakeStartDraws(game)) return;
            // "Start of Game: Draw this" (Tombs of Terror's treasures): drawn on top of the opening hand, after the mulligan.
            foreach (var card in game.Player1.DeckZone.Where(c => AdventureRunDeck.Slot(c) > 0 && HeistRules.DrawnAtStartOfGame(c.Card))
                .OrderBy(c => AdventureRunDeck.Slot(c)).ToArray())
                if (card.Zone == game.Player1.DeckZone) Generic.Draw(game.Player1, card);
            for (int i = AdventureRunDeck.ExtraDraws(game); i > 0 && !game.Player1.DeckZone.IsEmpty; i--) Generic.Draw(game.Player1);
            game.DeathProcessingAndAuraUpdate();
        }

        // ---------------------------------------------------------------- a Plague Lord's phases (Tombs of Terror)

        /// <summary>The later phases wait on the boss's side as payload entries: one header per phase (Value: the Health threshold,
        /// Link: the Hero Power, Generation: its order) and one entry per card of its deck (Value 1: an extra card drawn at once).</summary>
        private static void StorePhases(Game game, IReadOnlyList<BossPhase> phases)
        {
            if (phases == null) return;
            for (int i = 0; i < phases.Count; i++)
            {
                var phase = phases[i];
                var power = phase.HeroPowerCardId == null ? null : Cards.FromId(phase.HeroPowerCardId);
                if (phase.HealthAtOrBelow <= 0 || power != null && power.Type != CardType.HERO_POWER)
                    throw new ArgumentException("A boss phase needs a positive Health threshold and a Hero Power card.");
                var header = PayloadRules.StoreCard(game.Player2, AdventureRunDeck.PhaseKey, Cards.FromId("GAME_005"), 0);
                header[PayloadRules.Value] = phase.HealthAtOrBelow;
                header[PayloadRules.Link] = power?.AssetId ?? 0;
                header[PayloadRules.Generation] = i + 1;
                foreach (var (ids, extra) in new[] { (phase.Deck, 0), (phase.ExtraCards, 1) })
                    foreach (string id in ids ?? Array.Empty<string>())
                    {
                        var card = Cards.FromId(id);
                        if (card == null || card.Type == CardType.ENCHANTMENT || card.Type == CardType.HERO_POWER) continue;
                        var entry = PayloadRules.StoreCard(game.Player2, AdventureRunDeck.PhaseCardKey, card, 0);
                        entry[PayloadRules.Generation] = i + 1;
                        entry[PayloadRules.Value] = extra;
                    }
            }
        }

        /// <summary>
        /// A Plague Lord whose Health has reached a later phase's threshold changes phase: its Hero Power becomes that phase's, its
        /// deck is replaced by that phase's deck and it draws the phase's extra cards (wiki Plague Lords, Boss rules). Called by the
        /// Plague Lords' hero cards after they take damage and by effects that lower their Health another way; does nothing for any
        /// other boss, for a dead one, or when no new threshold is reached. Several thresholds crossed at once: the last one counts.
        /// </summary>
        public static void AdvanceBossPhase(Game game)
        {
            Controller boss = game?.Player2;
            Hero hero = boss?.Hero;
            if (hero == null || hero.Health <= 0 || hero.ToBeDestroyed || game.State == State.COMPLETE) return;
            var reached = PayloadRules.Entries(boss, AdventureRunDeck.PhaseKey)
                .Where(p => p[PayloadRules.Value] > 0 && hero.Health <= p[PayloadRules.Value])
                .OrderBy(p => p[PayloadRules.Generation]).ToArray();
            if (reached.Length == 0) return;
            foreach (var done in reached) done[PayloadRules.Value] = 0;
            var phase = reached[reached.Length - 1];
            int index = phase[PayloadRules.Generation];
            var power = phase[PayloadRules.Link] > 0 ? Cards.FromAssetId(phase[PayloadRules.Link]) : null;
            if (power != null)
            {
                HeistRules.ReplaceHeroPower(boss, hero, power);
                TombsFinale.ApplyPhaseCost(game);
            }
            bool murlocLord = hero.Card.Id.StartsWith("ULDA_BOSS_39h", StringComparison.Ordinal);
            foreach (var old in boss.DeckZone.ToArray())
                if (!murlocLord || old.Card.Id != "ULDA_801t") boss.SetasideZone.Add(boss.DeckZone.Remove(old));
            var cards = PayloadRules.Entries(boss, AdventureRunDeck.PhaseCardKey).Where(e => e[PayloadRules.Generation] == index).ToArray();
            var extras = new List<IPlayable>();
            foreach (var entry in cards)
            {
                if (boss.DeckZone.IsFull) break;
                var card = Entity.FromCard(boss, entry.Card, new EntityData { [GameTag.CREATOR] = hero.Id }, boss.DeckZone);
                if (entry[PayloadRules.Value] != 0) extras.Add(card);
            }
            boss.DeckZone.Shuffle();
            foreach (var extra in extras)
                if (extra.Zone == boss.DeckZone) Generic.Draw(boss, extra);
            game.OnRandomHappened(true);
        }

        /// <summary>How many later phases the boss has entered in this game (0 for an ordinary boss or a Plague Lord still in the
        /// phase it started the game in).</summary>
        public static int BossPhasesEntered(Game game) => game?.Player2 == null ? 0
            : PayloadRules.Entries(game.Player2, AdventureRunDeck.PhaseKey).Count(p => p[PayloadRules.Value] == 0);

        // ---------------------------------------------------------------- what the run counts

        /// <summary>The run's counters of a finished (or abandoned) game, read from the game's own history.</summary>
        public static MatchStats CollectStats(Game game)
        {
            if (game?.Player1 == null || game.Player2?.Hero == null) return null;
            Controller me = game.Player1, boss = game.Player2;
            var stats = new MatchStats { BossHealth = boss.Hero.Health };
            var counters = new Dictionary<int, int>();
            void Add(AdventureCounter counter, int amount) { if (amount > 0) counters[(int)counter] = amount; }
            try
            {
                var q = game.HistoryFacts.Query;
                var damage = q.Damage().ToArray();
                stats.BossDamageTaken = damage.Where(f => f.VictimType == CardType.HERO && f.VictimControllerId == boss.Id).Sum(f => f.Amount);
                if (AdventureRunDeck.CountsStats(game))
                {
                    Add(AdventureCounter.SpellsCast, me.PlayHistory.Count(h => h.SourceCard?.Type == CardType.SPELL));
                    Add(AdventureCounter.ArmorGained, q.ArmorGains().Where(f => f.ControllerId == me.Id).Sum(f => f.Amount));
                    Add(AdventureCounter.DamageToEnemyHero, damage.Where(f => f.VictimType == CardType.HERO && f.VictimControllerId == boss.Id &&
                        f.SourceControllerId == me.Id).Sum(f => f.Amount));
                    Add(AdventureCounter.WeaponAttacks, q.AttacksStarted().Count(f => f.ControllerId == me.Id && f.AttackerType == CardType.HERO));
                    Add(AdventureCounter.CombosActivated, q.Combos().Count(f => f.ControllerId == me.Id));
                    Add(AdventureCounter.SpellDamageDealt, damage.Where(f => f.SourceControllerId == me.Id && f.SourceKind == CardType.SPELL).Sum(f => f.Amount));
                    Add(AdventureCounter.OneHealthMinionsSummoned, q.Summons().Count(f => f.ControllerId == me.Id && f.DefinitionKnown &&
                        Cards.FromAssetId(f.DbfId)?.Health == 1));
                    Add(AdventureCounter.ManaCrystalsOverloaded, me.OverloadThisGame);
                }
            }
            catch (Exception error) when (error is NotSupportedException || error is InvalidOperationException)
            {
                Console.Error.WriteLine("[adventure] Match statistics unavailable: " + error.Message);
            }
            stats.Counters = counters;
            return stats;
        }

        public static IReadOnlyList<DeckEdit> CollectDeckEdits(Game game) => AdventureRunDeck.Collect(game.Player1);
    }
}
