using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>
    /// 0.30 Build Synergy Inspector (Debug Mode, read only): the build of the run's next / current virtual opponent (hero,
    /// archetype, Hero Power, Signature Treasure, packages, support counts, missing support, compatibility, warnings and how
    /// the combination was selected), then the compatibility profile of every Hero Power and Signature Treasure the
    /// generator can use. DebugToolkit shows it through Plugin\DuelsBuildInspector (reflection).
    /// </summary>
    public static class BuildInspector
    {
        public static string Diagnostics(RunManager runs, DuelsCatalog catalog, Func<string, bool> playable)
        {
            var b = new StringBuilder();
            var run = runs == null ? null : runs.Current;
            OpponentSetup opp = run == null ? null : run.NextOpponent;
            b.AppendLine("BUILD SYNERGY INSPECTOR (read only)");
            b.AppendLine();
            if (opp == null) b.AppendLine("No virtual opponent prepared for the open run yet (start or continue a run; the next opponent is built in the background).");
            else if (string.IsNullOrEmpty(opp.BuildSynergy)) b.AppendLine("Opponent " + opp.Name + " (" + opp.Class + ") was generated without a build report (0.29 save or build synergy off).");
            else b.AppendLine(opp.BuildSynergy);
            if (opp == null && !string.IsNullOrEmpty(OpponentGenerator.LastBuildReport)) { b.AppendLine("Last generated opponent:"); b.AppendLine(OpponentGenerator.LastBuildReport); }
            var syn = runs == null || runs.Opponents == null ? null : runs.Opponents.BuildModel;
            if (syn == null) { b.AppendLine("(build synergy model unavailable)"); return b.ToString(); }
            b.AppendLine();
            b.AppendLine("COMPATIBILITY PROFILES (tags: engine > curated signal > text; 'needs' = activator)");
            foreach (var h in catalog.Heroes.Where(h => playable == null || playable(h.HeroCardId)).OrderBy(h => h.Name, StringComparer.Ordinal))
            {
                b.AppendLine();
                b.AppendLine(h.Name + " (" + h.HeroCardId + ")");
                foreach (var id in h.Powers.Where(x => playable == null || playable(x))) b.AppendLine("  HP  " + Line(syn.Profile(id, "HeroPower")));
                foreach (var id in h.Treasures.Where(x => playable == null || playable(x))) b.AppendLine("  SIG " + Line(syn.Profile(id, "Signature")));
            }
            return b.ToString();
        }

        public static string Line(SynergyProfile p)
        {
            if (p == null) return "-";
            var tags = p.Tags.Where(kv => kv.Value >= 0.35).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => kv.Key + " " + kv.Value.ToString("0.0", CultureInfo.InvariantCulture) + " (" + p.TagSource[kv.Key] + ")").ToArray();
            return p.Name + " [" + p.Id + "]: " + p.Describe() + (tags.Length == 0 ? "" : " | " + string.Join(", ", tags)) + (p.Opaque ? " | script effect" : "");
        }
    }
}
