using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One treasure of data\duels-treasures-master.json (written by tools\treasure_manifest.py).</summary>
    public sealed class ManifestTreasure
    {
        public string CardId, Name, TreasureType, Pool, Availability, Status, Text, Mechanics, Approximation;
        public bool UltraRare;
        public int? Cost;
        public List<string> Tokens = new List<string>();

        /// <summary>The reward pool key the run uses: Passive1, Passive2, Passive2UltraRare, Active1, Active2, Active2UltraRare.</summary>
        public string PoolKey { get { return Pool.Length == 0 ? "" : Pool + (UltraRare ? "UltraRare" : ""); } }
        public bool FinalSeason { get { return Availability == "final_season"; } }
    }

    /// <summary>
    /// 0.20: the authoritative Duels treasure list. Pool membership (final season: Passive Pool 1/2/2 Ultra Rare, Active
    /// Pool 1/2/2 Ultra Rare) comes only from here; removed and older treasures are listed with their availability and are
    /// never offered. Whether a listed treasure is OFFERED is decided by the content registry (scripted and its behaviour
    /// test passed) - the manifest never makes an unfinished treasure available.
    /// </summary>
    public sealed class TreasureManifest
    {
        public readonly List<ManifestTreasure> Treasures = new List<ManifestTreasure>();
        public string Season = "";

        public static readonly string[] PoolKeys = { "Passive1", "Passive2", "Passive2UltraRare", "Active1", "Active2", "Active2UltraRare" };

        public static TreasureManifest Load(Stream stream)
        {
            using (var r = new StreamReader(stream)) return Parse(r.ReadToEnd());
        }

        public static TreasureManifest Parse(string json)
        {
            var m = new TreasureManifest();
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) throw new FormatException("treasure manifest: not an object");
            object season; if (root.TryGetValue("season", out season)) m.Season = Convert.ToString(season);
            var list = root["treasures"] as List<object>;
            foreach (Dictionary<string, object> t in list)
            {
                Func<string, string> str = k => { object v; return t.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; };
                var e = new ManifestTreasure
                {
                    CardId = str("cardId"), Name = str("name"), TreasureType = str("treasureType"), Pool = str("pool"),
                    Availability = str("availability"), Status = str("status"), Text = str("text"), Mechanics = str("mechanics"),
                    Approximation = str("approximation")
                };
                object ur; e.UltraRare = t.TryGetValue("ultraRare", out ur) && ur is bool && (bool)ur;
                object cost; if (t.TryGetValue("cost", out cost) && cost != null) e.Cost = Convert.ToInt32(cost);
                object tokens; if (t.TryGetValue("tokens", out tokens) && tokens is List<object>) e.Tokens = ((List<object>)tokens).Select(x => Convert.ToString(x)).ToList();
                m.Treasures.Add(e);
            }
            return m;
        }

        /// <summary>Final-season card ids of one reward pool (any implementation status).</summary>
        public IList<string> Pool(string poolKey)
        {
            return Treasures.Where(t => t.FinalSeason && t.PoolKey == poolKey).Select(t => t.CardId).ToList();
        }

        public ManifestTreasure Get(string cardId) { return Treasures.FirstOrDefault(t => t.CardId == cardId); }

        /// <summary>True when the id is a final-season treasure (removed / older treasures are false).</summary>
        public bool IsFinalSeason(string cardId) { var t = Get(cardId); return t != null && t.FinalSeason; }
    }
}
