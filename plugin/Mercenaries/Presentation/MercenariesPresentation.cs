using System;
using System.Collections.Generic;
using System.Linq;
using SoloStone.Mercenaries.Content;

namespace SoloStone.Mercenaries.Presentation
{
    // UI boundary for a mode-specific session. All writes go through the current
    // LocalProfile and all battle results through MercenariesBattle. The renderer
    // can only submit legal player choices, not scores/rewards/opponent commands.
    internal sealed class MercenariesPresentation
    {
        private readonly LocalProfile profile;
        private readonly Func<LocalProfile> currentProfile;
        private readonly MercenariesContentAdmission admission;
        private readonly MercenariesMode mode;
        private readonly MercenariesTrainingRules training;
        private readonly MercenariesDailyRules daily;
        private readonly MercenariesVillageCatalog village;
        private readonly MercenariesPitSeasonRules seasonRules;
        private readonly List<int> party = new List<int>();
        private readonly Dictionary<int, string> queued = new Dictionary<int, string>();
        private MercenariesBattle battle;
        private bool closed;

        internal MercenariesPresentation(LocalProfile profile, Func<LocalProfile> currentProfile,
            MercenariesContentAdmission admission, IEnumerable<long> xpThresholds,
            IEnumerable<MercenaryPersonalTaskDefinition> tasks = null, MercenariesTrainingRules training = null, MercenariesDailyRules daily = null, MercenariesVillageCatalog village = null,
            MercenariesPitSeasonRules seasonRules = null, bool scalePitStats = false)
        {
            this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
            this.currentProfile = currentProfile ?? throw new ArgumentNullException(nameof(currentProfile));
            this.admission = admission ?? throw new ArgumentNullException(nameof(admission));
            this.training = training;
            this.daily = daily;
            this.village = village;
            this.seasonRules = seasonRules;
            EnsureCurrent();
            mode = new MercenariesMode(profile, admission, xpThresholds, tasks, village, scalePitStats);
            // Readiness is checked without initializing a save. Opening the UI
            // itself is the explicit local request to initialize Mercenaries.
            if (mode.BountyIds.Count == 0 && mode.TeamIds.Count == 0)
                throw new InvalidOperationException("No admitted Mercenaries encounter or local team.");
            mode.Bootstrap();
            party.AddRange(State.Collection.Where(m => m.Owned && AdmittedUnit(m.Id)).Take(6).Select(m => m.Id));
        }

        internal bool IsCurrent => !closed && ReferenceEquals(profile, currentProfile());
        internal bool InBattle => battle != null;
        internal IReadOnlyList<int> Party => Array.AsReadOnly(party.ToArray());
        internal IReadOnlyList<int> BountyIds { get { EnsureCurrent(); return mode.BountyIds; } }
        internal IReadOnlyList<int> TeamIds { get { EnsureCurrent(); return mode.TeamIds; } }
        internal LocalMercenariesState State
        {
            get { EnsureCurrent(); return profile.MercenariesSnapshot() ?? throw new InvalidOperationException("Mercenaries save is unavailable."); }
        }

        internal IReadOnlyList<MercenariesCatalogRow> Mercenaries
        {
            get
            {
                EnsureCurrent();
                return Array.AsReadOnly(admission.Decisions.Where(d => d.Admitted && d.Row.Kind == MercenariesContentKind.Unit && d.Row.Collectible)
                    .Select(d => d.Row).OrderBy(r => r.Id).ToArray());
            }
        }

        internal MercenariesCatalogRow GetRow(MercenariesContentKind kind, int id)
        {
            EnsureCurrent();
            if (!admission.IsAdmitted(kind, id)) return null;
            return admission.Catalog.Find(kind, id);
        }

        private bool AdmittedUnit(int id)
        {
            return admission.IsAdmitted(MercenariesContentKind.Unit, id)
                && admission.Catalog.Find(MercenariesContentKind.Unit, id).Collectible;
        }

