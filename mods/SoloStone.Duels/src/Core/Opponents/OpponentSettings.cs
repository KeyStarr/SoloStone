using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>One difficulty mode. Difficulty comes from better decisions and better (legal) deck building only: no bonus
    /// mana, cards, stats or random manipulation exist anywhere in this system.</summary>
    public sealed class DifficultyProfile
    {
        public string Name;
        /// <summary>SoloStone NPC skill tiers (data/npc/skills-v1.json ids) this mode's opponents play with; the virtual
        /// player's own SkillRating picks inside the range (weaker players the lower tier).</summary>
        public List<string> SkillTiers = new List<string>();
        public double DeckSkillShift;      // added to the player's DeckBuildingSkill (clamped 0.05..1)
        public double ExperimentalWeight;  // multiplier for non-competitive archetypes when a deck is started
        public double StrengthExponent;    // archetype strength prior ^ exponent (0 = ignore the prior)
        public double PickTemperature;     // softmax temperature of reward/treasure choices (lower = more consistent)
        public double PowerTarget;         // preferred power rank among candidates (0 weakest .. 1 strongest)
        public int SkillRatingMin, SkillRatingMax;   // virtual players that fit this mode best
    }

    /// <summary>Settings of the virtual-opponent system (data\opponents\config.json, embedded; code defaults if absent).</summary>
    public sealed class OpponentSettings
    {
        public bool Enabled = true;
        /// <summary>0.30: build-aware decks (Hero Power + Signature Treasure + archetype scored together); false = 0.25 behaviour.</summary>
        public bool BuildSynergy = true;
        public int PopulationSize = 200;
        public long PopulationSeed = 20261118;
        public int CandidatesPerMatch = 10;
        /// <summary>Candidates simulated through their whole run for the power score (the expensive step: one bucket and
        /// treasure offer per round each). 2 keeps a power comparison at about twice the 0.24 generator's time.</summary>
        public int Finalists = 2;
        /// <summary>0.25: no diversity weight and no recent-class/archetype windows any more (matchmaking is an independent draw);
        /// old config keys "diversity", "recentArchetypeWindow" and "recentClassWindow" are ignored.</summary>
        public double WeightRecord = 0.55, WeightPower = 0.30, WeightDifficulty = 0.15;
        public string Difficulty = "Standard";
        public readonly Dictionary<string, DifficultyProfile> Modes = new Dictionary<string, DifficultyProfile>(StringComparer.OrdinalIgnoreCase);

        public DifficultyProfile Mode
        {
            get { DifficultyProfile m; return Modes.TryGetValue(Difficulty ?? "", out m) ? m : Modes["Standard"]; }
        }

        public static OpponentSettings Default()
        {
            var s = new OpponentSettings();
            s.Modes["Casual"] = new DifficultyProfile { Name = "Casual", SkillTiers = new List<string> { "novice", "casual", "regular" }, DeckSkillShift = -0.2,
                ExperimentalWeight = 1.6, StrengthExponent = 0, PickTemperature = 0.6, PowerTarget = 0.3, SkillRatingMin = 900, SkillRatingMax = 1300 };
            s.Modes["Standard"] = new DifficultyProfile { Name = "Standard", SkillTiers = new List<string> { "regular", "skilled", "expert" }, DeckSkillShift = 0,
                ExperimentalWeight = 1.0, StrengthExponent = 1, PickTemperature = 0.3, PowerTarget = 0.5, SkillRatingMin = 1150, SkillRatingMax = 1500 };
            s.Modes["Competitive"] = new DifficultyProfile { Name = "Competitive", SkillTiers = new List<string> { "expert", "master", "elite" }, DeckSkillShift = 0.2,
                ExperimentalWeight = 0.55, StrengthExponent = 2, PickTemperature = 0.12, PowerTarget = 0.72, SkillRatingMin = 1400, SkillRatingMax = 1750 };
            return s;
        }

        /// <summary>Defaults overlaid by config.json values (unknown keys ignored; a bad file keeps the defaults).</summary>
        public static OpponentSettings Load(string json)
        {
            var s = Default();
            if (string.IsNullOrEmpty(json)) return s;
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return s;
            s.Enabled = Bool(root, "enabled", s.Enabled);
            s.BuildSynergy = Bool(root, "buildSynergy", s.BuildSynergy);
            s.PopulationSize = (int)Num(root, "populationSize", s.PopulationSize);
            s.PopulationSeed = (long)Num(root, "populationSeed", s.PopulationSeed);
            s.CandidatesPerMatch = (int)Num(root, "candidatesPerMatch", s.CandidatesPerMatch);
            s.Finalists = Math.Max(1, (int)Num(root, "finalists", s.Finalists));
            s.Difficulty = Str(root, "difficulty", s.Difficulty);
            var w = Obj(root, "matchWeights");
            if (w != null)
            {
                s.WeightRecord = Num(w, "record", s.WeightRecord); s.WeightPower = Num(w, "power", s.WeightPower);
                s.WeightDifficulty = Num(w, "difficulty", s.WeightDifficulty);
            }
            var modes = Obj(root, "difficulties");
            if (modes != null)
                foreach (var kv in modes)
                {
                    var m = kv.Value as Dictionary<string, object>;
                    if (m == null) continue;
                    DifficultyProfile p;
                    if (!s.Modes.TryGetValue(kv.Key, out p)) s.Modes[kv.Key] = p = new DifficultyProfile { Name = kv.Key };
                    var tiers = m.ContainsKey("skillTiers") ? m["skillTiers"] as List<object> : null;
                    if (tiers != null && tiers.Count > 0) p.SkillTiers = tiers.Select(t => Convert.ToString(t, CultureInfo.InvariantCulture)).ToList();
                    p.DeckSkillShift = Num(m, "deckSkillShift", p.DeckSkillShift);
                    p.ExperimentalWeight = Num(m, "experimentalWeight", p.ExperimentalWeight);
                    p.StrengthExponent = Num(m, "strengthExponent", p.StrengthExponent);
                    p.PickTemperature = Num(m, "pickTemperature", p.PickTemperature);
                    p.PowerTarget = Num(m, "powerTarget", p.PowerTarget);
                    p.SkillRatingMin = (int)Num(m, "skillRatingMin", p.SkillRatingMin);
                    p.SkillRatingMax = (int)Num(m, "skillRatingMax", p.SkillRatingMax);
                }
            return s;
        }

        private static Dictionary<string, object> Obj(Dictionary<string, object> o, string k)
        { object v; return o.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        private static double Num(Dictionary<string, object> o, string k, double d)
        { object v; return o.TryGetValue(k, out v) && v != null && !(v is string) && !(v is bool) ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : d; }
        private static string Str(Dictionary<string, object> o, string k, string d)
        { object v; return o.TryGetValue(k, out v) && v is string ? (string)v : d; }
        private static bool Bool(Dictionary<string, object> o, string k, bool d)
        { object v; return o.TryGetValue(k, out v) && v is bool ? (bool)v : d; }

        public string Describe()
        {
            var m = Mode;
            return "difficulty " + m.Name + " (AI tiers " + string.Join("/", m.SkillTiers.ToArray()) + "), population " + PopulationSize + ", candidates " + CandidatesPerMatch
                + ", weights record " + WeightRecord + " power " + WeightPower + " difficulty " + WeightDifficulty;
        }
    }
}
