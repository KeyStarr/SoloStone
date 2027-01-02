using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SabberStoneCore.Loader
{
    /// <summary>
    /// The card pools of past points in time: what Standard held (before April 2016, every card there was) after each
    /// release from Curse of Naxxramas to Darkmoon Races. Membership only: a card keeps its current cost, stats and text.
    /// The launch cards alone are the Classic format, which has its own 2014 printings. From Year of the Gryphon on, the
    /// yearly Core set replaced Basic and Classic; those lists are not in this catalog.
    /// Lives in SabberStoneCore.Loader so it never enters SnapshotSchema's namespace-discovered type table.
    /// </summary>
    public static class EraCatalog
    {
        public sealed class Era
        {
            /// <summary>Stable id: saves, decks and snapshots name an era by it. Never reuse or rename one.</summary>
            public string Id { get; }
            public string Name { get; }
            /// <summary>Release date of the newest set, yyyy-MM (orders the eras; the day is not recorded).</summary>
            public string Released { get; }
            /// <summary>Card set ids besides Basic and Classic, oldest first; the last is the newest set.</summary>
            public IReadOnlyList<int> Sets { get; }
            public int Index { get; }
            internal Era(int index, string id, string released, string name, int[] sets)
            {
                Index = index; Id = id; Released = released; Name = name; Sets = Array.AsReadOnly(sets);
            }
        }

        private const int Naxx = 12, Gvg = 13, Brm = 14, Tgt = 15, Loe = 20, Og = 21, Kara = 23, Gangs = 25, Ungoro = 27,
            Icecrown = 1001, Kobolds = 1004, Witchwood = 1125, Boomsday = 1127, Rastakhan = 1129, Shadows = 1130,
            Uldum = 1158, Dragons = 1347, Galakrond = 1403, Outland = 1414, Scholomance = 1443, Initiate = 1463,
            Darkmoon = 1466, Legacy = 1635;

        private static readonly Era[] Eras = Build(
            ("naxxramas", "2014-07", "Curse of Naxxramas", new[] { Naxx }),
            ("gvg", "2014-12", "Goblins vs Gnomes", new[] { Naxx, Gvg }),
            ("blackrock", "2015-04", "Blackrock Mountain", new[] { Naxx, Gvg, Brm }),
            ("tournament", "2015-08", "The Grand Tournament", new[] { Naxx, Gvg, Brm, Tgt }),
            ("explorers", "2015-11", "The League of Explorers", new[] { Naxx, Gvg, Brm, Tgt, Loe }),
            // Year of the Kraken: the first Standard year.
            ("old-gods", "2016-04", "Whispers of the Old Gods", new[] { Brm, Tgt, Loe, Og }),
            ("karazhan", "2016-08", "One Night in Karazhan", new[] { Brm, Tgt, Loe, Og, Kara }),
            ("gadgetzan", "2016-12", "Mean Streets of Gadgetzan", new[] { Brm, Tgt, Loe, Og, Kara, Gangs }),
            // Year of the Mammoth.
            ("ungoro", "2017-04", "Journey to Un'Goro", new[] { Og, Kara, Gangs, Ungoro }),
            ("frozen-throne", "2017-08", "Knights of the Frozen Throne", new[] { Og, Kara, Gangs, Ungoro, Icecrown }),
            ("kobolds", "2017-12", "Kobolds & Catacombs", new[] { Og, Kara, Gangs, Ungoro, Icecrown, Kobolds }),
            // Year of the Raven.
            ("witchwood", "2018-04", "The Witchwood", new[] { Ungoro, Icecrown, Kobolds, Witchwood }),
            ("boomsday", "2018-08", "The Boomsday Project", new[] { Ungoro, Icecrown, Kobolds, Witchwood, Boomsday }),
            ("rastakhan", "2018-12", "Rastakhan's Rumble", new[] { Ungoro, Icecrown, Kobolds, Witchwood, Boomsday, Rastakhan }),
            // Year of the Dragon.
            ("shadows", "2019-04", "Rise of Shadows", new[] { Witchwood, Boomsday, Rastakhan, Shadows }),
            ("uldum", "2019-08", "Saviors of Uldum", new[] { Witchwood, Boomsday, Rastakhan, Shadows, Uldum }),
            ("dragons", "2019-12", "Descent of Dragons", new[] { Witchwood, Boomsday, Rastakhan, Shadows, Uldum, Dragons }),
            ("awakening", "2020-01", "Galakrond's Awakening", new[] { Witchwood, Boomsday, Rastakhan, Shadows, Uldum, Dragons, Galakrond }),
            // Year of the Phoenix: Demon Hunter arrives.
            ("outland", "2020-04", "Ashes of Outland", new[] { Shadows, Uldum, Dragons, Galakrond, Initiate, Outland }),
            ("scholomance", "2020-08", "Scholomance Academy", new[] { Shadows, Uldum, Dragons, Galakrond, Initiate, Outland, Scholomance }),
            // Darkmoon Races shares the Darkmoon Faire's set id, so the two are one era.
            ("darkmoon", "2021-01", "Madness at the Darkmoon Faire", new[] { Shadows, Uldum, Dragons, Galakrond, Initiate, Outland, Scholomance, Darkmoon }));

        // Basic and Classic changed four times after launch. Each card's first or last era by id; every other card of the
        // two sets (and of the Hall of Fame set they later moved to) belongs to every era. Dates: hearthstone.wiki.gg,
        // Hall of Fame, Basic, and the cards' own pages. A change between two releases counts from the next era.
        private static readonly Dictionary<string, string> Joined = Table(
            ("rastakhan", "EX1_179 EX1_180 EX1_181 EX1_182"),                                                   // 2018-11-05
            ("uldum", "EX1_183 EX1_184 EX1_185 EX1_186 EX1_187 EX1_188 EX1_189 EX1_190 EX1_191 EX1_192"),        // 2019-07-01
            ("outland", "EX1_193 EX1_194 EX1_195 EX1_196 EX1_197 EX1_198 "                                       // 2020-03-26
                + "BT_035 BT_036 BT_142 BT_235 BT_323 BT_352 BT_495 BT_512 BT_740 BT_921"));
        private static readonly Dictionary<string, string> Left = Table(
            ("ungoro", "EX1_128 CS2_031 EX1_316 EX1_284 EX1_298 EX1_016 NEW1_016 EX1_062 EX1_112 PRO_001"),      // 2017-04
            ("witchwood", "EX1_295 EX1_050 EX1_620"),                                                           // 2018-04
            ("shadows", "EX1_161 EX1_310 EX1_349 GIL_130 GIL_530 GIL_692 GIL_826 GIL_837 GIL_838"),              // 2019-04
            ("uldum", "DS1_233 NEW1_004"),                                                                      // 2019-07-01
            ("outland", "EX1_007 EX1_048 EX1_085 EX1_105 EX1_116 EX1_591 EX1_624 EX1_625 EX1_350 CS2_236 CS2_235")); // 2020-03-26
        // The Witchwood's odd/even cards sit in the Hall of Fame set too: theirs is the Witchwood's start, not launch.
        private static readonly HashSet<string> WitchwoodHallOfFame = new HashSet<string>(
            new[] { "GIL_130", "GIL_530", "GIL_692", "GIL_826", "GIL_837", "GIL_838" }, StringComparer.Ordinal);

        public static IReadOnlyList<Era> All { get; } = Array.AsReadOnly(Eras);

        public static Era Find(string id) => id == null ? null : Eras.FirstOrDefault(e => e.Id == id);

        private static readonly Dictionary<string, Lazy<IReadOnlyList<Card>>> CardsByEra = Eras.ToDictionary(e => e.Id,
            e => new Lazy<IReadOnlyList<Card>>(() => Array.AsReadOnly(
                Cards.All.Where(c => Contains(e, c)).OrderBy(c => c.AssetId).ToArray())), StringComparer.Ordinal);
        private static readonly Dictionary<string, Lazy<HashSet<string>>> IdsByEra = Eras.ToDictionary(e => e.Id,
            e => new Lazy<HashSet<string>>(() => new HashSet<string>(CardsByEra[e.Id].Value.Select(c => c.Id), StringComparer.Ordinal)),
            StringComparer.Ordinal);

        /// <summary>Every collectible card of the era, by dbf id.</summary>
        public static IReadOnlyList<Card> CardsOf(string eraId) => CardsByEra[Required(eraId).Id].Value;

        /// <summary>What had already left Standard by then: cards of earlier eras that this one no longer holds.</summary>
        public static IReadOnlyList<Card> PastOf(string eraId)
        {
            var era = Required(eraId);
            return Eras.Take(era.Index).SelectMany(earlier => CardsOf(earlier.Id)).Distinct().Where(card => !IsLegal(era.Id, card.Id))
                .OrderBy(card => card.AssetId).ToArray();
        }

        public static bool IsLegal(string eraId, string cardId) => cardId != null && IdsByEra[Required(eraId).Id].Value.Contains(cardId);

        private const string CorePrefix = "CORE_";

        /// <summary>What a player's deck may hold: the era's cards, and their free Core set printings where those play the same
        /// (Lord Jaraxxus became another card).</summary>
        public static bool IsPlayable(string eraId, string cardId)
        {
            if (IsLegal(eraId, cardId)) return true;
            if (cardId == null || !cardId.StartsWith(CorePrefix, StringComparison.OrdinalIgnoreCase)) return false;
            string original = cardId.Substring(CorePrefix.Length);
            if (!IsLegal(eraId, original)) return false;
            Card core = Cards.FromId(cardId), old = Cards.FromId(original);
            return core.Cost == old.Cost && core.ATK == old.ATK && core.Type == old.Type && core.Class == old.Class;
        }

        /// <summary>Demon Hunter joined with Ashes of Outland; Death Knight is in no era here.</summary>
        public static bool HasClass(string eraId, CardClass cardClass)
        {
            var era = Required(eraId);
            if (cardClass == CardClass.DEMONHUNTER) return era.Index >= Find("outland").Index;
            return cardClass >= CardClass.DRUID && cardClass <= CardClass.WARRIOR;
        }

        public static Era Required(string id) => Find(id) ?? throw new ArgumentException("Unknown era: " + id, nameof(id));

        private static bool Contains(Era era, Card card)
        {
            if (!Cards.IsFormatLegal(card, FormatType.FT_WILD)) return false;
            int set = (int)card.Set;
            if (Left.TryGetValue(card.Id, out string left) && era.Index >= Find(left).Index) return false;
            if (WitchwoodHallOfFame.Contains(card.Id)) return era.Sets.Contains(Witchwood);
            if (Joined.TryGetValue(card.Id, out string joined)) return era.Index >= Find(joined).Index;
            // Legacy holds later additions only; the ones these eras know are in Joined.
            if (set == Legacy) return false;
            return card.Set == CardSet.CORE || card.Set == CardSet.EXPERT1 || card.Set == CardSet.HOF || era.Sets.Contains(set);
        }

        private static Era[] Build(params (string Id, string Released, string Name, int[] Sets)[] rows) =>
            rows.Select((r, i) => new Era(i, r.Id, r.Released, r.Name, r.Sets)).ToArray();

        private static Dictionary<string, string> Table(params (string Era, string Ids)[] rows) =>
            rows.SelectMany(r => r.Ids.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(id => (id, r.Era)))
                .ToDictionary(p => p.id, p => p.Era, StringComparer.Ordinal);
    }
}
