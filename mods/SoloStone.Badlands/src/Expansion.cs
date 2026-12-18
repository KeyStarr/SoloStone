using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using HarmonyLib;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SoloStone.Badlands
{
    /// <summary>One imported or scripted definition, as the inventory/debug views see it.</summary>
    public sealed class CardRecord
    {
        public string Id, Name, Text, Status;
        public int Dbf;
        public bool Collectible, Native, Imported;
    }

    /// <summary>
    /// Registers the Badlands/Deepholm definitions into the engine card dictionary and installs their scripts and hooks.
    /// Single instance per process: a second Enable returns the active instance (no duplicate registration). Disable
    /// removes every imported definition, restores every changed engine definition and unpatches every hook.
    /// </summary>
    public sealed class Expansion
    {
        internal const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly object Gate = new object();
        private static Expansion active;

        private readonly Dictionary<string, Card> originals = new Dictionary<string, Card>(StringComparer.Ordinal);
        private readonly Dictionary<string, Card> current = new Dictionary<string, Card>(StringComparer.Ordinal);
        private readonly List<Action> cleanup = new List<Action>();
        internal readonly Harmony Harmony = new Harmony(Plugin.Id);
        private IDictionary<string, Card> cards;
        public readonly Dictionary<string, CardRecord> Records = new Dictionary<string, CardRecord>(StringComparer.Ordinal);

        public static Expansion Active { get { return active; } }

        public static Expansion Enable()
        {
            lock (Gate)
            {
                if (active != null) return active;
                var created = new Expansion();
                try
                {
                    created.Load();
                    active = created;
                }
                catch
                {
                    created.Dispose();
                    throw;
                }
                return active;
            }
        }

        public static void Disable()
        {
            lock (Gate)
            {
                if (active == null) return;
                active.Dispose();
                active = null;
            }
        }

        public IEnumerable<CardRecord> Collectible { get { return Records.Values.Where(r => r.Collectible).OrderBy(r => r.Id, StringComparer.Ordinal); } }

        public string Summary()
        {
            int col = Collectible.Count();
            int done = Collectible.Count(r => Cards.FromId(r.Id).Implemented);
            return col + " collectible (" + done + " implemented), " + Records.Count + " definitions, "
                + Records.Values.Count(r => r.Imported) + " imported.";
        }

        private void Load()
        {
            object data = typeof(Cards).GetField("Data", Any).GetValue(null);
            cards = (IDictionary<string, Card>)data.GetType().GetProperty("Cards", Any).GetValue(data, null);
            ImportDefinitions();
            CardScripts.Install(this);
            Hooks.Install(this);
            InvalidateAssetIndex();
            SnapshotBridge.Register(current.Keys);
            foreach (var record in Records.Values)
            {
                var card = Cards.FromId(record.Id);
                if (record.Status == null) record.Status = card.Implemented ? (record.Native ? "native" : "scripted") : "missing";
            }
        }

        private void ImportDefinitions()
        {
            var loader = typeof(Cards).Assembly.GetType("SabberStoneCore.Loader.CardLoader", true);
            var parse = loader.GetMethod("ParseEntity", Any);
            var build = loader.GetMethod("Build", Any);
            var excluded = typeof(Card).GetProperty("ExcludeFromLegacyRandomPools", Any);
            var stream = typeof(Expansion).Assembly.GetManifestResourceStream("SoloStone.Badlands.client-cards.tsv");
            if (stream == null) throw new InvalidOperationException("Embedded client card catalog is missing.");
            var assets = new HashSet<int>(cards.Values.Select(c => c.AssetId));
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                reader.ReadLine();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var cells = line.Split('\t');
                    string id = cells[0];
                    int dbf = Parse(cells[1]);
                    var tags = Pairs(cells[4]);
                    var record = new CardRecord { Id = id, Dbf = dbf, Name = Unescape(cells[2]), Text = Unescape(cells[3]),
                        Collectible = tags.ContainsKey(321) && tags[321] == 1 };
                    Records.Add(id, record);
                    Card existing;
                    if (cards.TryGetValue(id, out existing))
                    {
                        if (existing.AssetId != dbf) throw new InvalidDataException("DBF mismatch for engine card " + id);
                        record.Native = true;
                        continue;
                    }
                    if (assets.Contains(dbf)) throw new InvalidDataException("DBF id already used: " + dbf + " (" + id + ")");
                    var entity = new XElement("Entity", new XAttribute("CardID", id), new XAttribute("ID", dbf),
                        tags.Select(t => new XElement("Tag", new XAttribute("enumID", t.Key), new XAttribute("value", t.Value))),
                        new XElement("Tag", new XAttribute("enumID", 185), new XAttribute("type", "LocString"), new XElement("enUS", record.Name)),
                        new XElement("Tag", new XAttribute("enumID", 184), new XAttribute("type", "LocString"), new XElement("enUS", record.Text)),
                        Pairs(cells.Length > 5 ? cells[5] : "").Select(t =>
                            new XElement("ReferencedTag", new XAttribute("enumID", t.Key), new XAttribute("value", t.Value))));
                    var card = (Card)build.Invoke(null, new object[] { parse.Invoke(null, new object[] { entity }), true });
                    excluded.SetValue(card, true, null);
                    card.Implemented = false;
                    cards.Add(id, card);
                    assets.Add(dbf);
                    current.Add(id, card);
                    originals.Add(id, null);
                    record.Imported = true;
                }
            }
        }

        private static Dictionary<int, int> Pairs(string cell)
        {
            var result = new Dictionary<int, int>();
            if (string.IsNullOrEmpty(cell)) return result;
            foreach (string raw in cell.Split(','))
            {
                var parts = raw.Split('=');
                result[Parse(parts[0])] = Parse(parts[1]);
            }
            return result;
        }

        private static string Unescape(string value)
        {
            var sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c != '\\' || i + 1 >= value.Length) { sb.Append(c); continue; }
                char n = value[++i];
                sb.Append(n == 'n' ? '\n' : n == 't' ? '\t' : n);
            }
            return sb.ToString();
        }

        private static int Parse(string value) { return int.Parse(value, CultureInfo.InvariantCulture); }

        internal Card Card(string id)
        {
            Card card;
            if (current.TryGetValue(id, out card)) return card;
            var original = cards[id];
            card = original.Clone();
            originals.Add(id, original);
            current.Add(id, card);
            cards[id] = card;
            return card;
        }

        internal Card Script(string id, Power power, params PlayReq[] requirements)
        {
            var card = Card(id);
            if (requirements.Length != 0) SetRequirements(card, requirements);
            card.Power = power;
            card.Implemented = true;
            return card;
        }

        internal void Keyword(params string[] ids)
        {
            foreach (string id in ids)
            {
                var card = Card(id);
                if (card.Power == null) card.Power = new Power();
                card.Implemented = true;
            }
        }

        internal void Requirements(string id, params PlayReq[] requirements)
        {
            SetRequirements(Card(id), requirements);
        }

        internal void OnDispose(Action undo) { cleanup.Add(undo); }

        /// <summary>AfterAttackRules keeps its recipes in a static table (and the recipe key in EffectFrameRecipes):
        /// remove a previous registration first and undo it on Disable.</summary>
        internal void RegisterAfterAttack(int dbf)
        {
            var field = typeof(SabberStoneCore.Actions.AfterAttackRules).GetField("Recipes", Any);
            var table = field.GetValue(null) as System.Collections.IDictionary;
            Action remove = () =>
            {
                if (table != null && table.Contains(dbf)) table.Remove(dbf);
                RemoveRecipeKey("engine/after-attack/" + dbf + "/v1");
            };
            remove();
            cleanup.Add(remove);
        }

        private static void RemoveRecipeKey(string key)
        {
            var type = typeof(Cards).Assembly.GetTypes().FirstOrDefault(t => t.Name == "EffectFrameRecipes");
            if (type == null) return;
            var table = type.GetField("Recipes", Any).GetValue(null);
            var valueType = table.GetType().GetGenericArguments()[1];
            var tryRemove = table.GetType().GetMethod("TryRemove", new[] { typeof(string), valueType.MakeByRefType() });
            tryRemove.Invoke(table, new object[] { key, null });
        }

        internal static void SetRequirements(Card card, PlayReq[] requirements)
        {
            typeof(Card).GetMethod("SetPlayRequirements", Any).Invoke(card,
                new object[] { requirements.Distinct().ToDictionary(r => r, r => 0) });
        }

        internal bool Owns(string id) { return Records.ContainsKey(id); }

        /// <summary>Decision recipes are registered by key in a process-wide table; a re-enable must not collide.</summary>
        private static void RemoveRecipes()
        {
            var type = typeof(Cards).Assembly.GetTypes().FirstOrDefault(t => t.Name == "EffectFrameRecipes");
            if (type == null) return;
            var table = type.GetField("Recipes", Any).GetValue(null);
            var keys = ((System.Collections.IEnumerable)table.GetType().GetProperty("Keys").GetValue(table, null)).Cast<string>()
                .Where(k => k.StartsWith("badlands/", StringComparison.Ordinal)).ToArray();
            var valueType = table.GetType().GetGenericArguments()[1];
            var remove = table.GetType().GetMethod("TryRemove", new[] { typeof(string), valueType.MakeByRefType() });
            foreach (var key in keys) remove.Invoke(table, new object[] { key, null });
        }

        private static void InvalidateAssetIndex()
        {
            var field = typeof(Cards).GetField("_assetIndex", Any);
            if (field != null) field.SetValue(null, null);
        }

        private void Dispose()
        {
            try { Harmony.UnpatchSelf(); } catch { }
            AiHints.Installed = false;
            try { RemoveRecipes(); } catch { }
            for (int i = cleanup.Count - 1; i >= 0; i--) { try { cleanup[i](); } catch { } }
            cleanup.Clear();
            if (cards != null)
            {
                foreach (var pair in originals)
                {
                    Card present;
                    if (!cards.TryGetValue(pair.Key, out present) || !ReferenceEquals(present, current[pair.Key])) continue;
                    if (pair.Value == null) cards.Remove(pair.Key);
                    else cards[pair.Key] = pair.Value;
                }
                InvalidateAssetIndex();
            }
            originals.Clear();
            current.Clear();
            cards = null;
        }
    }
}