        internal void AddPartyMember(int mercenaryId)
        {
            Idle();
            if (party.Count >= 6 || party.Contains(mercenaryId) || !AdmittedUnit(mercenaryId)
                || !State.Collection.Any(m => m.Id == mercenaryId && m.Owned))
                throw new InvalidOperationException("Party needs up to six distinct owned, admitted mercenaries.");
            party.Add(mercenaryId);
        }

        internal void RemovePartyMember(int mercenaryId) { Idle(); party.Remove(mercenaryId); }

        internal void MovePartyMember(int id, int delta)
        {
            Idle();
            int old = party.IndexOf(id), next = old + delta;
            if (old < 0 || Math.Abs(delta) != 1 || next < 0 || next >= party.Count)
                throw new InvalidOperationException("Party member cannot move.");
            party.RemoveAt(old);
            party.Insert(next, id);
        }

        internal LocalMercenariesTeam SaveTeam(string existingId, string name)
        {
            Idle();
            return profile.SaveMercenariesTeam(existingId, name, party.ToArray());
        }

        internal void LoadTeam(string teamId)
        {
            Idle();
            var team = State.Teams.SingleOrDefault(t => t.Id == teamId) ?? throw new InvalidOperationException("Team no longer exists.");
            if (team.Party.Any(id => !AdmittedUnit(id) || !State.Collection.Any(m => m.Id == id && m.Owned)))
                throw new InvalidOperationException("Team includes an unavailable mercenary.");
            party.Clear();
            party.AddRange(team.Party);
        }

        internal void DeleteTeam(string id) { Idle(); profile.DeleteMercenariesTeam(id); }

        internal int Level(int mercenaryId)
        {
            var member = State.Collection.SingleOrDefault(m => m.Id == mercenaryId);
            return member == null || !member.Owned ? 0 : mode.Progression.Level(member.Experience);
        }

        internal int AbilityRank(int owner, int ability)
        {
            var member = State.Collection.SingleOrDefault(m => m.Id == owner);
            return member?.Owned == true ? LocalProfile.MercenaryAbilityRank(mode.Progression, member, ability) : 0;
        }

        internal int EquipmentRank(int owner, int item)
        {
            var member = State.Collection.SingleOrDefault(m => m.Id == owner);
            return member?.Owned == true ? LocalProfile.MercenaryEquipmentRank(mode.Progression, member, item) : 0;
        }

        internal void Craft(int id) { Idle(); profile.CraftMercenary(mode.Progression, id); }
        internal void UpgradeAbility(int owner, int ability, int expectedRank)
        { Idle(); profile.UpgradeMercenaryAbility(mode.Progression, owner, ability, expectedRank); }
        internal void UpgradeEquipment(int owner, int item, int expectedRank)
        { Idle(); profile.UpgradeMercenaryEquipment(mode.Progression, owner, item, expectedRank); }
        internal void Equip(int owner, int item) { Idle(); profile.EquipMercenary(mode.Progression, owner, item); }

        internal bool TrainingAvailable => training != null;
        internal string StartTraining(int mercenaryId, long nowTicks)
        { Idle(); RequireTraining(); return profile.StartMercenaryTraining(mode.Progression, training, mercenaryId, nowTicks); }
        internal long CollectTraining(int mercenaryId, string session, long nowTicks)
        { Idle(); RequireTraining(); return profile.CollectMercenaryTraining(mode.Progression, training, mercenaryId, session, nowTicks).XpGranted; }
        internal void StopTraining(int mercenaryId, string session)
        { Idle(); profile.StopMercenaryTraining(mercenaryId, session); }
        private void RequireTraining()
        { if (training == null) throw new InvalidOperationException("No reviewed local Training Grounds rules."); }

