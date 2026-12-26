using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SoloStone.Mercenaries.Bounty;
using SoloStone.Mercenaries.Content;
using SoloStone.Mercenaries.Village;

namespace SoloStone.Mercenaries.Presentation
{
    // The digest must be provided by a reviewer independently of the supplied
    // manifest and ledger. The plugin never computes and trusts its own pin.
    // Paths are intentionally handled by the native host, not the parser.
    internal sealed class MercenariesRuntimeContent
    {
        private readonly MercenariesContentAdmission admission;
        private readonly long[] levels;
        private readonly MercenaryPersonalTaskDefinition[] tasks;
        private readonly MercenariesTrainingRules training;
        private readonly MercenariesDailyRules daily;
        private readonly byte[] villageBytes;
        private readonly string villagePin;
        private readonly MercenariesPitSeasonRules seasonRules;
        private readonly bool scalePitStats;

        private MercenariesRuntimeContent(MercenariesContentAdmission admission, long[] levels,
            MercenaryPersonalTaskDefinition[] tasks, MercenariesTrainingRules training, MercenariesDailyRules daily, byte[] villageBytes, string villagePin, MercenariesPitSeasonRules seasonRules, bool scalePitStats)
        { this.admission = admission; this.levels = levels; this.tasks = tasks; this.training = training; this.daily = daily; this.villageBytes = villageBytes; this.villagePin = villagePin; this.seasonRules = seasonRules; this.scalePitStats = scalePitStats; }

        internal static MercenariesRuntimeContent Load(bool enabled, Stream manifest, Stream approvedLedger,
            string independentlyTrustedLedgerSha256, string localXpThresholds, int trainingSlots,
            int trainingXpPerHour, int trainingXpPool, string localTaskRules, int dailySlots = 0, long dailyRewardCoins = 0, int dailyActiveLimit = 3, Stream villageRules = null, string independentlyTrustedVillageSha256 = null,
            int pitSeasonDays = 0, int pitSeasonStartingRating = 0, int pitSeasonMinimumGames = 1, string pitSeasonTiers = null, bool scalePitStats = false)
        {
            if (!enabled) return null;
            if (manifest == null || approvedLedger == null || string.IsNullOrWhiteSpace(independentlyTrustedLedgerSha256))
                throw new InvalidOperationException("An explicitly approved Mercenaries manifest and an independent ledger digest are required.");
            var catalog = MercenariesContentCatalog.Read(manifest);
            var ledger = MercenariesProvenanceLedger.Read(approvedLedger, independentlyTrustedLedgerSha256);
            var admission = MercenariesContentAdmission.Evaluate(catalog, row => ledger.IsApproved(row) && MercenariesMode.ValidRuntimeRow(row), MercenariesMode.Supports);
            if (admission.StarterIds.Count == 0 || admission.BountyIds.Count == 0 && admission.TeamIds.Count == 0)
                throw new InvalidOperationException("No independently approved Mercenaries starter party and playable content.");
            var levelTable = ParseLevels(localXpThresholds);
            // Training and task values are explicit local rules, never treated
            // as historic facts. Unconfigured rules leave those actions hidden.
            if (trainingSlots < 0 || trainingSlots > 6 || trainingXpPerHour < 0 || trainingXpPool < 0 ||
                trainingSlots != 0 && (trainingXpPerHour == 0 || trainingXpPool == 0))
                throw new ArgumentException("Invalid local Training Grounds rules.");
            var training = trainingSlots == 0 ? null : new MercenariesTrainingRules(trainingSlots, trainingXpPerHour, trainingXpPool);
            var tasks = ParseTasks(localTaskRules, admission);
            var daily = dailySlots == 0 ? null : new MercenariesDailyRules(dailySlots, dailyRewardCoins, dailyActiveLimit);
            byte[] villageBytes = null;
            if (villageRules != null || !string.IsNullOrWhiteSpace(independentlyTrustedVillageSha256))
            {
                if (villageRules == null || string.IsNullOrWhiteSpace(independentlyTrustedVillageSha256))
                    throw new ArgumentException("Village rules require an independent review pin.");
                villageBytes = CopyBounded(villageRules);
            }
            var season = ParseSeason(pitSeasonDays, pitSeasonStartingRating, pitSeasonMinimumGames, pitSeasonTiers);
            return new MercenariesRuntimeContent(admission, levelTable, tasks, training, daily, villageBytes,
                independentlyTrustedVillageSha256, season, scalePitStats);
        }

        internal bool IsReady(LocalProfile profile)
        {
            if (profile == null) return false;
            // Constructing this adapter verifies all admitted progression rows;
            // it does not write a profile, initialize or recover any mode.
            var mode = new MercenariesMode(profile, admission, levels, tasks, scalePitStats: scalePitStats);
            BuildVillage(mode.Progression); // independently reviewed Village rows must also be valid
            if (!admission.StarterIds.All(id => HasStarterAbility(id))) return false;
            var state = profile.MercenariesSnapshot();
            int owned = state == null ? admission.StarterIds.Count : state.Collection.Count(row => row.Owned
                && admission.IsAdmitted(MercenariesContentKind.Unit, row.Id)
                && admission.Catalog.Find(MercenariesContentKind.Unit, row.Id).Collectible);
            return owned > 0 && mode.BountyIds.Count > 0 || owned >= 6 && mode.TeamIds.Count > 0;
        }

