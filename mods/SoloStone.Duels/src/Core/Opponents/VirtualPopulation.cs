using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>
    /// The population of virtual players: generated from one fixed seed (OpponentSettings.PopulationSeed), so the same players
    /// exist in every run and across restarts. Each playstyle sets the centre of its traits; every player varies around it,
    /// so two players of one style still differ. Names come from data\opponents\names.txt (fictional handles).
    /// </summary>
    public sealed class VirtualPopulation
    {
        public readonly List<VirtualPlayer> Players = new List<VirtualPlayer>();

        public static readonly string[] Classes = { "DEATHKNIGHT", "DEMONHUNTER", "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "ROGUE",
            "SHAMAN", "WARLOCK", "WARRIOR" };

        // centre of (risk, conservation, combo, aggression) per playstyle
        private static readonly Dictionary<string, double[]> Centres = new Dictionary<string, double[]>
        {
            { Playstyle.Aggressive,   new[] { 0.70, 0.25, 0.30, 0.90 } },
            { Playstyle.Tempo,        new[] { 0.55, 0.40, 0.40, 0.70 } },
            { Playstyle.Control,      new[] { 0.30, 0.80, 0.35, 0.25 } },
            { Playstyle.Combo,        new[] { 0.50, 0.70, 0.90, 0.35 } },
            { Playstyle.Value,        new[] { 0.35, 0.75, 0.45, 0.40 } },
            { Playstyle.RiskTaker,    new[] { 0.90, 0.30, 0.55, 0.65 } },
            { Playstyle.Conservative, new[] { 0.15, 0.80, 0.35, 0.35 } },
            { Playstyle.Experimental, new[] { 0.60, 0.50, 0.60, 0.50 } },
            { Playstyle.Hybrid,       new[] { 0.50, 0.50, 0.50, 0.55 } },
        };

        public static VirtualPopulation Generate(int size, long seed, string namesText)
        {
            var pop = new VirtualPopulation();
            var names = NamePool.Parse(namesText);
            var rng = DuelsRandom.For(seed, "population", 0);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < size; i++)
            {
                var p = new VirtualPlayer { Id = "vp" + (i + 1).ToString("000") };
                p.Playstyle = Playstyle.All[i % Playstyle.All.Length];    // balanced styles; order shuffled below
                var c = Centres[p.Playstyle];
                p.RiskTolerance = Clamp(c[0] + Noise(rng, 0.12));
                p.ResourceConservation = Clamp(c[1] + Noise(rng, 0.12));
                p.ComboPreference = Clamp(c[2] + Noise(rng, 0.12));
                p.Aggression = Clamp(c[3] + Noise(rng, 0.12));
                p.Experimental = Clamp((p.Playstyle == Playstyle.Experimental ? 0.75 : p.Playstyle == Playstyle.Hybrid ? 0.45 : 0.2) + Noise(rng, 0.15));
                // skill: roughly bell-shaped 900..1750; deck building correlates with it but not perfectly
                double z = (rng.NextDouble() + rng.NextDouble() + rng.NextDouble()) / 3.0;
                p.SkillRating = (int)Math.Round(900 + z * 850);
                p.DeckBuildingSkill = Clamp((p.SkillRating - 900) / 850.0 * 0.7 + 0.15 + Noise(rng, 0.12), 0.05, 1);
                int nClasses = 1 + rng.Next(3);
                p.PreferredClasses = rng.WeightedDistinct(Classes, x => 1.0, nClasses).ToList();
                p.PreferredStyles = new[] { "AGGRO", "TEMPO", "MIDRANGE", "CONTROL", "COMBO" }
                    .OrderByDescending(s => Playstyle.StyleAffinity(p.Playstyle, s)).ThenBy(s => s, StringComparer.Ordinal).Take(2).ToList();
                p.DisplayName = names.Next(rng, used);
                pop.Players.Add(p);
            }
            return pop;
        }

        public VirtualPlayer Find(string id) { return Players.FirstOrDefault(p => p.Id == id); }

        private static double Noise(DuelsRandom rng, double spread) { return (rng.NextDouble() * 2 - 1) * spread; }
        internal static double Clamp(double v) { return Clamp(v, 0, 1); }
        internal static double Clamp(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }
    }

    /// <summary>names.txt: [prefix] x [suffix] combinations and [whole] handles; unique per population.</summary>
    public sealed class NamePool
    {
        public readonly List<string> Prefix = new List<string>(), Suffix = new List<string>(), Whole = new List<string>();

        public static NamePool Parse(string text)
        {
            var n = new NamePool();
            List<string> target = n.Whole;
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (line == "[prefix]") { target = n.Prefix; continue; }
                if (line == "[suffix]") { target = n.Suffix; continue; }
                if (line == "[whole]") { target = n.Whole; continue; }
                target.Add(line);
            }
            if (n.Prefix.Count == 0) n.Prefix.Add("Duelist");
            if (n.Suffix.Count == 0) n.Suffix.Add("");
            return n;
        }

        public string Next(DuelsRandom rng, HashSet<string> used)
        {
            for (int attempt = 0; attempt < 50; attempt++)
            {
                string name;
                if (Whole.Count > 0 && rng.NextDouble() < 0.18) name = Whole[rng.Next(Whole.Count)];
                else
                {
                    name = Prefix[rng.Next(Prefix.Count)] + Suffix[rng.Next(Suffix.Count)];
                    if (rng.NextDouble() < 0.3) name += (rng.Next(90) + 10).ToString();
                }
                if (used.Add(name)) return name;
            }
            string fallback;
            do fallback = Prefix[rng.Next(Prefix.Count)] + Suffix[rng.Next(Suffix.Count)] + rng.Next(1000).ToString(); while (!used.Add(fallback));
            return fallback;
        }
    }
}
