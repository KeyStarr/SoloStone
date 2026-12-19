using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One "(Improves during run)" card: its @ value at each upgrade stage.</summary>
    public sealed class TreasureUpgrade
    {
        public string CardId;
        public string Meaning;      // what @ is, e.g. "Blessings cast"
        public int[] Values;        // value at level 0, 1, 2, ... (the last value holds for every later level)
    }

    /// <summary>
    /// "(Improves during run)" Signature Treasures (0.8; levels by completed matches since 0.34.0). The card's @
    /// (TAG_SCRIPT_DATA_NUM_1) depends ONLY on how many matches that run has completed (wins + losses), so it needs no
    /// extra save data: a run that is saved, resumed or reloaded has the same record and therefore the same level and
    /// values, for the player and for an AI opponent (its own simulated record) alike. Nothing global is changed: the match
    /// gives the values to the entities of that one game (Engine.DuelsUpgradeHooks) and the Duels screens show them in
    /// the card text while that run is open (Plugin.DuelsCardText). Both read this one service.
    ///
    /// LEVELS (0.34.0, the user's schedule): level 0 at the start; level 1 after 2 completed matches, 2 after 4, 3 after 5,
    /// 4 after 7, 5 after 9, 6 after 11, 7 after 13 (config Rules.ImproveAfterMatches). A run ends at 12 wins or 3 losses,
    /// i.e. after at most 14 matches, so level 7 is reachable only by a run with 13 completed matches (12-1 is the end,
    /// 11-2 plays its 14th match at level 7). The original schedule was server data: the client DBF holds only the level-0
    /// value (TAG_SCRIPT_DATA_NUM_1: 1 for every improving treasure, 0 for Yogg-tastic Tasties) and no public source
    /// documents it. Per level the value grows by the card's step (+1 for every card; community reports of the original:
    /// "all three effects improve by 1"). ASSUMPTION documented in docs\35-upgrading-treasures.md.
    /// </summary>
    public sealed class DuelsTreasureUpgradeService
    {
        /// <summary>Completed matches after which the next level starts (levels 1..7).</summary>
        public static readonly int[] DefaultThresholds = { 2, 4, 5, 7, 9, 11, 13 };
        public const string DefaultThresholdText = "2,4,5,7,9,11,13";

        private readonly Dictionary<string, TreasureUpgrade> table = new Dictionary<string, TreasureUpgrade>(StringComparer.Ordinal);
        private int[] thresholds = (int[])DefaultThresholds.Clone();

        /// <summary>Completed matches at which the next level starts, ascending.</summary>
        public IList<int> Thresholds { get { return thresholds; } }

        /// <summary>The highest level (= number of thresholds).</summary>
        public int MaxLevel { get { return thresholds.Length; } }

        /// <summary>Values for levels 0..levels: base, base+step, ... (the default ladder of every improving treasure).</summary>
        public static int[] Ladder(int baseValue, int step, int levels)
        {
            var v = new int[Math.Max(0, levels) + 1];
            for (int i = 0; i < v.Length; i++) v[i] = baseValue + step * i;
            return v;
        }

        public static int[] Ladder(int baseValue) { return Ladder(baseValue, 1, DefaultThresholds.Length); }

        public void SetThresholds(IEnumerable<int> matches)
        {
            var list = (matches ?? new int[0]).Where(w => w > 0).Distinct().OrderBy(w => w).ToArray();
            thresholds = list.Length == 0 ? (int[])DefaultThresholds.Clone() : list;
        }

        /// <summary>Config text "2,4,5,7,9,11,13" -> thresholds; anything unreadable keeps the default (returns false).</summary>
        public bool SetThresholds(string text)
        {
            var values = new List<int>();
            foreach (var part in (text ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int v;
                if (!int.TryParse(part.Trim(), out v) || v <= 0) { SetThresholds((IEnumerable<int>)null); return false; }
                values.Add(v);
            }
            SetThresholds(values);
            return values.Count > 0;
        }

        public void Define(string cardId, string meaning, params int[] values)
        {
            if (string.IsNullOrEmpty(cardId) || values == null || values.Length == 0) throw new ArgumentException("upgrade for " + cardId);
            table[cardId] = new TreasureUpgrade { CardId = cardId, Meaning = meaning ?? "", Values = (int[])values.Clone() };
        }

        public bool Improves(string cardId) { return cardId != null && table.ContainsKey(cardId); }

        public IEnumerable<TreasureUpgrade> All { get { return table.Values.OrderBy(u => u.CardId, StringComparer.Ordinal); } }

        public TreasureUpgrade Get(string cardId)
        {
            TreasureUpgrade u;
            return cardId != null && table.TryGetValue(cardId, out u) ? u : null;
        }

        /// <summary>THE level calculation (engine values and card text both use it): 0 before the first threshold, 1 from
        /// the first, ... up to MaxLevel.</summary>
        public int Level(int completedMatches)
        {
            int level = 0;
            foreach (int t in thresholds) if (completedMatches >= t) level++;
            return level;
        }

        /// <summary>Older name of Level.</summary>
        public int Stage(int completedMatches) { return Level(completedMatches); }

        /// <summary>Completed matches of a run: wins + losses (the match being played is not completed yet).</summary>
        public static int CompletedMatches(RunState run) { return run == null ? 0 : Math.Max(0, run.Wins) + Math.Max(0, run.Losses); }

        /// <summary>Completed matches of the AI opponent's run: a virtual opponent's own simulated record; the legacy
        /// generator's opponent is a run at the player's record.</summary>
        public static int CompletedMatches(OpponentSetup opponent, int playerMatches)
        {
            if (opponent == null || string.IsNullOrEmpty(opponent.VirtualPlayerId)) return Math.Max(0, playerMatches);
            return Math.Max(0, opponent.SimWins) + Math.Max(0, opponent.SimLosses);
        }

        /// <summary>The card's @ at a level; 0 for a card that does not improve.</summary>
        public int ValueAtLevel(string cardId, int level)
        {
            var u = Get(cardId);
            if (u == null) return 0;
            return u.Values[Math.Max(0, Math.Min(level, u.Values.Length - 1))];
        }

        /// <summary>The card's @ for a run with this many completed matches; 0 for a card that does not improve.</summary>
        public int Value(string cardId, int completedMatches) { return ValueAtLevel(cardId, Level(Math.Max(0, completedMatches))); }

        public int Value(string cardId, RunState run) { return Value(cardId, CompletedMatches(run)); }

        /// <summary>The @ the Duels screens show OUTSIDE a match (Plugin.DuelsCardText): the open run's value for an improving
        /// card; null (the client's own text) without an open run or for any other card. Same calculation as the match.</summary>
        public int? DisplayValue(string cardId, RunState run)
        {
            if (run == null || run.EndKind != null || !Improves(cardId)) return null;
            return Value(cardId, run);
        }

        /// <summary>Every improving card and its value for a run with this many completed matches.</summary>
        public Dictionary<string, int> ValuesFor(int completedMatches)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var u in table.Values) d[u.CardId] = Value(u.CardId, completedMatches);
            return d;
        }

        public string Describe()
        {
            return "levels after " + string.Join(",", thresholds.Select(t => t.ToString()).ToArray()) + " completed matches; "
                + string.Join("; ", All.Select(u => u.CardId + " " + u.Meaning + " " + string.Join("/", u.Values.Select(v => v.ToString()).ToArray())).ToArray());
        }
    }
}
