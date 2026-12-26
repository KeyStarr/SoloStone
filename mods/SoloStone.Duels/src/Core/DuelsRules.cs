using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// Run rules. Values marked VERIFIED come from the client's final-season data (PVPDR_SEASON); the others are the
    /// final-version wiki rules recorded in docs\03-rules.md and stay configurable because a second source is missing.
    /// </summary>
    public sealed class DuelsRules
    {
        public int MaxWins = 12;                 // VERIFIED (client PVPDR_SEASON.m_maxWins)
        public int MaxLosses = 3;                // VERIFIED (client PVPDR_SEASON.m_maxLosses)
        public int HeroesOffered = 6;            // client m_maxHeroesDrafted (final seasons). 0.15: NOT applied to the player any more (free choice of every playable hero); kept for reference
        public int StartingDeckSize = 15;        // VERIFIED (client deck ruleset 468)
        public int StartingHealth = 20;          // client hero cards carry HEALTH=20; game-1 value UNVERIFIED by a second source
        public int HealthPerRound = 5;           // wiki "+5 max health after each round"; UNVERIFIED
        /// <summary>0.33.1 (user rule): the hero's STARTING health stops growing here, for the player and for opponents (0 = no limit). It
        /// limits only the progression between matches: healing, Armor and maximum-Health effects inside a match are not touched.</summary>
        public int MaxStartingHealth = 40;
        public int BucketCount = 3;              // Blizzard 2020 + wiki
        public int CardsPerBucket = 3;           // Blizzard 2020 + wiki
        public int TreasureChoices = 3;          // wiki "choose 1 of 3"
        /// <summary>0.29: rerolls per treasure reward screen (config Rewards.TreasureRerolls; 0 = no reroll button). SoloStone design, not Blizzard.</summary>
        public int TreasureRerolls = 1;
        /// <summary>0.29.1: rerolls per card bucket screen (config Rewards.BucketRerolls; separate from the treasure rerolls).</summary>
        public int BucketRerolls = 1;
        /// <summary>0.29.1 (user rule): from this many completed wins every bucket screen holds exactly one empty bucket (0 = never).</summary>
        public int EmptyBucketFromWins = 4;
        public bool TieCountsAsLoss = true;      // ASSUMPTION (Arena precedent); not documented for Duels
        public string ScheduleVersion = "final";  // "final" (wiki, after patch 25.0) or "launch" (Blizzard, 2020-11-17)

        /// <summary>Rounds (1-based: the reward after round N) that offer a Passive Treasure.</summary>
        public IList<int> PassiveRounds
        {
            get { return ScheduleVersion == "launch" ? new[] { 1, 2 } : new[] { 1, 3 }; }
        }

        /// <summary>Rounds that offer an Active Treasure.</summary>
        public IList<int> ActiveRounds
        {
            get { return ScheduleVersion == "launch" ? new[] { 3, 7, 9, 11, 13 } : new[] { 2, 4, 5, 7, 9, 11, 13 }; }
        }

        /// <summary>
        /// "(Improves during run)" count of a treasure with level-0 value 1, at the DEFAULT levels (0.34.0: +1 after 2, 4, 5,
        /// 7, 9, 11 and 13 completed matches). The level calculation itself is DuelsTreasureUpgradeService.Level.
        /// </summary>
        public static int ImprovingTreasureCount(int completedMatches)
        {
            int level = 0;
            foreach (int t in DuelsTreasureUpgradeService.DefaultThresholds) if (completedMatches >= t) level++;
            return 1 + level;
        }

        public int MaxHealthAfterRounds(int roundsPlayed)
        {
            return CapHealth(StartingHealth + HealthPerRound * Math.Max(0, roundsPlayed));
        }

        /// <summary>A starting health within the limit (older runs were saved with up to 85).</summary>
        public int CapHealth(int health) { return MaxStartingHealth > 0 ? Math.Min(health, MaxStartingHealth) : health; }

        public static DuelsRules Default() { return new DuelsRules(); }

        public string Describe()
        {
            return "wins=" + MaxWins + " losses=" + MaxLosses + " heroes=all" + " deck=" + StartingDeckSize
                + " health=" + StartingHealth + "+" + HealthPerRound + "/round" + (MaxStartingHealth > 0 ? " max " + MaxStartingHealth : "") + " schedule=" + ScheduleVersion
                + " passive=" + string.Join(",", PassiveRounds.Select(r => r.ToString()).ToArray())
                + " active=" + string.Join(",", ActiveRounds.Select(r => r.ToString()).ToArray());
        }
    }
}
