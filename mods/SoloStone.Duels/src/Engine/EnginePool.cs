using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Engine
{
    using Card = SabberStoneCore.Model.Card;
    using Zone = SabberStoneCore.Enums.Zone;
    using Game = SabberStoneCore.Model.Game;

    /// <summary>Builds the engine-independent Duels card pool from the engine's own card data and Standard list.</summary>
    public static class EnginePool
    {
        public static readonly CardClass[] DeckClasses = { CardClass.DEATHKNIGHT, CardClass.DEMONHUNTER, CardClass.DRUID, CardClass.HUNTER,
            CardClass.MAGE, CardClass.PALADIN, CardClass.PRIEST, CardClass.ROGUE, CardClass.SHAMAN, CardClass.WARLOCK, CardClass.WARRIOR };

        private static readonly Dictionary<GameTag, string> Keywords = new Dictionary<GameTag, string>
        {
            { GameTag.BATTLECRY, "BATTLECRY" }, { GameTag.DEATHRATTLE, "DEATHRATTLE" }, { GameTag.TAUNT, "TAUNT" }, { GameTag.RUSH, "RUSH" },
            { GameTag.DIVINE_SHIELD, "DIVINE_SHIELD" }, { GameTag.SPELLPOWER, "SPELLPOWER" }, { GameTag.SECRET, "SECRET" },
            { GameTag.DISCOVER, "DISCOVER" }, { GameTag.LIFESTEAL, "LIFESTEAL" }, { GameTag.COMBO, "COMBO" }, { GameTag.OVERLOAD, "OVERLOAD" },
            { GameTag.CHOOSE_ONE, "CHOOSE_ONE" }, { GameTag.FREEZE, "FREEZE" }, { GameTag.POISONOUS, "POISONOUS" },
            { GameTag.WINDFURY, "WINDFURY" }, { GameTag.STEALTH, "STEALTH" }, { GameTag.REBORN, "REBORN" }
        };

        private static readonly string[] Schools = { "", "ARCANE", "FIRE", "FROST", "NATURE", "HOLY", "SHADOW", "FEL" };

        public static CardPool Build(DuelsFormat format)
        {
            var standard = new HashSet<string>(SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds, StringComparer.Ordinal);
            var extra = ExtraSets.Select(standard);   // 0.32: TITANS, Badlands, March of the Lich King (config Rules.ExtraSets)
            var list = new List<PoolCard>();
            foreach (var card in Cards.All)
            {
                if (card == null || !card.Collectible) continue;
                if (card.Id.StartsWith("PVPDR", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(Describe(card, standard.Contains(card.Id) || extra.Contains(card.Id)));
            }
            var pool = new CardPool(list, format);
            // 0.16: the engine's own rune rule (component-wise maxima) for every Duels deck check
            pool.RuneCounter = ids =>
            {
                var runes = SabberStoneCore.Actions.RuneRules.FromCards(ids.Select(id => Cards.FromId(id)));
                return new[] { runes.Blood, runes.Frost, runes.Unholy };
            };
            // Cards whose deckbuilding needs a sideboard selection (Beatrix, Underbelly) make the engine refuse the whole
            // deck without one ("Missing sideboard selections"); Duels decks have no sideboard, so they are never offered.
            foreach (var c in list)
                if (SabberStoneCore.Actions.DeckbuildingRules.HasSideboard(c.Id) && !pool.Format.Deny.Contains(c.Id))
                    pool.Format.AddDeny(c.Id, "needs a deckbuilding sideboard selection (Duels decks have none)");
            // 0.19: Fabled packages follow the engine's FabledRules; cards that change the deck size (tag 997, e.g.
            // Timethief Rafaam's "Fabled+": 40 cards with 10 Rafaams) cannot exist in a 15-card Duels deck.
            pool.FabledBundle = id => SabberStoneCore.Actions.FabledRules.Bundle(id).ToList();
            pool.FabledErrors = ids => SabberStoneCore.Actions.FabledRules.DeckErrors(ids).ToList();
            foreach (var c in list)
            {
                if (pool.Format.Deny.Contains(c.Id)) continue;
                Card engineCard = null;
                try { engineCard = Cards.FromId(c.Id); } catch (Exception) { }
                if (engineCard != null && engineCard[(GameTag)997] > 0)
                    pool.Format.AddDeny(c.Id, "changes the deck size to " + engineCard[(GameTag)997] + " (Duels decks have 15 cards)");
            }
            foreach (var cls in DeckClasses)
            {
                try
                {
                    var hero = Cards.HeroCard(cls);
                    if (hero != null) pool.ClassHeroes[cls.ToString()] = hero.Id;
                }
                catch (Exception) { }
            }
            return pool;
        }

        public static PoolCard Describe(Card card, bool standardLegal)
        {
            var c = new PoolCard
            {
                Id = card.Id,
                Name = card.Name,
                Text = ExtraSets.TextOf(card),
                Class = card.Class.ToString(),
                Cost = card.Cost, Attack = card.ATK, Health = card.Health,
                Type = card.Type.ToString(),
                Rarity = card.Rarity.ToString(),
                StandardLegal = standardLegal,
                Implemented = card.Implemented,
                Collectible = card.Collectible,
                Set = card.Set.ToString(),
                IsQuest = card.IsQuest || card[(GameTag)462] > 0 || card[(GameTag)1725] > 0 || card[(GameTag)1993] > 0
            };
            int school = card[GameTag.SPELL_SCHOOL];
            if (school > 0 && school < Schools.Length) c.SpellSchool = Schools[school];
            foreach (Race race in Enum.GetValues(typeof(Race)))
            {
                if (race == Race.INVALID || race == Race.BLANK || race == Race.ALL) continue;
                try { if (card.IsRace(race) && !c.Races.Contains(race.ToString())) c.Races.Add(race.ToString()); } catch (Exception) { }
            }
            foreach (var kv in Keywords) if (card[kv.Key] != 0) c.Keywords.Add(kv.Value);
            c.RuneBlood = card[GameTag.COST_BLOOD]; c.RuneFrost = card[GameTag.COST_FROST]; c.RuneUnholy = card[GameTag.COST_UNHOLY];
            foreach (var cls in DeckClasses)
                if (CardClassRules.IsAllowedInDeck(card, cls)) c.AllowedFor.Add(cls.ToString());
            foreach (var m in MechanicsOf(card)) c.Mechanics.Add(m);
            return c;
        }

        private static readonly System.Text.RegularExpressions.Regex DiscoverMinion = new System.Text.RegularExpressions.Regex(
            @"discover</b>\s*(a|an|one|two|three)?\s*[^.<]*?(minion|beast|dragon|demon|murloc|pirate|elemental|mech|naga|undead|totem|draenei|legendary)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

        private static readonly System.Text.RegularExpressions.Regex CopyOpponent = new System.Text.RegularExpressions.Regex(
            @"(cop(y|ies)\b[^.]{0,60}\b(opponent|enemy)|(opponent|enemy)[^.]{0,60}\bcop(y|ies)\b)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

        private static bool Bold(string text, string keyword)
        {
            return text.IndexOf("<b>" + keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>0.26: mechanics a card itself uses, from engine tags and the bold keyword of its own ability (see PoolCard.Mechanics).
        /// Also used for Hero Powers and treasures (sources of a run's mechanics).</summary>
        public static HashSet<string> MechanicsOf(Card card)
        {
            var m = new HashSet<string>(StringComparer.Ordinal);
            if (card == null) return m;
            string t = ExtraSets.TextOf(card);
            if (Bold(t, "Kindred")) m.Add("kindred");
            if (Bold(t, "Herald")) m.Add("herald");
            if (Bold(t, "Shatter")) m.Add("shatter");
            if (Bold(t, "Colossal")) m.Add("colossal");
            if (Bold(t, "Assemble")) m.Add("assemble");
            // 0.29.3: the engine's own Imbue consumer test (ImbueRules.IsConsumer), not only the keyword text
            if (Bold(t, "Imbue") || SabberStoneCore.Actions.ImbueRules.IsConsumer(card)) m.Add("imbue");
            if (Bold(t, "Dark Gift")) m.Add("darkgift");
            if (Bold(t, "Dredge")) m.Add("dredge");
            if (Bold(t, "Bribe")) m.Add("bribe");
            if (card[GameTag.PREPARE] > 0 || Bold(t, "Prepare")) m.Add("prepare");
            if (card[GameTag.PREPARE] > 0) m.Add("prepare_self");   // 0.28: has Prepare itself (not a card that grants it)
            if (card.Type == CardType.MINION) m.Add("minion");
            try { if (SabberStoneCore.Actions.EitherSideRules.Supports(card)) m.Add("disguised"); } catch (Exception) { }
            if (System.Text.RegularExpressions.Regex.IsMatch(t ?? "", @"\brandom(ly)?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) m.Add("random");
            if (card[GameTag.REWIND] > 0 || Bold(t, "Rewind")) m.Add("rewind");
            if (card[GameTag.CHOOSE_ONE] > 0 || Bold(t, "Choose One")) m.Add("chooseone");
            if (card[GameTag.DISCOVER] > 0 || Bold(t, "Discover")) m.Add("discover");
            if (m.Contains("discover") && DiscoverMinion.IsMatch(t)) m.Add("discover_minion");
            if (card[GameTag.CORPSE_SPENDER] > 0) m.Add("corpse_spend");
            if (card[GameTag.SECRET] > 0) m.Add("secret");
            if (card.IsQuest || card[GameTag.QUEST] > 0) m.Add("quest");
            try { if (FabledRules.IsFabled(card.Id)) m.Add("fabled"); } catch (Exception) { }
            try { if (OldGodRules.Catalog(card.Id).Length > 0) m.Add("oldgod"); } catch (Exception) { }
            // 0.26.1: a Quest the engine can complete (QuestDefinition) and whether its reward is a card
            try
            {
                SabberStoneCore.Model.QuestDefinition qd;
                if (m.Contains("quest") && SabberStoneCore.Model.QuestDefinition.TryGet(card.AssetId, out qd))
                {
                    m.Add("quest_def");
                    if (qd.RewardKind == SabberStoneCore.Model.QuestRewardKind.CardToHand && !string.IsNullOrEmpty(qd.RewardCardId)) m.Add("quest_card");
                }
            }
            catch (Exception) { }
            // a card that copies an opponent's card (its own effect text)
            string plainText = System.Text.RegularExpressions.Regex.Replace(t, "<[^>]+>", "");
            if (CopyOpponent.IsMatch(plainText)) m.Add("copy_opponent");
            return m;
        }

        /// <summary>Mechanics of any card id the engine knows (Hero Powers, treasures); empty for unknown ids.</summary>
        public static HashSet<string> MechanicsOfId(string id)
        {
            Card c = null;
            try { c = string.IsNullOrEmpty(id) ? null : Cards.FromId(id); } catch (Exception) { }
            return MechanicsOf(c);
        }

        /// <summary>Deck classes a Duels hero may use, from its client CLASS and MULTIPLE_CLASSES tags.</summary>
        public static List<string> HeroClasses(CatalogCard hero)
        {
            var result = new List<string>();
            if (hero == null) return result;
            int multi = hero.Tag(476);   // MULTIPLE_CLASSES: bit (classId - 1)
            for (int cls = 1; cls <= 14; cls++)
                if ((multi & (1 << (cls - 1))) != 0) AddClass(result, cls);
            if (result.Count == 0) AddClass(result, hero.CardClass);
            return result;
        }

        private static void AddClass(List<string> list, int classId)
        {
            string name = Enum.IsDefined(typeof(CardClass), classId) ? ((CardClass)classId).ToString() : "NEUTRAL";
            if (!list.Contains(name)) list.Add(name);
        }
    }
}
