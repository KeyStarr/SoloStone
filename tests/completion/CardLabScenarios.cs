using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using SabberStoneCore.Model;

// Select against the running engine, including tokens and unimplemented cards.
internal static class CardLabScenarios
{
    internal static int Run(string selectorFile, string output)
    {
        var selectors = File.ReadAllLines(selectorFile);
        var cards = Cards.All.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var selected = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string selector in selectors)
        {
            var matches = selector.EndsWith("*", StringComparison.Ordinal)
                ? cards.Keys.Where(id => id.StartsWith(selector[..^1], StringComparison.Ordinal)).ToArray()
                : new[] { selector };
            if (matches.Length == 0) throw new ArgumentException("No card matches " + selector);
            selected.UnionWith(matches);
        }
        var cases = selected.ToDictionary(id => id, _ => new List<object>());
        var failed = new HashSet<string>();
        foreach (var type in typeof(Program).Assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
        foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                     .OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            var ids = method.GetCustomAttributes<CardTestAttribute>().SelectMany(a => a.Ids).Distinct().ToArray();
            var wanted = ids.Where(selected.Contains).ToArray();
            if (wanted.Length == 0) continue;
            string error = null;
            try
            {
                foreach (string id in ids)
                    if (!cards.TryGetValue(id, out var card) || !card.Implemented)
                        throw new Exception("Unimplemented card in scenario: " + id);
                method.Invoke(null, null);
            }
            catch (Exception ex) { error = ex.GetBaseException().Message; }
            foreach (string id in wanted)
            {
                cases[id].Add(new { name = type.Name + "." + method.Name, error });
                if (error != null) failed.Add(id);
            }
        }
        var rows = selected.Select(id => {
            cards.TryGetValue(id, out var card);
            string status = failed.Contains(id) ? "fail" : card == null ? "unknown" : !card.Implemented ? "unimplemented"
                : cases[id].Count == 0 ? "missing" : "pass";
            return new { id, name = card?.Name, type = card?.Type.ToString(), status, cases = cases[id] };
        });
        File.WriteAllText(output, JsonSerializer.Serialize(rows));
        return 0; // A completed batch has a row for each card. The caller sets the overall exit code.
    }
}