        private bool HasStarterAbility(int id) => admission.Catalog.Find(MercenariesContentKind.Unit, id).Abilities.Any(
            ability => admission.Catalog.Find(MercenariesContentKind.Ability, ability).UnlockLevel == 1);

        internal MercenariesPresentation Open(LocalProfile profile, Func<LocalProfile> currentProfile)
        {
            if (!IsReady(profile)) throw new InvalidOperationException("No playable approved Mercenaries content.");
            var progression = new MercenariesMode(profile, admission, levels, tasks, scalePitStats: scalePitStats).Progression;
            return new MercenariesPresentation(profile, currentProfile, admission, levels, tasks, training, daily,
                BuildVillage(progression), seasonRules, scalePitStats);
        }

        private MercenariesVillageCatalog BuildVillage(MercenariesProgressionCatalog progression)
        {
            if (villageBytes == null) return null;
            using (var stream = new MemoryStream(villageBytes, false))
                return MercenariesVillageRulesReader.Read(stream, villagePin, admission, progression);
        }

        private static byte[] CopyBounded(Stream source)
        {
            using (var buffer = new MemoryStream())
            {
                var block = new byte[8192]; int count;
                while ((count = source.Read(block, 0, block.Length)) != 0)
                {
                    if (buffer.Length + count > 4000000) throw new FormatException("Local Village rules exceed the supported bound.");
                    buffer.Write(block, 0, count);
                }
                return buffer.ToArray();
            }
        }

        private static MercenariesPitSeasonRules ParseSeason(int days, int start, int minimumGames, string tiers)
        {
            if (days == 0) return null;
            var rows = new List<MercenariesPitSeasonTier>();
            foreach (string token in (tiers ?? "").Split(';'))
            {
                if (string.IsNullOrWhiteSpace(token)) continue;
                var c = token.Split(',');
                if (c.Length != 2 || !long.TryParse(c[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long amount))
                    throw new FormatException("Invalid local season tier.");
                rows.Add(new MercenariesPitSeasonTier(Number(c[0]), amount));
            }
            return new MercenariesPitSeasonRules(days, start, minimumGames, rows);
        }

        private static long[] ParseLevels(string value)
        {
            string[] tokens = (value ?? "").Split(',');
            if (tokens.Length < 1 || tokens.Length > 30) throw new ArgumentException("Invalid local Mercenaries XP thresholds.");
            var values = tokens.Select(token =>
            {
                if (!long.TryParse(token.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long n))
                    throw new ArgumentException("Invalid local Mercenaries XP threshold.");
                return n;
            }).ToArray();
            if (values[0] != 0 || values.Where((v, i) => i > 0 && v <= values[i - 1]).Any())
                throw new ArgumentException("Local Mercenaries XP thresholds must begin with zero and increase.");
            return values;
        }

        private static MercenaryPersonalTaskDefinition[] ParseTasks(string value, MercenariesContentAdmission admission)
        {
            if (string.IsNullOrWhiteSpace(value)) return Array.Empty<MercenaryPersonalTaskDefinition>();
            if (value.Length > 100000) throw new ArgumentException("Too many local Mercenaries task rules.");
            var tasks = new List<MercenaryPersonalTaskDefinition>();
            foreach (string line in value.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] c = line.Split(',');
                if (c.Length != 7) throw new FormatException("Invalid local task rule.");
                int taskId = Number(c[0]), quota = Number(c[1]), bountyId = Number(c[2]), actor = Number(c[3]), ability = Number(c[4]);
                if (!long.TryParse(c[5].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long coins))
                    throw new FormatException("Invalid local task coin reward.");
                string key = c[6].Trim();
                var row = admission.Catalog.Find(MercenariesContentKind.Task, taskId);
                if (!admission.IsAdmitted(MercenariesContentKind.Task, taskId) || row.Effect != key || row.Quota > 0)
                    throw new FormatException("Local task rule does not match an approved task.");
                CampfireObjective objective;
                switch (key)
                {
                    case "count-win": objective = CampfireObjective.CombatWin; break;
                    case "count-clear": objective = CampfireObjective.BountyClear; break;
                    case "count-ability": objective = CampfireObjective.AbilityUse; break;
                    case "damage-dealt": objective = CampfireObjective.DamageDealt; break;
                    case "healing-done": objective = CampfireObjective.HealingDone; break;
                    default: throw new FormatException("Local task objective is unimplemented.");
                }
                if (bountyId != 0 && !admission.IsAdmitted(MercenariesContentKind.Bounty, bountyId)
                    || actor != 0 && !admission.IsAdmitted(MercenariesContentKind.Unit, actor)
                    || ability != 0 && !admission.IsAdmitted(MercenariesContentKind.Ability, ability))
                    throw new FormatException("Local task references unapproved content.");
                tasks.Add(new MercenaryPersonalTaskDefinition(row.Owner,
                    new CampfireTask(taskId, objective, quota, bountyId, row.Owner, actor, ability), coins, row.PrerequisiteTask));
            }
            if (tasks.GroupBy(t => t.Task.Id).Any(g => g.Count() != 1)) throw new FormatException("Duplicate local task rule.");
            return tasks.ToArray();
        }

        private static int Number(string value)
        {
            if (!int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                throw new FormatException("Invalid integer in local task rule.");
            return n;
        }
    }
}