        internal bool TaskAvailable(int owner, int id) => GetRow(MercenariesContentKind.Task, id)?.Owner == owner && mode.Tasks.Find(owner, id) != null;
        internal IReadOnlyList<MercenariesCatalogRow> Tasks(int owner)
        {
            EnsureCurrent();
            return Array.AsReadOnly(admission.Decisions.Where(d => d.Admitted && d.Row.Kind == MercenariesContentKind.Task &&
                d.Row.Owner == owner && mode.Tasks.Find(owner, d.Row.Id) != null).Select(d => d.Row).OrderBy(r => r.Id).ToArray());
        }
        internal void AcceptTask(int owner, int id) { Idle(); profile.AcceptMercenaryTask(mode.Tasks, owner, id); }
        internal void ClaimTask(int owner, int id) { Idle(); profile.ClaimMercenaryTask(mode.Tasks, owner, id); }

        internal MercenariesVillageCatalog VillageRules => village;
        internal bool SeasonAvailable => seasonRules != null;
        internal void InitializeVillage(int seed) { Idle(); profile.InitializeMercenariesVillage(RequireVillage(), seed); }
        internal void OpenPack(long expectedSequence) { Idle(); profile.OpenMercenariesPack(RequireVillage(), expectedSequence); }
        internal void BuyVillage(int offerId, long expectedSequence) { Idle(); profile.BuyMercenariesVillageOffer(RequireVillage(), offerId, expectedSequence); }
        internal void EquipPortrait(int owner, int portrait, long expectedSequence) { Idle(); profile.EquipMercenariesPortrait(RequireVillage(), owner, portrait, expectedSequence); }
        internal void ClaimVillageBounty(int bounty, long expectedSequence) { Idle(); profile.ClaimMercenariesVillageBountyReward(RequireVillage(), bounty, expectedSequence); }
        internal void UpgradeVillageBuilding(int building, int expectedRank, long expectedSequence) { Idle(); profile.UpgradeMercenariesVillageBuilding(RequireVillage(), building, expectedRank, expectedSequence); }
        internal void ConvertCoins(int owner, long expectedSequence) { Idle(); profile.ConvertMercenariesCoinsToRenown(RequireVillage(), new[] { owner }, expectedSequence); }
        internal void UpgradeMythic(int mercenary, MercenariesMythicKind kind, int item, int expectedRank, long expectedSequence)
        { Idle(); profile.UpgradeMercenariesMythic(RequireVillage(), mercenary, kind, item, expectedRank, expectedSequence); }
        private MercenariesVillageCatalog RequireVillage() => village ?? throw new InvalidOperationException("No independently approved Village rules.");
        internal void AdvanceSeason(int expectedId, DateTime utcNow)
        {
            Idle();
            if (seasonRules == null) throw new InvalidOperationException("No local Fighting Pit season rules.");
            profile.AdvanceMercenariesPitSeason(expectedId, seasonRules, utcNow,
                State.Collection.Where(m => m.Owned && AdmittedUnit(m.Id)).Select(m => m.Id).ToArray());
        }

        internal bool DailyAvailable => daily != null;
        internal void RefreshDaily(DateTime localDate)
        {
            Idle();
            if (daily == null) throw new InvalidOperationException("No local daily visitor rules.");
            // Local stable seed; already offered days are persisted and cannot regenerate.
            int seed = 17;
            var ids = State.Collection.Where(m => m.Owned && AdmittedUnit(m.Id)).Select(m => m.Id).OrderBy(id => id).ToArray();
            foreach (var id in ids) seed = unchecked(seed * 31 + id);
            profile.RefreshMercenariesDaily(localDate, seed, daily, mode.BountyIds, ids);
        }
        internal void AcceptDaily(string id) { Idle(); profile.AcceptMercenariesDaily(id); }
        internal void DeclineDaily(string id) { Idle(); profile.DeclineMercenariesDaily(id); }
        internal long ClaimDaily(string id) { Idle(); return profile.ClaimMercenariesDaily(id); }

