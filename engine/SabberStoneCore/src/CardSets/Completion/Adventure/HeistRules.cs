// SPDX-License-Identifier: AGPL-3.0-only
// The Dalaran Heist: the card rules the adventure service calls when it sets up a game. Adapted from OpenHS Server (Renovice),
// Actions/DalaranHeistGroup2.cs (ActivateStartingHeroPower).
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Completion
{
    /// <summary>Card rules of the adventure that the adventure service (engine/SabberStoneCore/src/Adventure) calls.</summary>
    public static class HeistRules
    {
        internal static void SucceedRatKing(Controller owner)
        {
            if (!owner.Hero.ToBeDestroyed || owner.PlayState == PlayState.CONCEDED || owner.Game.State == State.COMPLETE) return;
            var heir = owner.BoardZone.Where(m => m.Card.Id == "DALA_BOSS_30t" && !m.IsSilenced && !m.Untouchable && !m.IsDead)
                .OrderBy(m => m.OrderOfPlay).FirstOrDefault();
            if (heir == null) return;
            int health = heir.Health;
            Generic.RemoveMinionFromGame(heir);
            var hero = owner.Hero;
            hero.ToBeDestroyed = false;
            if (health > hero.BaseHealth) hero.BaseHealth = health;
            hero.Damage = hero.BaseHealth - health;
            owner.PlayState = PlayState.PLAYING;
        }

        /// <summary>
        /// A player's Hero Power works from the moment it is theirs: its trigger and its aura are switched on. The adventure calls this
        /// for both players once the heroes and Hero Powers of a game are set (a boss's Passive Hero Power: The Feast, Street Smarts,
        /// Blessing of Elune…). Once only: a second call does nothing.
        /// </summary>
        public static void ActivateHeroPower(Controller c)
        {
            // The hero's own trigger too: Bob's Tavern runs on its host's hero card (DALA_BOSS_99h / 98h).
            Hero hero = c?.Hero;
            if (hero != null && hero.ActivatedTrigger == null) hero.Card.Power?.Trigger?.Activate(hero);
            HeroPower power = c?.Hero?.HeroPower;
            if (power == null) return;
            if (power.ActivatedTrigger == null) power.Power?.Trigger?.Activate(power);
            if (power.OngoingEffect == null) power.Power?.Aura?.Activate(power);
            c.Game.AuraUpdate();
        }

        /// <summary>Bob's Tavern: the player facing the tavern's host draws no card at the start of the turn (Game.MainDraw).</summary>
        public static bool TavernSkipsDraw(Controller c) => IsTavernHost(c?.Opponent?.Hero?.Card);

        /// <summary>A tavern's host: Bartender Bob and Bartendotron (the Dalaran Heist), Bazaar Bob (Tombs of Terror).</summary>
        public static bool IsTavernHost(Card hero) =>
            hero != null && (hero.Id == "DALA_BOSS_99h" || hero.Id == "DALA_BOSS_98h" || hero.Id == "ULDA_BOSS_99h");

        /// <summary>"Start of Game: Draw this" (Tombs of Terror's treasures: Zephrys's Lamp, Sack of Lamps, Hearthstone, Academic
        /// Research, Tracking Device): the adventure draws the card after the mulligan. The other Start of Game cards (Genn, Baku)
        /// carry the same START_OF_GAME tag and are not drawn, so the cards are named.</summary>
        public static bool DrawnAtStartOfGame(Card card) => card != null && card[Enums.GameTag.START_OF_GAME] != 0 &&
            (card.Id == "ULDA_013" || card.Id == "ULDA_040" || card.Id == "ULDA_111" || card.Id == "ULDA_302" || card.Id == "ULDA_407");

        /// <summary>Tombs of Terror, Brann's Dino Tracking (ULDA_Brann_HP3): "At the start of your turn, Discover which card you draw."
        /// The turn's draw (Actions/DrawReplacementRules.TryReplaceNormalDraw) becomes the Hero Power's Discover among cards of the
        /// deck; with an empty deck the ordinary draw (Fatigue) stays.</summary>
        internal static bool ReplacesTurnDraw(Controller c)
        {
            HeroPower power = c?.Hero?.HeroPower;
            if (power == null || power.Card.Id != "ULDA_Brann_HP3" || c.DeckZone.IsEmpty || power.Card.Power?.PowerTask == null) return false;
            power.Card.Power.PowerTask.Process(c.Game, c, power, null);
            return true;
        }

        /// <summary>Tombs of Terror's Lucky Spade (its player enchantment ULDA_205e): "After you Discover a card, add 2 copies of it to
        /// your hand. They all cost (2) less." The engine's Discover completion (Actions/DiscoverRealRules.Completed) runs the
        /// enchantment's task with the chosen card.</summary>
        internal static void AfterDiscover(Controller c, IPlayable chosen)
        {
            if (c?.AppliedEnchantments == null || chosen == null) return;
            foreach (Enchantment spade in c.AppliedEnchantments.FindAll(e => e.Card.Id == "ULDA_205e"))
                spade.Card.Power?.PowerTask?.Process(c.Game, c, spade, chosen);
        }

        // The Passive Hero Powers whose card data lacks HIDE_STATS, the tag the engine reads for "can't be used" (many of Tombs of
        // Terror's bosses). Their scripts name them as the definitions load (TombsPassive); a list here, not a field on Card: a Card's
        // members are part of the definition snapshot that history facts store, so a new member would change every recorded state.
        private static System.Collections.Generic.HashSet<string> passiveHeroPowers = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);

        internal static void MarkPassiveHeroPower(Card power)
        {
            if (power == null) return;
            lock (typeof(HeistRules))
                passiveHeroPowers = new System.Collections.Generic.HashSet<string>(passiveHeroPowers, System.StringComparer.Ordinal) { power.Id };
        }

        /// <summary>A Hero Power its script marked as Passive (see <see cref="MarkPassiveHeroPower"/>).</summary>
        public static bool IsPassiveHeroPower(Card power) => power != null && passiveHeroPowers.Contains(power.Id);

        /// <summary>Tombs of Terror's Disks of Swiftness (its player enchantment ULDA_102e on the other player): "Your opponent must
        /// pass their first 2 turns." While it lasts this player can play no card (Actions/PlayLockRules.BlocksPlay).</summary>
        internal static bool MustPassTurn(Controller c) =>
            c?.Opponent?.AppliedEnchantments?.Exists(e => e.Card.Id == "ULDA_102e") == true;

        /// <summary>The player's Hero Power becomes <paramref name="heroPower"/>, working at once (its trigger and aura on).</summary>
        public static HeroPower ReplaceHeroPower(Controller c, IEntity source, Card heroPower)
        {
            if (c == null || heroPower == null) return null;
            HeroPower old = c.Hero?.HeroPower;
            new ReplaceHeroPower(heroPower).Process(c.Game, c, source, null);
            // A replaced Passive Hero Power stops working at once (a Plague Lord changing phase): its trigger and aura go with it.
            if (old != null && old != c.Hero.HeroPower)
            {
                old.ActivatedTrigger?.Remove();
                old.OngoingEffect?.Remove();
            }
            ActivateHeroPower(c);
            return c.Hero.HeroPower;
        }
    }
}
