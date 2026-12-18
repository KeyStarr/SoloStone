using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Engine
{
    using Card = SabberStoneCore.Model.Card;
    using Zone = SabberStoneCore.Enums.Zone;
    using Game = SabberStoneCore.Model.Game;

    /// <summary>Turns a Duels MatchSetup into SabberStone game configuration (heroes, powers, health, decks).</summary>
    public static class MatchConfigurator
    {
        public static void Apply(GameConfig config, MatchSetup setup, DuelsCatalog catalog)
        {
            var hero = catalog.Card(setup.PlayerHeroCardId);
            if (hero == null) throw new InvalidOperationException("Unknown Duels hero " + setup.PlayerHeroCardId);
            var playerHero = EngineCards.HeroForMatch(hero, catalog.Card(setup.PlayerHeroPowerId), setup.PlayerHealth);
            config.Player1HeroCard = playerHero;
            config.Player1HeroClass = playerHero.Class;
            config.Player1Deck = Cards(setup.PlayerDeck);

            var o = setup.Opponent;
            Card opponentHero;
            var duelsOpponent = catalog.Card(o.HeroCardId);
            if (duelsOpponent != null) opponentHero = EngineCards.HeroForMatch(duelsOpponent, catalog.Card(o.HeroPowerId), o.Health);
            else opponentHero = EngineCards.ClassHeroForMatch(SabberStoneCore.Model.Cards.FromId(o.HeroCardId), o.Health);
            config.Player2HeroCard = opponentHero;
            config.Player2HeroClass = opponentHero.Class == CardClass.NEUTRAL || opponentHero.Class == CardClass.INVALID
                ? (CardClass)Enum.Parse(typeof(CardClass), o.Class) : opponentHero.Class;
            config.Player2Deck = Cards(o.Deck);
            config.RandomSeed = (int)(setup.Seed & 0x7FFFFFFF);
            config.EnableCorpses = true;   // 0.16: Death Knight Corpses (engine CorpseRules), as SoloStone's own matches
        }

        public static List<Card> Cards(IEnumerable<string> ids)
        {
            var list = new List<Card>();
            foreach (var id in ids)
            {
                Card card = null;
                try { card = SabberStoneCore.Model.Cards.FromId(id); } catch (KeyNotFoundException) { }
                if (card == null) throw new InvalidOperationException("Card " + id + " is not in the engine database.");
                list.Add(card);
            }
            return list;
        }
    }
}
