using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SoloStoneMods.Duels.Engine
{
    using Card = SabberStoneCore.Model.Card;
    using Game = SabberStoneCore.Model.Game;

    /// <summary>
    /// 0.12: the one card pool every Duels "random card" effect draws from (user ruling 2026-11-14: SoloStone Duels uses
    /// the configured modern Standard pool; Connections handed out Wild minions because Duels matches run as FT_WILD and
    /// the generators asked the engine for the match format's cards).
    ///
    /// A card is a generation candidate when it is:
    ///  - in SoloStone's installed Standard list (StandardSets.CollectibleIds, the same baseline as the Duels deck pool),
    ///  - collectible (tokens and Duels-only cards are never random results; fixed signature tokens are named by their
    ///    scripts directly and do not go through this pool),
    ///  - implemented in the engine (Card.Implemented) and shown (not HideStat), not a hero portrait,
    ///  - not on the Duels deny list (data\duels-denylist.tsv, also applied to decks and buckets).
    /// Any class unless a query restricts it: starting-deck class rules are a different thing and are not applied here.
    /// Results are ordered by card id, so a seeded game picks the same card every time.
    /// </summary>
    public static class DuelsGenerationPool
    {
        private static readonly HashSet<string> deny = new HashSet<string>(StringComparer.Ordinal);
        private static List<Card> all;

        /// <summary>Test hook: replaces the candidate list (null = the real pool). Used to prove the empty-pool behaviour.</summary>
        public static List<Card> Override;

        /// <summary>Sets the Duels deny list (plugin start, tests). Clears the cache.</summary>
        public static void Configure(IEnumerable<string> denied)
        {
            deny.Clear();
            if (denied != null) foreach (var id in denied) if (!string.IsNullOrEmpty(id)) deny.Add(id);
            all = null;
        }

        /// <summary>Why a card is not a generation candidate; null when it is.</summary>
        public static string Ineligible(Card card)
        {
            if (card == null) return "unknown card";
            if (!card.Collectible) return "not collectible";
            if (card.Id.StartsWith("PVPDR", StringComparison.OrdinalIgnoreCase)) return "Duels-only card";
            if (!Standard.Contains(card.Id)) return "not in SoloStone Standard";
            if (!card.Implemented) return "not implemented in the engine";
            if (card.HideStat) return "hidden card";
            if (card.Type == CardType.HERO && card.Cost == 0) return "hero portrait";
            if (deny.Contains(card.Id)) return "Duels deny list";
            string why = NotGeneratable(card);
            if (why != null) return why;
            return null;
        }

        /// <summary>Client tags: QUEST 462, QUESTLINE 1725, QUESTLINE_PART 1993 (names from the client's GAME_TAG enum).</summary>
        public const int QuestTag = 462, QuestlineTag = 1725, QuestlinePartTag = 1993;

        /// <summary>0.17: cards that ordinary random generation never offers in Hearthstone, by card metadata (never by name):
        /// Quests (engine Card.IsQuest / client QUEST tag) and Questlines (QUESTLINE / QUESTLINE_PART). Only the GENERATION pool
        /// uses this: a Quest stays legal in a Duels deck (CardPool), can be drawn, and explicit effects that name or copy a
        /// specific card are unaffected. (The engine's Card.ExcludeFromLegacyRandomPools is NOT used: it is set on most modern
        /// Standard cards for the engine's legacy pools, and using it emptied Duels pools - measured in 0.17.)</summary>
        public static string NotGeneratable(Card card)
        {
            if (card == null) return "unknown card";
            if (card.IsQuest || card[(GameTag)QuestTag] != 0) return "Quest (never a random result)";
            if (card[(GameTag)QuestlineTag] != 0 || card[(GameTag)QuestlinePartTag] != 0) return "Questline (never a random result)";
            return null;
        }

        private static HashSet<string> standard;
        private static HashSet<string> Standard
        {
            get
            {
                if (standard == null) standard = new HashSet<string>(SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds, StringComparer.Ordinal);
                return standard;
            }
        }

        /// <summary>Every generation candidate, ordered by id.</summary>
        public static List<Card> All()
        {
            if (Override != null) return Override;
            if (all == null)
                all = Cards.All.Where(c => c != null && Ineligible(c) == null).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
            return all;
        }

        /// <summary>Candidates of one card type; cost &lt; 0 = any cost; race INVALID = any; extra = further filter.</summary>
        public static List<Card> Query(CardType type, int cost = -1, Race race = Race.INVALID, Func<Card, bool> extra = null)
        {
            return All().Where(c => c.Type == type && (cost < 0 || c.Cost == cost) && (race == Race.INVALID || c.IsRace(race))
                && (extra == null || extra(c))).ToList();
        }

        public static List<Card> Minions(int cost = -1) { return Query(CardType.MINION, cost); }
        public static List<Card> Beasts(int cost = -1) { return Query(CardType.MINION, cost, Race.BEAST); }
        public static List<Card> Spells(Func<Card, bool> extra = null) { return Query(CardType.SPELL, -1, Race.INVALID, extra); }

        /// <summary>Class rule for effects that say "your class": neutral or the controller's class.</summary>
        public static bool NeutralOrClass(Card c, CardClass cls) { return c.Class == CardClass.NEUTRAL || c.Class == cls; }

        /// <summary>One card at random with the game's own random source (null when the list is empty).</summary>
        public static Card Pick(Game game, IList<Card> list)
        {
            if (list == null || list.Count == 0) return null;
            return list[Content.TaskRunner.Next(game, list.Count)];
        }
    }
}
