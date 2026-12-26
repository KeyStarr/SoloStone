using System;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>0.30 Debug Mode: Build Synergy Inspector text (DebugToolkit reads it by reflection, like DuelsProgression.Diagnostics).</summary>
    internal static class DuelsBuildInspector
    {
        public static string Diagnostics()
        {
            try
            {
                var plugin = DuelsPlugin.Instance;
                if (plugin == null || plugin.Runs == null || plugin.Catalog == null) return "Duels is not loaded.";
                return Core.Opponents.BuildInspector.Diagnostics(plugin.Runs, plugin.Catalog, plugin.Content == null ? (Func<string, bool>)null : plugin.Content.IsPlayable);
            }
            catch (Exception e) { return "Build Synergy Inspector failed: " + e.GetBaseException().Message; }
        }
    }
}
