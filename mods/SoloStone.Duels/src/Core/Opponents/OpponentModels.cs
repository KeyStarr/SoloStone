using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>Playstyles of virtual players (how they build, pick rewards and how the AI pilot is tuned; never how well).</summary>
    public static class Playstyle
    {
        public const string Aggressive = "AGGRESSIVE", Tempo = "TEMPO", Control = "CONTROL", Combo = "COMBO", Value = "VALUE",
            RiskTaker = "RISK_TAKER", Conservative = "CONSERVATIVE", Experimental = "EXPERIMENTAL", Hybrid = "HYBRID";
        public static readonly string[] All = { Aggressive, Tempo, Control, Combo, Value, RiskTaker, Conservative, Experimental, Hybrid };

        /// <summary>Deck styles (archetype style column) this playstyle prefers, with an affinity multiplier.</summary>
        public static double StyleAffinity(string playstyle, string deckStyle)
        {
            switch (playstyle)
            {
                case Aggressive: return deckStyle == "AGGRO" ? 2.6 : deckStyle == "TEMPO" ? 1.6 : deckStyle == "MIDRANGE" ? 0.9 : 0.4;
                case Tempo: return deckStyle == "TEMPO" ? 2.6 : deckStyle == "AGGRO" || deckStyle == "MIDRANGE" ? 1.4 : 0.6;
                case Control: return deckStyle == "CONTROL" ? 2.6 : deckStyle == "MIDRANGE" ? 1.3 : deckStyle == "COMBO" ? 1.0 : 0.4;
                case Combo: return deckStyle == "COMBO" ? 3.0 : deckStyle == "CONTROL" ? 1.3 : 0.7;
                case Value: return deckStyle == "MIDRANGE" ? 2.2 : deckStyle == "CONTROL" ? 1.8 : 0.8;
                case RiskTaker: return deckStyle == "AGGRO" || deckStyle == "COMBO" ? 1.8 : 1.0;
                case Conservative: return deckStyle == "CONTROL" || deckStyle == "MIDRANGE" ? 1.8 : 0.8;
                default: return 1.0;   // Experimental, Hybrid: no style bias (Experimental prefers untested archetypes instead)
            }
        }
    }

    /// <summary>
    /// One virtual player: a simulated Duels player with stable tendencies (NOT a real person; nothing claims online presence).
    /// Values are 0..1 except SkillRating (ladder-like 900..1700). Saved inside the opponent of a run (plain public fields).
    /// </summary>
    public sealed class VirtualPlayer
    {
        public string Id;
        public string DisplayName;
        public List<string> PreferredClasses = new List<string>();
        public List<string> PreferredStyles = new List<string>();
        public string Playstyle;
        public double RiskTolerance, ResourceConservation, ComboPreference, DeckBuildingSkill, Aggression, Experimental;
        public int SkillRating;

        public string Describe()
        {
            return DisplayName + " [" + Id + "] " + Playstyle + " skill " + SkillRating + " build " + F(DeckBuildingSkill) + " risk " + F(RiskTolerance)
                + " aggr " + F(Aggression) + " combo " + F(ComboPreference) + " exp " + F(Experimental) + " classes " + string.Join("/", PreferredClasses.ToArray());
        }

        internal static string F(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
    }

    /// <summary>An archetype from data\opponents\archetypes.tsv (research v7; weak/failed/experimental kept on purpose).</summary>
    public sealed class OpponentArchetype
    {
        public string Id, Class, Name, Style, Category, Performance, WinCondition, Source;
        public double Strength;          // prior from the sources' performance label, never a win rate
        public List<string> Tags = new List<string>();
        public List<string> KeyCards = new List<string>();
        public bool IsQuest { get { return Tags.Contains("QUEST"); } }
        // 0.33: a Buckets 2.2 profile (data\opponents\profiles-22.json); the 269 research archetypes have none of this
        public bool Profile, Enabled; public string Status;
        public List<string> OptionalCards = new List<string>(), HeroPowers = new List<string>(), Mechanics = new List<string>(), Reasons = new List<string>();
        /// <summary>Profiles an AI run of this one may turn into (empty = none). See VirtualRunSimulator.TryPivot.</summary>
        public List<string> AllowedPivots = new List<string>();
        public List<ProfileConstraint> Constraints = new List<ProfileConstraint>();
        public bool Competitive { get { return Category == "COMPETITIVE"; } }
        /// <summary>0.35: a hero-bound profile (data\opponents\profiles-reno.json): the Duels hero it is played with, its deck classes
        /// (one set, e.g. MAGE + ROGUE), the explicit starting deck, Signature Treasure, Imbue preference ("wisp"/"bronze"), the AI's
        /// mulligan keeps, activators of the win condition, a policy text and matchup notes. Null/empty for every other archetype.</summary>
        public string HeroCardId, Treasure, ImbuePreference, Policy;
        public List<string> Classes = new List<string>(), Starter = new List<string>(), Mulligan = new List<string>(), Activators = new List<string>();
        public Dictionary<string, string> Matchups = new Dictionary<string, string>(StringComparer.Ordinal);
        public bool HeroBound { get { return !string.IsNullOrEmpty(HeroCardId); } }
        /// <summary>The deck classes the archetype's cards are checked against.</summary>
        public IList<string> DeckClasses { get { return Classes.Count > 0 ? (IList<string>)Classes : new[] { Class }; } }

        public static List<OpponentArchetype> Parse(string tsv)
        {
            var list = new List<OpponentArchetype>();
            if (string.IsNullOrEmpty(tsv)) return list;
            foreach (var raw in tsv.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("id\t")) continue;
                var c = line.Split('\t');
                if (c.Length < 11) continue;
                double s; double.TryParse(c[7], NumberStyles.Float, CultureInfo.InvariantCulture, out s);
                list.Add(new OpponentArchetype
                {
                    Id = c[0], Class = c[1], Name = c[2], Style = c[3], Category = c[5], Performance = c[6], Strength = s,
                    Tags = c[4] == "-" ? new List<string>() : c[4].Split(',').ToList(),
                    KeyCards = c[8].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList(),
                    WinCondition = c[9] == "-" ? "" : c[9], Source = c[10]
                });
            }
            return list;
        }
    }

    /// <summary>Explainable deck-power estimate (heuristic; inputs are card data, synergy links and treasure fit, no win rates).</summary>
    public sealed class DeckPower
    {
        public double Score;             // 0..100
        public double Confidence;        // 0..1: lower when card functions could not be read
        public double Quality, Synergy, Consistency, Treasures, Curve, Resources, Removal, WinCondition, AntiPenalty;
        public string Explain()
        {
            return "power " + Score.ToString("0.0", CultureInfo.InvariantCulture) + " (conf " + VirtualPlayer.F(Confidence) + "): quality " + VirtualPlayer.F(Quality)
                + ", synergy " + VirtualPlayer.F(Synergy) + ", consistency " + VirtualPlayer.F(Consistency) + ", treasures " + VirtualPlayer.F(Treasures)
                + ", curve " + VirtualPlayer.F(Curve) + ", resources " + VirtualPlayer.F(Resources) + ", removal " + VirtualPlayer.F(Removal)
                + ", wincon " + VirtualPlayer.F(WinCondition) + ", anti -" + VirtualPlayer.F(AntiPenalty);
        }
    }

    /// <summary>A simulated Duels run of one virtual player up to a record (wins/losses), built through the real reward schedule.</summary>
    public sealed class VirtualRun
    {
        public VirtualPlayer Player;
        public int Wins, Losses;
        public long RunSeed;
        public string Class, HeroCardId, HeroName, HeroPowerId, SignatureTreasure, DeckRunes = "";
        public List<string> HeroClasses = new List<string>();
        public OpponentArchetype Archetype;
        /// <summary>0.25: a secondary package (bucket archetype id, e.g. "deathrattle") the run picked up with real mechanical
        /// support. It shapes reward choices; it never replaces the primary archetype or its style.</summary>
        public string SecondaryPackage;
        public double SecondaryLinks;
        public List<string> StartingDeck = new List<string>();
        public List<string> Deck = new List<string>();
        public List<string> Passives = new List<string>();
        public List<string> Actives = new List<string>();
        public List<string> RewardLog = new List<string>();
        public DeckPower Power;
        public int MaxHealth;
        /// <summary>The primary archetype's style for the whole run (0.25 fix: an evolved run used to switch to a style guessed
        /// from the added cards' mana cost, which turned Combo and Aggro decks into Midrange/Control). No validated transition
        /// mechanism exists, so the primary style never changes.</summary>
        public string PrimaryStyle { get { return Archetype == null ? (StyleWithoutArchetype ?? "MIDRANGE") : Archetype.Style; } }
        public string StyleWithoutArchetype;
        public string EffectiveStyle { get { return PrimaryStyle; } }
        /// <summary>0.30: the build (power + treasure + archetype) as scored and validated (BuildSynergy), its package weights
        /// (what deck building and rewards pursue for the whole run) and the archetype's Duels-legal key cards.</summary>
        public BuildReport Build;
        public Dictionary<string, double> Package;
        public List<string> LegalKeys = new List<string>();
        /// <summary>0.33: the allowed pivot this run made (null = none; at most one per run). The primary archetype stays the win condition.</summary>
        public OpponentArchetype Pivot;
        public int PivotRound;
        /// <summary>0.35: the hero-bound archetype's Imbue branch preference and mulligan keeps (copied into the opponent setup).</summary>
        public string ImbuePreference;
        public List<string> Mulligan = new List<string>();
    }

    /// <summary>One matchmaking candidate with its explainable score parts (weights from OpponentSettings).</summary>
    public sealed class MatchCandidate
    {
        public VirtualRun Run;
        public double Record, Power, Difficulty, Total;
        public string Explain()
        {
            return "match " + Total.ToString("0.000", CultureInfo.InvariantCulture) + " = record " + VirtualPlayer.F(Record) + ", power " + VirtualPlayer.F(Power)
                + ", difficulty " + VirtualPlayer.F(Difficulty);
        }
    }
}