        internal string StartBounty(int id, int seed, int combatRows)
        { Idle(); return mode.StartBounty(id, party.ToArray(), seed, combatRows); }
        internal void StartEncounter(string mapId, int nodeId, int seed)
        { Idle(); battle = mode.BeginBounty(mapId, nodeId, seed); queued.Clear(); }
        internal void RetireBounty(string map)
        { Idle(); profile.RetireMercenariesBounty(map); }
        internal void ChooseTreasure(string map, string offer, int owner, int treasure, int rank)
        { Idle(); profile.SelectMercenariesTreasure(map, offer, owner, treasure, rank); }
        internal void SkipTreasure(string map, string offer)
        { Idle(); profile.SkipMercenariesTreasure(map, offer); }
        internal void StartFightingPit(int seed)
        {
            Idle();
            if (party.Count != 6) throw new InvalidOperationException("Fighting Pit requires six mercenaries.");
            battle = mode.BeginPit(party.ToArray(), seed);
            queued.Clear();
        }

        internal CombatPhase Phase => Combat().Phase;
        internal CombatResult Result => Combat().Result;
        internal int Turn => Combat().Turn;
        internal IReadOnlyList<CombatantView> Units => Combat().Units;
        internal IReadOnlyList<CombatEvent> RecentEvents => Array.AsReadOnly(Combat().Events.Reverse().Take(20).Reverse().ToArray());
        internal int RequiredNomination => Combat().RequiredNomination(CombatSide.Player);
        internal string Queued(int actor) => queued.TryGetValue(actor, out string choice) ? choice : "";

        internal bool Deploy(int runtimeId) => Combat().TryDeploy(CombatSide.Player, runtimeId);
        internal bool ConfirmDeployment() => Combat().ConfirmNomination();
        internal IReadOnlyList<int> Targets(int actor, int ability)
        {
            var engine = Combat();
            var unit = engine.FindUnit(actor);
            if (unit == null || unit.Side != CombatSide.Player || unit.Zone != CombatZone.Active ||
                engine.Phase != CombatPhase.Preparation || ability < 0 || ability >= unit.Definition.Abilities.Count)
                return Array.Empty<int>();
            return engine.LegalTargets(actor, ability);
        }
        internal bool QueueAbility(int actor, int ability, int target)
        {
            var engine = Combat();
            if (!engine.TryChooseAction(CombatSide.Player, actor, ability, target)) return false;
            queued[actor] = engine.FindUnit(actor).Definition.Abilities[ability].Id + " → " + (target == 0 ? "automatic" : target.ToString());
            return true;
        }
        internal bool ClearAbility(int actor)
        {
            if (!Combat().ClearAction(CombatSide.Player, actor)) return false;
            queued.Remove(actor);
            return true;
        }
        internal bool ResolveTurn()
        {
            var engine = Combat();
            if (engine.Phase != CombatPhase.Preparation) return false;
            engine.ChooseAiActions(CombatSide.Opponent);
            if (!engine.ResolveTurn()) return false;
            queued.Clear();
            return true;
        }
        internal void Concede() { Combat().Concede(CombatSide.Player); }
        internal CombatResult FinishBattle()
        {
            var engine = Combat();
            if (engine.Result == CombatResult.Ongoing) throw new InvalidOperationException("The battle is not finished.");
            var result = engine.Result;
            battle.Settle(); // commit first; if it fails do not drop this retryable session
            battle = null;
            queued.Clear();
            return result;
        }

        // Disposal is exact to this session's token, never calls broad profile
        // recovery and never submits a result provided by an external UI.
        // If the active profile was replaced, no new profile is touched.
        internal void Close()
        {
            if (closed) return;
            if (!IsCurrent) { closed = true; battle = null; queued.Clear(); return; }
            if (battle != null)
            {
                if (battle.Combat.Result == CombatResult.Ongoing) battle.Interrupt();
                else battle.Settle();
                battle = null;
            }
            queued.Clear();
            closed = true;
        }

        private void EnsureCurrent()
        {
            if (!IsCurrent) throw new InvalidOperationException("Mercenaries session is closed or its save is no longer selected.");
        }
        private void Idle()
        {
            EnsureCurrent();
            if (battle != null) throw new InvalidOperationException("Finish the current Mercenaries battle first.");
        }
        private MercenariesCombat Combat()
        {
            EnsureCurrent();
            return battle?.Combat ?? throw new InvalidOperationException("No active Mercenaries battle.");
        }
    }
}
