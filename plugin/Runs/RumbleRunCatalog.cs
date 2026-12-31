// SPDX-License-Identifier: AGPL-3.0-only
#if ENGINE_SOURCE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal static class RumbleRunCatalog
{
    internal const string Id = "rumble-run";

    private static readonly string[] PassiveUpgrades = {
        "TRLA_801", "TRLA_802", "TRLA_803", "TRLA_804", "TRLA_805",
        "TRLA_806", "TRLA_807", "TRLA_808", "TRLA_809",
    };

    private static readonly Dictionary<string, string[]> TeammatesByClass = new Dictionary<string, string[]>(StringComparer.Ordinal) {
        ["DRUID"]   = new[] { "TRLA_121", "TRLA_122", "TRLA_123", "TRLA_124", "TRLA_125", "TRLA_127" },
        ["MAGE"]    = new[] { "TRLA_130", "TRLA_131", "TRLA_132", "TRLA_133", "TRLA_134", "TRLA_135" },
        ["PALADIN"] = new[] { "TRLA_139", "TRLA_140", "TRLA_141", "TRLA_142", "TRLA_143", "TRLA_144" },
        ["PRIEST"]  = new[] { "TRLA_148", "TRLA_149", "TRLA_150", "TRLA_151", "TRLA_152", "TRLA_153" },
        ["SHAMAN"]  = new[] { "TRLA_156", "TRLA_157", "TRLA_158", "TRLA_159", "TRLA_160", "TRLA_161" },
        ["HUNTER"]  = new[] { "TRLA_164", "TRLA_165", "TRLA_166", "TRLA_167", "TRLA_168", "TRLA_169" },
        ["WARRIOR"] = new[] { "TRLA_172", "TRLA_173", "TRLA_174", "TRLA_175", "TRLA_176", "TRLA_177" },
        ["WARLOCK"] = new[] { "TRLA_180", "TRLA_181", "TRLA_182", "TRLA_183", "TRLA_184", "TRLA_185" },
        ["ROGUE"]   = new[] { "TRLA_188", "TRLA_189", "TRLA_190", "TRLA_191", "TRLA_192", "TRLA_193" },
    };

    private sealed class BossDeckSpec
    {
        internal int[] Sizes;
        internal bool Pool;
        internal bool Highlander;
        internal List<string> BaseCards;
        internal List<string> Round5Extras;
    }

    private static readonly object Gate = new object();
    private static Dictionary<string, BossDeckSpec> BossSpecs;
    private static Dictionary<string, HashSet<string>> FavoredBucketsByShrine;

    private static StreamReader Open(string name)
    {
        var asm = typeof(RumbleRunCatalog).Assembly;
        var stream = asm.GetManifestResourceStream("SoloStone.Rumble." + name)
            ?? throw new InvalidDataException("Missing Rumble Run resource " + name);
        return new StreamReader(stream);
    }

    private static IDictionary<string, object>[] ReadArray(string name)
    {
        using (var reader = Open(name))
            return ((System.Collections.IList)NpcWorldJson.Parse(reader.ReadToEnd())).Cast<object>()
                .Select(NpcWorldJson.Object).ToArray();
    }

    private static List<string> ExpandCounted(IDictionary<string, object> row, string key)
    {
        var list = new List<string>();
        foreach (object item in NpcWorldJson.List(row, key, false))
        {
            var entry = NpcWorldJson.Object(item);
            string id = NpcWorldJson.Text(entry, "id");
            int count = NpcWorldJson.Integer(entry, "count");
            for (int i = 0; i < count; i++) list.Add(id);
        }
        return list;
    }

    private static object[] CombineCounted(List<string> primary, List<string> extras) =>
        primary.Concat(extras)
            .GroupBy(id => id, StringComparer.Ordinal)
            .Select(group => (object)new Dictionary<string, object> {
                ["id"] = group.Key,
                ["count"] = (long)group.Count(),
            }).ToArray();

    internal static void Populate(RunDefinition definition, IDictionary<string, object> root)
    {
        definition.DynamicBossDeck = Deck;
        definition.BucketWeighter = WeightBucket;

        // 1. Treasures: 9 neutral passive Shrine Upgrades + 54 class-scoped Teammates (6 per class).
        var activeByClass = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var pair in TeammatesByClass) activeByClass[pair.Key] = pair.Value;
        root["treasures"] = new Dictionary<string, object> {
            ["passive"] = PassiveUpgrades,
            ["active"] = TeammatesByClass.Values.SelectMany(ids => ids).ToArray(),
            ["activeByClass"] = activeByClass,
        };

        // 2. Shrines (27): starter decks + favored loot bucket titles.
        var shrineRows = ReadArray("shrines.json");
        var favoredMap = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var defaultDeckByClass = new Dictionary<string, object[]>(StringComparer.Ordinal);
        foreach (var row in shrineRows)
        {
            string shrineId = NpcWorldJson.Text(row, "id");
            string cls = NpcWorldJson.Text(row, "class");
            var favored = new HashSet<string>(NpcWorldJson.Strings(row, "favoredBuckets", false), StringComparer.OrdinalIgnoreCase);
            favoredMap[shrineId] = favored;
            if (!defaultDeckByClass.ContainsKey(cls))
                defaultDeckByClass[cls] = NpcWorldJson.Strings(row, "starterDeck").Cast<object>().ToArray();
        }
        root["shrines"] = shrineRows;

        // Fill each class's fallback deck from its first Shrine starter deck (actual runs use StartWithShrine).
        foreach (object item in NpcWorldJson.List(root, "classes"))
        {
            var clsRow = NpcWorldJson.Object(item);
            string cls = NpcWorldJson.Text(clsRow, "class");
            if (!clsRow.ContainsKey("deck") && defaultDeckByClass.TryGetValue(cls, out var starter))
                clsRow["deck"] = starter;
        }

        // 3. Bosses (9 opposing Champions x 3 Shrine tiers = 27).
        var bossRows = ReadArray("boss-decks.json");
        var parsedBosses = new List<object>(bossRows.Length);
        var specs = new Dictionary<string, BossDeckSpec>(StringComparer.Ordinal);
        foreach (var row in bossRows)
        {
            string bossId = NpcWorldJson.Text(row, "id");
            string shrine = NpcWorldJson.Text(row, "shrine");
            var baseCards = ExpandCounted(row, "cards");
            var round5Extras = ExpandCounted(row, "round5Extras");
            var sizes = NpcWorldJson.List(row, "sizes").Cast<object>().Select(v => Convert.ToInt32(v)).ToArray();
            specs[bossId] = new BossDeckSpec {
                Sizes = sizes,
                Pool = NpcWorldJson.Boolean(row, "pool", false),
                Highlander = NpcWorldJson.Boolean(row, "highlander", false),
                BaseCards = baseCards,
                Round5Extras = round5Extras,
            };
            parsedBosses.Add(new Dictionary<string, object> {
                ["id"] = bossId,
                ["family"] = NpcWorldJson.Text(row, "family"),
                ["excludeClasses"] = NpcWorldJson.Strings(row, "excludeClasses").Cast<object>().ToArray(),
                ["hero"] = NpcWorldJson.Text(row, "hero"),
                ["heroPower"] = NpcWorldJson.Text(row, "heroPower"),
                ["shrine"] = shrine,
                ["board"] = new object[] { shrine },
                ["preserveBossVoice"] = true,
                ["rounds"] = NpcWorldJson.List(row, "rounds"),
                ["source"] = NpcWorldJson.Text(row, "source"),
                ["deck"] = CombineCounted(baseCards, round5Extras),
            });
        }
        root["bosses"] = parsedBosses;

        // 4. Loot Buckets (90 class-specific 3-card bundles).
        var bucketRows = ReadArray("loot-bundles.json");
        foreach (var row in bucketRows)
            row["sampleDistinct"] = true;
        root["buckets"] = bucketRows;

        lock (Gate)
        {
            BossSpecs = specs;
            FavoredBucketsByShrine = favoredMap;
        }
    }

    internal static int WeightBucket(RunState state, RunBucket bucket)
    {
        if (state == null || bucket == null || string.IsNullOrEmpty(state.SelectedShrineId)) return 1;
        Dictionary<string, HashSet<string>> map;
        lock (Gate) map = FavoredBucketsByShrine;
        if (map != null && map.TryGetValue(state.SelectedShrineId, out var favored)
            && (favored.Contains(bucket.Title ?? "") || favored.Contains(bucket.Id ?? "")))
            return 5;
        return 2;
    }

    internal static IReadOnlyList<string> Deck(RunBoss boss, RunState state, RunDefinition definition, RunAdmission admission)
    {
        Dictionary<string, BossDeckSpec> specs;
        lock (Gate) specs = BossSpecs;
        if (specs == null || !specs.TryGetValue(boss.Id, out var spec)) return boss.Deck;

        bool Playable(string id) => admission.CanPlay(id) && admission.CanPlay(RunEncounterSpec.CurrentPrinting(id));
        var basePool = spec.BaseCards.Where(Playable).ToList();
        var extras = state.Round >= 5 ? spec.Round5Extras.Where(Playable).ToList() : new List<string>();
        if (spec.Highlander)
        {
            basePool = basePool.Distinct(StringComparer.Ordinal).ToList();
            var seen = new HashSet<string>(basePool, StringComparer.Ordinal);
            extras = extras.Where(id => seen.Add(id)).ToList();
        }

        int roundIdx = 0;
        for (int i = 0; i < boss.Rounds.Count; i++)
        {
            if (boss.Rounds[i] == state.Round) { roundIdx = i; break; }
        }
        int targetSize = spec.Sizes.Length == 0 ? basePool.Count + extras.Count
            : spec.Sizes[Math.Min(roundIdx, spec.Sizes.Length - 1)];

        var random = new Random(StableSeed.Derive(state.Seed, state.Round, 0x52554D42, state.BossesFought.Count));
        if (basePool.Count + extras.Count <= targetSize)
        {
            var all = basePool.Concat(extras).ToList();
            return RunEngine.Take(all, all.Count, random);
        }

        // Round 5+: keep guaranteed Round 5 Teammate extras and fill the remaining slots from basePool.
        int baseNeed = Math.Max(0, targetSize - extras.Count);
        var chosen = RunEngine.Take(basePool, baseNeed, random);
        chosen.AddRange(extras);
        return RunEngine.Take(chosen, chosen.Count, random);
    }
}
#endif
