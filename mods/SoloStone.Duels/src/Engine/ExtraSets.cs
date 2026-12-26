using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Model;

namespace SoloStoneMods.Duels.Engine
{
    using Card = SabberStoneCore.Model.Card;

    /// <summary>
    /// 0.32: expansions outside SoloStone's Standard list that Duels decks, buckets and opponents may use (user decision 2026-11-25):
    /// March of the Lich King, TITANS and Showdown in the Badlands, each with its mini-set, as their own plugins script them.
    /// Standard itself is not changed, and neither are the random effects of Duels cards (DuelsGenerationPool stays Standard).
    /// </summary>
    public static class ExtraSets
    {
        public const int March = 1776, Titans = 1858, Badlands = 1892;
        public static readonly Dictionary<string, int> ByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "MARCH", March }, { "TITANS", Titans }, { "BADLANDS", Badlands }
        };

        /// <summary>Set ids that are admitted (config Rules.ExtraSets). Empty: the Standard list only.</summary>
        public static readonly HashSet<int> Enabled = new HashSet<int>();
        /// <summary>Card ids the last pool admitted beyond Standard.</summary>
        public static readonly HashSet<string> Admitted = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> texts = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>"TITANS,BADLANDS,MARCH" (any order, unknown names are returned).</summary>
        public static List<string> Configure(string names)
        {
            Enabled.Clear();
            var unknown = new List<string>();
            foreach (var raw in (names ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int set;
                if (ByName.TryGetValue(raw.Trim(), out set)) Enabled.Add(set); else unknown.Add(raw.Trim());
            }
            return unknown;
        }

        /// <summary>Expand the all-Standard series query for a Duels deck. An individual set remains selected.</summary>
        public static int[] ExpandSetFilter(int[] selected)
        {
            if (selected == null || selected.Length < 2 || Admitted.Count == 0) return selected;
            return selected.Concat(Enabled).Distinct().ToArray();
        }

        /// <summary>data\expansion-texts.tsv: id TAB client text ("\n" = line break).</summary>
        public static int LoadTexts(string tsv)
        {
            texts.Clear();
            foreach (var raw in (tsv ?? "").Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#' || line.StartsWith("id\t", StringComparison.Ordinal)) continue;
                int tab = line.IndexOf('\t');
                if (tab > 0 && tab < line.Length - 1) texts[line.Substring(0, tab)] = line.Substring(tab + 1).Replace("\\n", "\n");
            }
            return texts.Count;
        }

        /// <summary>The card's own text, or the client's text for a card whose engine definition has none (buckets, treasure
        /// eligibility and opponents read cards by their text).</summary>
        public static string TextOf(Card card)
        {
            if (card == null) return "";
            if (!string.IsNullOrEmpty(card.Text)) return card.Text;
            string t;
            return texts.TryGetValue(card.Id, out t) ? t : card.Text ?? "";
        }

        /// <summary>The admitted cards: collectible, implemented, of an enabled set, and not another print of a card that is already
        /// legal (the Core print stays; a deck must never hold two prints of one card). Same English name and card type = same card,
        /// the engine's own rule (CardIdentity); plugin cards are added after the engine built its links, so names decide here.</summary>
        public static HashSet<string> Select(ICollection<string> standard)
        {
            Admitted.Clear();
            if (Enabled.Count == 0) return Admitted;
            var legal = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in standard) { var c = EngineCards.Get(id); if (c != null) legal.Add(c.Name + "|" + c.Type); }
            foreach (var c in Cards.All)
            {
                if (c == null || !c.Collectible || !c.Implemented || !Enabled.Contains((int)c.Set) || standard.Contains(c.Id)) continue;
                if (c.HideStat || legal.Contains(c.Name + "|" + c.Type)) continue;
                Admitted.Add(c.Id);
            }
            return Admitted;
        }
    }
}
