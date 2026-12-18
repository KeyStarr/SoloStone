using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One Duels-exclusive card exactly as the client DBF describes it (final season data).</summary>
    public sealed class CatalogCard
    {
        public string Id;
        public int Dbf;
        public string Name;
        public string Text;
        public Dictionary<int, int> Tags = new Dictionary<int, int>();

        public int Tag(int tag) { int v; return Tags.TryGetValue(tag, out v) ? v : 0; }
        public int CardType { get { return Tag(202); } }   // 3 hero, 4 minion, 5 spell, 7 weapon, 10 hero power
        public int CardClass { get { return Tag(199); } }
        public int Cost { get { return Tag(48); } }
    }

    /// <summary>A Duels hero of the final season, with its three Hero Powers and six Signature Treasures (original ids).</summary>
    public sealed class CatalogHero
    {
        public int GuestHeroId;
        public string HeroCardId;
        public string Name;
        public List<string> Powers = new List<string>();
        public List<string> Treasures = new List<string>();
        public double Weight;
        /// <summary>Original final-season Hero Powers kept as historical data but not offered (0.13: Willow's Soulcial
        /// Studies, replaced by the SoloStone-custom Forbidden Bargain). Their card data stays in the catalog.</summary>
        public List<string> InactivePowers = new List<string>();
    }

    /// <summary>The Duels data exported from the client DBF by tools\export_catalog.py (data\duels-catalog.json).</summary>
    public sealed class DuelsCatalog
    {
        public string SeasonNote;
        public int MaxWins, MaxLosses, MaxHeroesOffered;
        public readonly List<CatalogHero> Heroes = new List<CatalogHero>();
        public readonly Dictionary<string, CatalogCard> Cards = new Dictionary<string, CatalogCard>(StringComparer.Ordinal);

        public static DuelsCatalog Parse(string json)
        {
            var root = (Dictionary<string, object>)MiniJson.Parse(json);
            var c = new DuelsCatalog
            {
                SeasonNote = (string)root["seasonNote"],
                MaxWins = Convert.ToInt32(root["maxWins"]),
                MaxLosses = Convert.ToInt32(root["maxLosses"]),
                MaxHeroesOffered = Convert.ToInt32(root["maxHeroesOffered"])
            };
            foreach (Dictionary<string, object> h in (List<object>)root["heroes"])
            {
                var hero = new CatalogHero
                {
                    GuestHeroId = Convert.ToInt32(h["guestHeroId"]),
                    HeroCardId = (string)h["heroCardId"],
                    Name = (string)h["name"],
                    Weight = Convert.ToDouble(h["finalSeasonWeight"])
                };
                foreach (var p in (List<object>)h["powers"]) hero.Powers.Add((string)p);
                foreach (var t in (List<object>)h["treasures"]) hero.Treasures.Add((string)t);
                c.Heroes.Add(hero);
            }
            foreach (var kv in (Dictionary<string, object>)root["cards"])
            {
                var o = (Dictionary<string, object>)kv.Value;
                var card = new CatalogCard { Id = kv.Key, Dbf = Convert.ToInt32(o["dbf"]), Name = (string)o["name"], Text = (string)o["text"] };
                foreach (var t in (Dictionary<string, object>)o["tags"]) card.Tags[int.Parse(t.Key)] = Convert.ToInt32(t.Value);
                c.Cards[card.Id] = card;
            }
            return c;
        }

        public static DuelsCatalog Load(Stream stream)
        {
            using (var reader = new StreamReader(stream)) return Parse(reader.ReadToEnd());
        }

        public CatalogHero Hero(string heroCardId)
        {
            return Heroes.FirstOrDefault(h => h.HeroCardId == heroCardId);
        }

        public CatalogCard Card(string id)
        {
            CatalogCard card;
            return id != null && Cards.TryGetValue(id, out card) ? card : null;
        }
    }
}
