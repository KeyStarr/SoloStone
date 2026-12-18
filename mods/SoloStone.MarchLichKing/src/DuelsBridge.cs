using System;
using Type = System.Type;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

namespace SoloStone.MarchLichKing
{
    internal static class DuelsBridge
    {
        private static readonly string DuelsAssembly = "SoloStone.Duels";
        private static readonly string EngineNamespace = "SoloStoneMods.Duels.Engine.";
        private static readonly List<Action> PoolRollbacks = new List<Action>();
        private static Type enginePool;
        private static Type generationPool;

        internal static void Install(Expansion expansion)
        {
            var duels = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == DuelsAssembly);
            if (duels == null)
            {
                string path = Path.Combine(Path.GetDirectoryName(typeof(Cards).Assembly.Location), DuelsAssembly + ".dll");
                if (!File.Exists(path)) return;
                duels = Assembly.LoadFrom(path);
            }

            enginePool = duels.GetType(EngineNamespace + "EnginePool", true);
            generationPool = duels.GetType(EngineNamespace + "DuelsGenerationPool", true);
            Hooks.Patch(expansion.Harmony, AccessTools.Method(enginePool, "Build"), after: "AfterBuild", container: typeof(DuelsBridge));
            Hooks.Patch(expansion.Harmony, AccessTools.Method(generationPool, "Ineligible"), after: "AllowGeneration", container: typeof(DuelsBridge));
            ClearGenerationCache();

            var plugin = duels.GetType("SoloStoneMods.Duels.Plugin.DuelsPlugin", true);
            object active = plugin.GetField("Instance", Expansion.Any).GetValue(null);
            if (active != null)
            {
                var runs = plugin.GetField("Runs", Expansion.Any).GetValue(active);
                if (runs != null) Include(runs.GetType().GetField("Pool", Expansion.Any).GetValue(runs), expansion);
            }
            expansion.Undo(() =>
            {
                for (int i = PoolRollbacks.Count - 1; i >= 0; i--) PoolRollbacks[i]();
                PoolRollbacks.Clear();
                ClearGenerationCache();
            });
        }

        private static void ClearGenerationCache()
        {
            generationPool.GetField("all", Expansion.Any).SetValue(null, null);
        }

        private static void AfterBuild(object __result)
        {
            var expansion = Expansion.Active;
            if (expansion != null && expansion.DuelsEnabled) Include(__result, expansion);
        }

        private static void Include(object pool, Expansion expansion)
        {
            if (pool == null) return;
            var dictionary = (IDictionary)pool.GetType().GetField("cards", Expansion.Any).GetValue(pool);
            var describe = AccessTools.Method(enginePool, "Describe");
            foreach (var row in expansion.Collectibles)
            {
                var definition = expansion.Definition(row.Id);
                if (!definition.Implemented) continue;
                object previous = dictionary[row.Id];
                if (previous != null && (bool)previous.GetType().GetField("StandardLegal", Expansion.Any).GetValue(previous)) continue;
                object added = describe.Invoke(null, new object[] { definition, true });
                dictionary[row.Id] = added;
                PoolRollbacks.Add(() =>
                {
                    if (!ReferenceEquals(dictionary[row.Id], added)) return;
                    if (previous == null) dictionary.Remove(row.Id);
                    else dictionary[row.Id] = previous;
                });
            }
        }

        private static void AllowGeneration(Card __0, ref string __result)
        {
            var expansion = Expansion.Active;
            if (__result != "not in SoloStone Standard" || expansion == null || !expansion.DuelsEnabled ||
                !expansion.Contains(__0.Id) || !__0.Collectible || !__0.Implemented || __0.HideStat) return;
            var denied = (HashSet<string>)generationPool.GetField("deny", Expansion.Any).GetValue(null);
            if (denied.Contains(__0.Id)) return;
            __result = (string)AccessTools.Method(generationPool, "NotGeneratable").Invoke(null, new object[] { __0 });
        }

        // The new cards use the registered offline pool plus this expansion's own entries.
        // Existing base-game generation caches remain under their own format policy.
        internal static bool UsesExpandedPool(Game game) { return game != null && Expansion.Active != null; }
    }
}
