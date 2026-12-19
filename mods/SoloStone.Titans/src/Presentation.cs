using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.Titans
{
    /// <summary>
    /// The rule each "if" card checks, shared by its effect, its target prompt and its yellow hand highlight. SoloStone's own
    /// PoweredUp registry evaluates these before every packet, so the highlight follows the condition both ways.
    /// Static methods only (the registry refuses captured state).
    /// </summary>
    internal static class Conditions
    {
        internal static bool FiveSpells(IPlayable card) { return CardEffects.CastCount(card.Controller) >= 5; }

        internal static bool ElementalLastTurn(IPlayable card) { return card.Controller.NumElementalsPlayedLastTurn > 0; }

        internal static bool OtherMech(IPlayable card)
        {
            return Engine.Board(card.Controller).Any(m => m.Id != card.Id && m.IsRace(Race.MECHANICAL));
        }

        internal static bool StrongAlly(IPlayable card)
        {
            var self = card as Minion;
            return Engine.Board(card.Controller).Any(m => m.AttackDamage >= 4) || self != null && self.AttackDamage >= 4;
        }

        internal static bool HasForged(IPlayable card) { return card.Controller[ExpansionActions.ForgedCount] > 0; }

        internal static bool ArmorChanged(IPlayable card) { return card.Controller[CardRules.ArmorTurn] == card.Game.Turn + 1; }

        internal static bool AddedDeckCard(IPlayable card)
        {
            var owner = card.Controller;
            return owner.DeckZone.Any(held => CardRules.WasAddedToDeck(owner, held));
        }

        internal static bool PlagueInEnemyDeck(IPlayable card)
        {
            return card.Controller.Opponent.DeckZone.Any(held => Plagues.IsPlague(held.Card.Id));
        }

        internal static bool OtherSpell(IPlayable card)
        {
            return card.Controller.HandZone.Any(held => held.Id != card.Id && held.Card.Type == CardType.SPELL);
        }

        internal static bool Overloaded(IPlayable card) { return card.Controller.OverloadLocked > 0; }

        internal static bool ThreeArmor(IPlayable card) { return card.Controller.Hero.Armor >= 3; }

        internal static bool ThreeCorpses(IPlayable card) { return card.Game.EnableCorpses && CorpseRules.Available(card.Controller) >= 3; }

        internal static bool FiveCorpses(IPlayable card) { return card.Game.EnableCorpses && CorpseRules.Available(card.Controller) >= 5; }

        internal static bool HasTreant(IPlayable card) { return Engine.Board(card.Controller).Any(m => m.Card.Name == "Treant"); }

        internal static void Install(Expansion sets)
        {
            foreach (string id in new[] { "YOG_411", "YOG_518", "YOG_521", "YOG_528" }) sets.PoweredUp(id, FiveSpells);
            sets.PoweredUp("YOG_519", ElementalLastTurn);
            sets.PoweredUp("TTN_475", ElementalLastTurn);
            sets.PoweredUp("YOG_527", OtherMech);
            sets.PoweredUp("TTN_080", StrongAlly);
            sets.PoweredUp("TTN_751", HasForged);
            sets.PoweredUp("TTN_469", ArmorChanged);
            sets.PoweredUp("TTN_712", AddedDeckCard);
            sets.PoweredUp("TTN_455", PlagueInEnemyDeck);
            sets.PoweredUp("TTN_490", OtherSpell);
            sets.PoweredUp("TTN_490t", OtherSpell);
            sets.PoweredUp("TTN_835", Overloaded);
            sets.PoweredUp("TTN_803", ThreeArmor);
            sets.PoweredUp("TTN_457", ThreeCorpses);
            sets.PoweredUp("YOG_511", ThreeCorpses);
            sets.PoweredUp("YOG_513", FiveCorpses);
            sets.PoweredUp("TTN_927", HasTreant);
        }
    }

    /// <summary>
    /// Numbers the client writes into card text. ENTITY_TAG_THRESHOLD ("{0} left!" / "Ready!") and SCRIPT_DATA_NUM_1 ("@")
    /// builders both read TAG_SCRIPT_DATA_NUM_1 and redraw on its change (client IL). The engine refreshes these at aura updates;
    /// <see cref="Refresh"/> adds draws, which have no aura update of their own.
    /// </summary>
    internal static class Displays
    {
        private static readonly HashSet<string> Cards = new HashSet<string>(StringComparer.Ordinal);
        private static readonly MethodInfo Update = typeof(Card).GetMethod("UpdateHistoryDisplays", Expansion.Any);

        internal static int SpellsCast(IPlayable card) { return CardEffects.CastCount(card.Controller); }
        internal static int Schools(IPlayable card) { return CardEffects.SchoolCount(card.Controller); }
        internal static int Inquisitive(IPlayable card) { return 1 + CardEffects.SchoolCount(card.Controller); }
        internal static int Drawn(IPlayable card) { return card.Controller.NumCardsDrawnThisTurn; }
        internal static int ElementalsLastTurn(IPlayable card) { return card.Controller.NumElementalsPlayedLastTurn; }

        internal static void Own(Card card) { Cards.Add(card.Id); }

        private static void Show(string id, Func<IPlayable, int> value)
        {
            var card = SabberStoneCore.Model.Cards.FromId(id);
            card.HistoryDisplay(GameTag.TAG_SCRIPT_DATA_NUM_1, value);
            Own(card);
        }

        internal static void Install(Expansion sets)
        {
            foreach (string id in new[] { "YOG_411", "YOG_518", "YOG_521", "YOG_528" }) Show(id, SpellsCast);
            Show("TTN_480", Schools);
            Show("TTN_478", Inquisitive);
            Show("TTN_475", ElementalsLastTurn);
            Show("YOG_402", Drawn);
            sets.OnDispose(() => Cards.Clear());
        }

        internal static void Refresh(Controller owner)
        {
            if (!owner.Game.History || Update == null) return;
            foreach (var card in owner.HandZone)
                if (Cards.Contains(card.Card.Id)) Update.Invoke(card.Card, new object[] { card });
        }
    }

    /// <summary>Server sub-spells named by the cards' own client CardDefs (read from the installed bundles; no look-alikes).</summary>
    internal static class Visuals
    {
        internal const string HelyaSpawnToDeck = LocalEffects.HelyaSpawnToDeck;
        internal const string RunicSpawnToDeck = LocalEffects.RunicSpawnToDeck;
        internal const string RunicDrawAndHold = LocalEffects.RunicDrawAndHold;
        internal const string IgnisSpawnToHand = LocalEffects.IgnisSpawnToHand;

        private static readonly FieldInfo DeckSpawnCards = typeof(PowerHistory).GetField("deckSpawnPlaySpells", Expansion.Any);
        private static readonly MethodInfo RevealDraw = typeof(PowerHistory).GetMethod("RevealDrawShow", Expansion.Any);

        /// <summary>
        /// A card whose own play effect is a deck-spawn spell needs its generated deck cards directly in its POWER block (the
        /// client collects them there); the generic shuffle sub-spell would hide the card's effect.
        /// </summary>
        internal static void PlayEffectSpawnsToDeck(Expansion sets, string cardId)
        {
            var known = DeckSpawnCards == null ? null : DeckSpawnCards.GetValue(null) as HashSet<string>;
            if (known == null || !known.Add(cardId)) return;
            sets.OnDispose(() => known.Remove(cardId));
        }

        internal static void SubSpell(Game game, IEntity source, string prefab, IEnumerable<IEntity> targets, Action body)
        {
            if (!game.History || source == null) { if (body != null) body(); return; }
            var ids = targets.Where(target => target != null).Select(target => target.Id).ToList();
            game.PowerHistory.Add(new PowerHistorySubSpellStart { Source = source.Id, SpellPrefabGuid = prefab, Targets = new List<int>(ids) });
            if (ids.Count > 0)
                game.PowerHistory.Add(new PowerHistoryMetaData { Type = MetaDataType.TARGET, Data = 0, Info = new List<int>(ids) });
            try { if (body != null) body(); }
            finally { game.PowerHistory.Add(new PowerHistorySubSpellEnd()); }
        }

        /// <summary>Runs shuffles and gives the generic flight of their cards the effect's own prefab.</summary>
        internal static void Shuffles(Game game, string prefab, Action body)
        {
            int from = game.History ? game.PowerHistory.Full.Count : 0;
            body();
            if (!game.History) return;
            for (int i = from; i < game.PowerHistory.Full.Count; i++)
            {
                var start = game.PowerHistory.Full[i] as PowerHistorySubSpellStart;
                if (start != null && start.SpellPrefabGuid == PowerHistory.GeneratedShufflePrefab) start.SpellPrefabGuid = prefab;
            }
        }

        /// <summary>
        /// A public card shuffled into the other player's deck: its SHOW row carries REVEALED, the one way NativeMatch lets a deck
        /// card keep its face for the flight. The HIDE that follows clears it, so the card is hidden again once in the deck.
        /// </summary>
        internal static void RevealFlight(IPlayable card)
        {
            if (card == null || !card.Game.History) return;
            var rows = card.Game.PowerHistory.Last;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                var show = rows[i] as PowerHistoryShowEntity;
                if (show == null || show.Entity.Id != card.Id) continue;
                show.Entity.Tags[GameTag.REVEALED] = 1;
                return;
            }
        }

        /// <summary>The draw shows the card face up and the client holds it until the block that follows.</summary>
        internal static void HoldDraw(IPlayable card)
        {
            if (card.Game.History && RevealDraw != null) RevealDraw.Invoke(card.Game.PowerHistory, new object[] { card.Id });
        }
    }
}
