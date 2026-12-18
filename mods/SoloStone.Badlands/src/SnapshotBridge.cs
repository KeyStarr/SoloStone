using System;
using System.Collections.Generic;
using System.Reflection;
using SabberStoneCore.Model;

namespace SoloStone.Badlands
{
    /// <summary>
    /// Rewind snapshots accept only callbacks known to the engine's ContinuationRegistry, which keys every delegate reachable
    /// from Cards.All the first time it is created (lazily, at the first snapshot). Badlands callbacks all live in card
    /// definitions, so: if the registry does not exist yet, nothing is needed (it will visit our cards); if it already exists,
    /// our definitions are visited now with the engine's own path scheme. The registry is never created early here, because
    /// that would hide the definitions of plugins that load after this one.
    /// </summary>
    internal static class SnapshotBridge
    {
        internal static bool Registered;

        internal static void Register(IEnumerable<string> ids)
        {
            var registry = typeof(Game).Assembly.GetType("SabberStoneCore.Model.Snapshots.ContinuationRegistry", false);
            if (registry == null) return;
            var instanceField = registry.GetField("Instance", Expansion.Any);
            if (instanceField == null) return;
            var lazy = instanceField.GetValue(null);
            bool created = (bool)lazy.GetType().GetProperty("IsValueCreated").GetValue(lazy, null);
            if (!created) return;
            var value = lazy.GetType().GetProperty("Value").GetValue(lazy, null);
            var visit = registry.GetMethod("Visit", Expansion.Any);
            if (visit == null) return;
            var seen = Activator.CreateInstance(visit.GetParameters()[2].ParameterType,
                new object[] { ReferenceComparer() });
            // A re-enable visits the same paths again: drop the keys of the previous registration first.
            var keys = registry.GetField("_keys", Expansion.Any).GetValue(value) as System.Collections.IDictionary;
            var definitions = registry.GetField("_definitions", Expansion.Any).GetValue(value) as System.Collections.IDictionary;
            var prefixes = new List<string>();
            foreach (string id in ids) prefixes.Add("card/" + id + "/");
            if (keys != null && definitions != null)
            {
                var stale = new List<string>();
                foreach (System.Collections.DictionaryEntry entry in definitions)
                {
                    string key = (string)entry.Key;
                    foreach (var prefix in prefixes) if (key.StartsWith(prefix, StringComparison.Ordinal)) { stale.Add(key); break; }
                }
                foreach (string key in stale)
                {
                    var callback = definitions[key];
                    definitions.Remove(key);
                    if (callback != null && keys.Contains(callback)) keys.Remove(callback);
                }
            }
            foreach (string id in ids)
                visit.Invoke(value, new object[] { Cards.FromId(id), "card/" + id + "/v1", seen });
            Registered = true;
        }

        private static object ReferenceComparer()
        {
            var type = typeof(Game).Assembly.GetType("SabberStoneCore.Model.Snapshots.ReferenceEquality", false);
            if (type == null) return null;
            var field = type.GetField("Instance", Expansion.Any);
            return field == null ? null : field.GetValue(null);
        }
    }
}
