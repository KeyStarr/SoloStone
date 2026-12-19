using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;
    using Spell = SabberStoneCore.Model.Entities.Spell;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;
    using Zone = SabberStoneCore.Enums.Zone;

    /// <summary>
    /// Spellburst for Duels cards (0.8; SoloStone's engine has no Spellburst handling at all). "Spellburst: X" = the
    /// first time its owner casts a spell while this minion is on the board (and not silenced), after the spell resolves,
    /// X happens once; then the keyword is spent and SPELLBURST = 0 is sent (the client drops the keyword icon). Each
    /// minion has its own Spellburst: two of them both fire on the same spell. The opponent's spells never count.
    /// Shared by Embercaster (Mozaki) and Droplet of Insanity (Illucia).
    /// </summary>
    public static class DuelsSpellburst
    {
        /// <summary>Private state tag (outside the client's range): this minion's Spellburst was used.</summary>
        public const GameTag Used = (GameTag)32110;
        /// <summary>The client's SPELLBURST keyword tag (card data 1427).</summary>
        public const GameTag Keyword = (GameTag)1427;

        public static bool Ready(Minion m)
        {
            return m != null && m.Zone == m.Controller.BoardZone && !m.IsSilenced && m[Used] == 0 && !m.IsDead && !m.Untouchable;
        }

        public static void Spend(Minion m)
        {
            m[Used] = 1;
            if (m[Keyword] == 0) return;
            m[Keyword] = 0;
            // the engine's tag setter only writes history rows for tags below 1000 (and a few listed ones): send it here
            if (m.Game.History) m.Game.PowerHistory.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.TagChange(m.Id, Keyword, 0));
        }

        /// <summary>The minion's trigger: effect(game, owner, minion, spell) runs once, after a friendly spell.</summary>
        public static Trigger Create(Action<Game, Controller, Minion, Spell> effect)
        {
            return new Trigger(TriggerType.AFTER_CAST)
            {
                TriggerSource = TriggerSource.FRIENDLY,
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var self = s as Minion;
                    var spell = t as Spell;
                    if (spell == null || !Ready(self) || spell.Controller != self.Controller) return;
                    Spend(self);
                    effect(g, c, self, spell);
                })
            };
        }
    }

    /// <summary>
    /// Moving a real card entity from the opponent's deck into a player's hand (0.8, Droplet of Insanity). The same entity
    /// changes owner - nothing is copied or created - in the order the engine's own thefts use (Rat Burglar, Qonzu): the
    /// engine's history fact for a card transfer, out of the deck, CONTROLLER = the thief, then the normal add-to-hand
    /// step (ShowEntity for the hand, or a burn to the thief's graveyard when the hand is full).
    /// </summary>
    public static class DuelsCardMoves
    {
        /// <summary>0.19: shuffles `count` new copies of `cardId` into the OPPONENT's deck (Bombs, Imp-formants). Each card is
        /// created outside any zone (owned by the opponent, created by `source`) and handed straight to the engine's
        /// Generic.ShuffleIntoDeck, which since SoloStone 0.2.0 presents generated shuffles itself in the retail shape
        /// (PowerHistory.GeneratedShuffle: ReuseFX_Generic_SpawnToDeck_NoFX_CardFromScript_Super around the card's DECK
        /// FULL_ENTITY + META TARGET, consecutive shuffles joined). 0.13-0.18 used AddCardTo inside an extra target-less
        /// Duels sub-spell, which nested a second, empty effect around it.</summary>
        public static List<SabberStoneCore.Model.Entities.IPlayable> ShuffleIntoOpponentDeck(Game g, SabberStoneCore.Model.Entities.Controller c, SabberStoneCore.Model.Entities.IPlayable source, string cardId, int count)
        {
            var made = new List<SabberStoneCore.Model.Entities.IPlayable>();
            var opponent = c.Opponent;
            for (int i = 0; i < count; i++)
            {
                var card = Content.TaskRunner.CreateLoose(opponent, cardId);
                card[GameTag.CREATOR] = source.Id;
                card[GameTag.DISPLAYED_CREATOR] = source.Id;
                Generic.ShuffleIntoDeck(opponent, source, card, true);
                made.Add(card);
            }
            return made;
        }

        private static PropertyInfo factsProp;
        private static MethodInfo transfer;

        private static IDisposable TransferFact(Game game, IPlayable card, int fromController, IEntity source)
        {
            try
            {
                if (factsProp == null) factsProp = typeof(Game).GetProperty("Facts", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                var facts = factsProp == null ? null : factsProp.GetValue(game, null);
                if (facts == null) return null;
                if (transfer == null) transfer = facts.GetType().GetMethod("CardTransfer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                return transfer == null ? null : transfer.Invoke(facts, new object[] { card, fromController, Zone.DECK, source }) as IDisposable;
            }
            catch (Exception) { return null; }
        }

        public static int ZoneMoves;

        /// <summary>Returns true when the card is now in the thief's hand (false: it was burned, hand full).</summary>
        public static bool StealFromDeck(Game game, Controller thief, IPlayable card, IEntity source)
        {
            var victim = thief.Opponent;
            if (card == null || card.Zone != victim.DeckZone) return false;
            using (TransferFact(game, card, victim.Id, source))
            {
                // Retail (Ritual of Famine, 2026-10-22 log): META_DATA CONTROLLER_AND_ZONE_CHANGE (18) with Info
                // [entity, from controller, to controller, from zone, to zone] right before the CONTROLLER change; the
                // client's ZoneMgr.AddServerZoneChanges merges both into one move from the OPPONENT's deck to the thief's
                // hand. Without it the client first puts the card in the thief's own deck and then draws it from there.
                if (game.History)
                    game.PowerHistory.Add(new SabberStoneCore.Kettle.PowerHistoryMetaData
                    {
                        Type = MetaDataType.CONTROLLER_AND_ZONE_CHANGE, Data = 0,
                        Info = new System.Collections.Generic.List<int> { card.Id, victim.PlayerId, thief.PlayerId, (int)Zone.DECK, (int)(thief.HandZone.IsFull ? Zone.GRAVEYARD : Zone.HAND) }
                    });
                ZoneMoves++;
                victim.DeckZone.Remove(card);
                card.Controller = thief;
                card[GameTag.CONTROLLER] = thief.PlayerId;
                return Generic.AddHandPhase(thief, card);
            }
        }
    }
}
