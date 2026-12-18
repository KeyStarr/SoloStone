using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SoloStone.MarchLichKing
{
    public sealed class CardRecord
    {
        public string Id { get; internal set; }
        public string Name { get; internal set; }
        public int DbfId { get; internal set; }
        public bool Collectible { get; internal set; }
        public bool MiniSet { get; internal set; }
        internal Dictionary<int, int> Tags;
        internal Dictionary<int, int> References;
    }

    public sealed class Expansion
    {
        internal const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private static readonly object Gate = new object();
        private readonly Dictionary<string, CardRecord> records = new Dictionary<string, CardRecord>(StringComparer.Ordinal);
        private readonly Dictionary<string, Card> originals = new Dictionary<string, Card>(StringComparer.Ordinal);
        private readonly Dictionary<string, Card> installed = new Dictionary<string, Card>(StringComparer.Ordinal);
        private readonly List<Action> undo = new List<Action>();
        private IDictionary<string, Card> registry;

        public static Expansion Active { get; private set; }
        public IEnumerable<CardRecord> Records { get { return records.Values.OrderBy(r => r.Id, StringComparer.Ordinal); } }
        public IEnumerable<CardRecord> Collectibles { get { return Records.Where(r => r.Collectible); } }
        internal Harmony Harmony { get; private set; }
        internal bool DuelsEnabled { get; private set; }

        public static Expansion Enable(bool duels = false)
        {
            lock (Gate)
            {
                if (Active != null) return Active;
                var result = new Expansion { Harmony = new Harmony(Plugin.Id), DuelsEnabled = duels };
                try
                {
                    result.Load();
                    Active = result;
                    return result;
                }
                catch
                {
                    result.Rollback();
                    throw;
                }
            }
        }

        public static void Disable()
        {
            lock (Gate)
            {
                if (Active == null) return;
                var previous = Active;
                Active = null;
                previous.Rollback();
            }
        }

        public Card Definition(string id)
        {
            Card definition;
            return registry.TryGetValue(id, out definition) ? definition : null;
        }

        public bool Contains(string id) { return id != null && records.ContainsKey(id); }
        internal bool OwnsDefinition(string id) { return installed.ContainsKey(id); }

        public string Summary()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}/183 collectible cards have registered rules, including native definitions. {1} related definitions indexed.",
                Collectibles.Count(r => Definition(r.Id).Implemented), records.Count - 183);
        }

        private void Load()
        {
            object data = typeof(Cards).GetField("Data", Any).GetValue(null);
            registry = (IDictionary<string, Card>)data.GetType().GetProperty("Cards", Any).GetValue(data, null);
            ReadIndex();
            Import();
            Scripts.Install(this);
            ClearAssetIndex();
            Hooks.Install(this);
            Visuals.Install(this);
            Visuals.EntityNames(this);
            // Its own Start of Game effect is CardDef trigger effect 0; the reveal uses an index past both (no effect).
            Visuals.StartOfGameSlot(this, "RLK_214", 2, 0);
            Scythe.Install(this);
            if (DuelsEnabled) DuelsBridge.Install(this);
        }

        private void ReadIndex()
        {
            var stream = typeof(Expansion).Assembly.GetManifestResourceStream("SoloStone.MarchLichKing.card-index.tsv");
            if (stream == null) throw new InvalidDataException("The expansion card index is missing.");
            using (var reader = new StreamReader(stream))
            {
                reader.ReadLine();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Split('\t');
                    var tags = ParseTags(fields[4]);
                    var record = new CardRecord
                    {
                        Id = fields[0],
                        DbfId = int.Parse(fields[1], CultureInfo.InvariantCulture),
                        MiniSet = fields[2] == "mini",
                        Name = fields[3],
                        Tags = tags,
                        References = ParseTags(fields[5]),
                        Collectible = tags.ContainsKey((int)GameTag.COLLECTIBLE) && tags[(int)GameTag.COLLECTIBLE] == 1
                    };
                    records.Add(record.Id, record);
                }
            }
            if (Collectibles.Count(r => !r.MiniSet) != 145 || Collectibles.Count(r => r.MiniSet) != 38)
                throw new InvalidDataException("The expansion must have 145 base cards and 38 mini-set cards.");
        }

        private void Import()
        {
            var loader = typeof(Cards).Assembly.GetType("SabberStoneCore.Loader.CardLoader", true);
            var parse = loader.GetMethod("ParseEntity", Any);
            var build = loader.GetMethod("Build", Any);
            var exclude = typeof(Card).GetProperty("ExcludeFromLegacyRandomPools", Any);
            var byAsset = new HashSet<int>(registry.Values.Select(c => c.AssetId));

            foreach (var info in Records)
            {
                Card existing;
                if (registry.TryGetValue(info.Id, out existing))
                {
                    if (existing.AssetId != info.DbfId) throw new InvalidDataException("DBF ID mismatch for " + info.Id);
                    continue;
                }
                if (!byAsset.Add(info.DbfId)) throw new InvalidDataException("Duplicate DBF ID " + info.DbfId);

                info.Tags[(int)GameTag.CARD_SET] = 1776;
                var entity = new XElement("Entity", new XAttribute("CardID", info.Id), new XAttribute("ID", info.DbfId),
                    info.Tags.OrderBy(o => o.Key).Select(t => Tag("Tag", t)),
                    new XElement("Tag", new XAttribute("enumID", 185), new XAttribute("type", "LocString"), new XElement("enUS", info.Name)),
                    new XElement("Tag", new XAttribute("enumID", 184), new XAttribute("type", "LocString"), new XElement("enUS", string.Empty)),
                    info.References.OrderBy(o => o.Key).Select(t => Tag("ReferencedTag", t)));

                var added = (Card)build.Invoke(null, new[] { parse.Invoke(null, new object[] { entity }), (object)true });
                exclude.SetValue(added, true, null);
                added.Implemented = false;
                registry.Add(info.Id, added);
                originals.Add(info.Id, null);
                installed.Add(info.Id, added);
            }
        }

        private static XElement Tag(string name, KeyValuePair<int, int> value)
        {
            return new XElement(name, new XAttribute("enumID", value.Key), new XAttribute("value", value.Value));
        }

        private static Dictionary<int, int> ParseTags(string value)
        {
            var tags = new Dictionary<int, int>();
            if (value.Length == 0) return tags;
            foreach (var item in value.Split(','))
            {
                var pair = item.Split('=');
                tags.Add(int.Parse(pair[0], CultureInfo.InvariantCulture), int.Parse(pair[1], CultureInfo.InvariantCulture));
            }
            return tags;
        }

        internal Card Edit(string id)
        {
            Card current;
            if (installed.TryGetValue(id, out current)) return current;
            var before = registry[id];
            var replacement = before.Clone();
            originals.Add(id, before);
            installed.Add(id, replacement);
            registry[id] = replacement;
            return replacement;
        }

        internal Card SetPower(string id, Power power, params PlayReq[] requirements)
        {
            var definition = Edit(id);
            definition.Power = power;
            definition.Implemented = true;
            if (requirements.Length != 0)
                typeof(Card).GetMethod("SetPlayRequirements", Any).Invoke(definition,
                    new object[] { requirements.Distinct().ToDictionary(r => r, r => 0) });
            return definition;
        }

        internal void Undo(Action action) { undo.Add(action); }

        /// <summary>Yellow hand highlight through SoloStone's own registry.</summary>
        internal void PoweredUp(string id, Func<SabberStoneCore.Model.Entities.IPlayable, bool> condition)
        {
            var conditions = (System.Collections.IDictionary)typeof(PoweredUp).GetField("Conditions", Any).GetValue(null);
            if (conditions.Contains(id)) return;
            registry[id].PoweredUpWhen(condition);
            undo.Add(() => conditions.Remove(id));
        }

        private static void ClearAssetIndex()
        {
            typeof(Cards).GetField("_assetIndex", Any).SetValue(null, null);
        }

        private void Rollback()
        {
            Harmony.UnpatchSelf();
            for (int index = undo.Count - 1; index >= 0; index--) undo[index]();
            if (registry == null) return;
            foreach (var backup in originals)
            {
                Card current;
                if (!registry.TryGetValue(backup.Key, out current) || !ReferenceEquals(current, installed[backup.Key])) continue;
                if (backup.Value == null) registry.Remove(backup.Key);
                else registry[backup.Key] = backup.Value;
            }
            ClearAssetIndex();
        }
    }
}
