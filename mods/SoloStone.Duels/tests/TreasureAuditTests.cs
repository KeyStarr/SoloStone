using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;

/// <summary>
/// 0.26 treasure overhaul, audit only (no assertions beyond "it ran"): mechanic census of the Duels-eligible card pool (engine
/// tags and bold keywords in the card text) and the treasure manifest with registry status. Output: docs\treasure-audit-raw.md.
/// </summary>
public static partial class DuelsTests
{
    static readonly string[] AuditKeywords = { "Kindred", "Herald", "Shatter", "Colossal", "Bribe", "Prepare", "Assemble", "Imbue", "Dark Gift", "Rewind",
        "Fabled", "Quest", "Questline", "Choose One", "Discover", "Dredge", "Corpse", "Map", "Starship", "Excavate", "Forge", "Infuse", "Manathirst" };

    static void TreasureAudit()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Treasure audit (raw)").AppendLine();
        var all = pool.All.Where(c => c.Collectible && c.Implemented && c.StandardLegal).ToList();
        sb.AppendLine("Duels-eligible collectible Standard cards (all classes): " + all.Count).AppendLine();
        sb.AppendLine("## Sets").AppendLine();
        foreach (var g in all.GroupBy(c => c.Set).OrderByDescending(g => g.Count())) sb.AppendLine("- " + g.Key + " " + g.Count());
        sb.AppendLine();
        var tagNames = new[] { "IMBUE", "HAS_DARK_GIFT", "PREPARE", "REWIND", "QUEST", "CHOOSE_ONE", "DISCOVER", "CORPSE_SPENDER" };
        sb.AppendLine("## Engine tags").AppendLine();
        foreach (var tn in tagNames)
        {
            GameTag tag;
            if (!Enum.TryParse(tn, out tag)) { sb.AppendLine("- " + tn + ": no such tag"); continue; }
            var own = new List<string>(); var refs = new List<string>();
            foreach (var pc in all)
            {
                Card c = null; try { c = Cards.FromId(pc.Id); } catch (Exception) { }
                if (c == null) continue;
                if (c[tag] > 0) own.Add(pc.Id + " " + pc.Name + " [" + pc.Class + "]");
                else { int v; if (c.RefTags != null && c.RefTags.TryGetValue(tag, out v) && v > 0) refs.Add(pc.Id + " " + pc.Name); }
            }
            sb.AppendLine("- " + tn + ": own " + own.Count + ", ref-only " + refs.Count);
            foreach (var x in own.Take(60)) sb.AppendLine("  - " + x);
            if (refs.Count > 0) sb.AppendLine("  - ref-only: " + string.Join("; ", refs.Take(30).ToArray()));
        }
        sb.AppendLine().AppendLine("## Bold keywords in card text").AppendLine();
        foreach (var k in AuditKeywords)
        {
            var bold = new Regex("<b>" + Regex.Escape(k) + "[^<]*</b>", RegexOptions.IgnoreCase);
            var any = new Regex("\\b" + Regex.Escape(k), RegexOptions.IgnoreCase);
            var hits = all.Where(c => bold.IsMatch(c.Text ?? "")).ToList();
            var mentions = all.Where(c => !bold.IsMatch(c.Text ?? "") && any.IsMatch(c.Text ?? "")).ToList();
            sb.AppendLine("- **" + k + "**: bold " + hits.Count + ", plain mention " + mentions.Count);
            foreach (var c in hits.Take(80)) sb.AppendLine("  - " + c.Id + " " + c.Name + " [" + c.Class + ", " + c.Set + "]: " + Regex.Replace(c.Text ?? "", "\\s+", " "));
            foreach (var c in mentions.Take(15)) sb.AppendLine("  - (mention) " + c.Id + " " + c.Name + ": " + Regex.Replace(c.Text ?? "", "\\s+", " "));
        }
        sb.AppendLine().AppendLine("## Hero Powers of Duels heroes (Imbue host?)").AppendLine();
        foreach (var h in catalog.Heroes)
            foreach (var p in h.Powers)
                sb.AppendLine("- " + h.HeroCardId + " " + h.Name + " power " + p + " playable " + registry.IsPlayable(p) + " text: " + Regex.Replace(RewardGenerator.TreasureText(p) ?? "", "\\s+", " "));
        sb.AppendLine().AppendLine("## Treasure manifest").AppendLine();
        sb.AppendLine("| id | name | type | pool | availability | status | playable | tested | fit (empty deck) | text |").AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        var probe = new DuelsRunState { HeroClasses = new List<string> { "MAGE" } };
        foreach (var t in manifest.Treasures.OrderBy(t => t.Availability).ThenBy(t => t.PoolKey).ThenBy(t => t.CardId, StringComparer.Ordinal))
        {
            var fit = TreasureFit.Evaluate(t.CardId, probe, pool, RewardGenerator.TreasureText);
            sb.AppendLine("| " + t.CardId + " | " + t.Name + " | " + t.TreasureType + " | " + t.PoolKey + " | " + t.Availability + " | " + t.Status + " | " + registry.IsPlayable(t.CardId)
                + " | " + (registry.Entry(t.CardId) != null) + " | " + (fit.Requirement.Length == 0 ? "-" : fit.Requirement) + " | " + Regex.Replace(t.Text ?? "", "\\s+", " ").Replace("|", "/") + " |");
        }
        sb.AppendLine().AppendLine("Final-season counts: " + string.Join(", ", TreasureManifest.PoolKeys.Select(k => k + " " + manifest.Pool(k).Count + " (playable " + manifest.Pool(k).Count(registry.IsPlayable) + ")").ToArray()));
        // host cards for custom passive treasures: non-collectible SPELL cards the engine knows, from the old adventures' treasure
        // sets (and Duels' unused passives), not in the Duels manifest and not registered by the plugin
        sb.AppendLine().AppendLine("## Host card candidates (custom treasures)").AppendLine();
        var prefixes = new[] { "PVPDR_", "LOOTA_", "GILA_", "TRLA_", "DALA_", "ULDA_", "DRGA_", "BOTA_", "YOD_", "ICCA", "KARA" };
        var hosts = Cards.All.Where(c => c != null && !c.Collectible && c.Type == CardType.SPELL && prefixes.Any(p => c.Id.StartsWith(p, StringComparison.Ordinal))
            && manifest.Get(c.Id) == null && registry.Entry(c.Id) == null && catalog.Card(c.Id) != null
            && (c.Text ?? "").IndexOf("Passive", StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        sb.AppendLine("candidates in the Duels catalog: " + hosts.Count);
        foreach (var c in hosts.Take(120)) sb.AppendLine("- " + c.Id + " | " + c.Name + " | " + Regex.Replace(c.Text ?? "", "\\s+", " "));
        var hostsAny = Cards.All.Where(c => c != null && !c.Collectible && c.Type == CardType.SPELL && prefixes.Skip(1).Any(p => c.Id.StartsWith(p, StringComparison.Ordinal))
            && (c.Text ?? "").IndexOf("<b>Passive</b>", StringComparison.OrdinalIgnoreCase) >= 0 && registry.Entry(c.Id) == null && manifest.Get(c.Id) == null)
            .OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        sb.AppendLine().AppendLine("adventure Passive spells (engine, any catalog): " + hostsAny.Count);
        foreach (var c in hostsAny.Take(150)) sb.AppendLine("- " + c.Id + " | dbf " + c.AssetId + " | " + c.Name + " | " + Regex.Replace(c.Text ?? "", "\\s+", " "));
        File.WriteAllText(Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "treasure-audit-raw.md"), sb.ToString());
    }
}
