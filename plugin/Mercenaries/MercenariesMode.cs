using System;
using System.Collections.Generic;
using System.Linq;
using SoloStone.Mercenaries.Bounty;
using SoloStone.Mercenaries.Content;

namespace SoloStone.Mercenaries
{
    // Headless mode coordinator. It is not a native client transport or a
    // content importer. Only immutable, independently admitted rows reach a
    // fight; the combat result is taken from the mode engine, not a caller's
    // claimed win. The UI and live-client presentation can use this boundary.
    internal sealed class MercenariesMode
    {
        private readonly LocalProfile profile;
        private readonly MercenariesContentAdmission admission;
        private readonly MercenariesProgressionCatalog progression;
        private readonly MercenariesTaskCatalog tasks;
        private readonly MercenariesVillageCatalog villageRules;
        private readonly bool scalePitStats;
        internal MercenariesMode(LocalProfile profile, MercenariesContentCatalog catalog,
            Func<MercenariesCatalogRow, bool> verifiedProvenance, IEnumerable<long> xpTable, IEnumerable<MercenaryPersonalTaskDefinition> taskRules = null, MercenariesVillageCatalog villageRules = null, bool scalePitStats = false)
            : this(profile, MercenariesContentAdmission.Evaluate(catalog, row => verifiedProvenance(row) && ValidRuntimeRow(row), Supports), xpTable, taskRules, villageRules, scalePitStats) { }

        internal MercenariesMode(LocalProfile profile, MercenariesContentAdmission admission, IEnumerable<long> xpTable, IEnumerable<MercenaryPersonalTaskDefinition> taskRules = null, MercenariesVillageCatalog villageRules = null, bool scalePitStats = false)
        {
            this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
            this.admission = admission ?? throw new ArgumentNullException(nameof(admission));
            this.villageRules = villageRules;
            this.scalePitStats = scalePitStats;
            var supplied = (taskRules ?? Enumerable.Empty<MercenaryPersonalTaskDefinition>()).ToArray();
            var authored = admission.Decisions.Where(d => d.Admitted && d.Row.Kind == MercenariesContentKind.Task && d.Row.Quota > 0)
                .Select(d => d.Row).Select(r => new MercenaryPersonalTaskDefinition(r.Owner,
                    new CampfireTask(r.Id, TaskObjective(r.Effect), r.Quota, r.Bounty, r.Owner, r.Actor, r.Ability),
                    r.CoinReward, r.PrerequisiteTask)).ToArray();
            var taskRows = supplied.Concat(authored.Where(a => !supplied.Any(s => s.Task.Id == a.Task.Id))).ToArray();
            foreach (var def in taskRows)
            {
                var row = Row(MercenariesContentKind.Task, def.Task.Id);
                if (row.Owner != def.MercenaryId || row.Effect != TaskEffect(def.Task.Objective) || row.PrerequisiteTask != def.PrerequisiteTaskId
                    || row.Quota > 0 && (row.Quota != def.Task.Quota || row.CoinReward != def.CoinReward || row.Bounty != def.Task.BountyId || row.Actor != def.Task.ActorId || row.Ability != def.Task.AbilityId))
                    throw new InvalidOperationException("Task rules do not match admitted content.");
            }
            tasks = new MercenariesTaskCatalog(taskRows);
            var units = admission.Decisions.Where(d => d.Admitted && d.Row.Kind == MercenariesContentKind.Unit && d.Row.Collectible)
                .Select(d => d.Row).ToArray();
            if (units.Length == 0) throw new InvalidOperationException("No admitted Mercenaries collection.");
            progression = new MercenariesProgressionCatalog(xpTable, units.Select(u => new MercenaryProgressionDefinition(u.Id, u.CraftCost,
                u.Abilities.Select(id => {
                    var a = Row(MercenariesContentKind.Ability, id);
                    return new MercenaryAbilityProgression(id, a.UnlockLevel, a.Ranks.Skip(1).Select(r => (long)r.Cost).ToArray());
                }), u.Equipment.Select(id => {
                    var e = Row(MercenariesContentKind.Equipment, id);
                    return new MercenaryEquipmentProgression(id, 1, MercenariesEquipmentUnlockKind.Level, e.UnlockLevel,
                        e.Ranks.Skip(1).Select(r => (long)r.Cost).ToArray());
                }))));
        }

        // Only exact effect keys with actual handlers below. Unknown and
        // unavailable original effects fail admission, never become no-ops.
        internal static bool Supports(MercenariesContentKind kind, string effect)
        {
            switch (kind)
            {
                case MercenariesContentKind.Ability: return new[] { "strike", "damage", "heal", "buff", "damage-all", "heal-all", "buff-all", "buff-self", "shield", "shield-self", "freeze", "root", "taunt", "stealth", "speed", "multi-hit", "damage-adjacent", "damage-cleave", "damage-random", "attack-debuff", "damage-reduction", "school-power", "school-weakness", "bleed", "poison", "cleanse", "summon" }.Contains(effect);
                case MercenariesContentKind.Equipment: return effect == "attack-health";
                case MercenariesContentKind.Passive: case MercenariesContentKind.Treasure:
                    return new[] { "start-taunt", "start-shield", "deploy-heal-self", "deploy-buff-self", "end-turn-heal-self",
                        "end-turn-damage-enemies", "death-damage-enemies", "damaged-shield-self", "damaged-buff-self", "ally-resolved-heal-self" }.Contains(effect);
                case MercenariesContentKind.Task: return Enum.GetValues(typeof(CampfireObjective)).Cast<CampfireObjective>().Any(o => effect == TaskEffect(o));
                default: return false;
            }
        }

        internal static bool ValidRuntimeRow(MercenariesCatalogRow row)
        {
            if (row.Kind == MercenariesContentKind.Unit) return TryMetadata(row.Tribe, CombatTribe.None, out _);
            if (row.Kind == MercenariesContentKind.Ability)
            {
                if (!TryMetadata(row.School, CombatSchool.None, out CombatSchool school)
                    || !TryMetadata(row.Condition, CombatEffectCondition.Always, out CombatEffectCondition condition)
                    || !TryMetadata(row.ConditionSchool, school, out CombatSchool conditionSchool)
                    || !TryMetadata(row.ConditionTribe, CombatTribe.None, out CombatTribe conditionTribe)
                    || row.Hits != 1 && row.Effect != "multi-hit"
                    || (condition == CombatEffectCondition.PriorAllySchool ? conditionSchool == CombatSchool.None : row.ConditionSchool != null)
                    || ((condition == CombatEffectCondition.PriorAllyTribe || condition == CombatEffectCondition.AllyOfTribe || condition == CombatEffectCondition.TargetOfTribe) != (conditionTribe != CombatTribe.None))
                    || (row.Effect == "school-power" || row.Effect == "school-weakness") && school == CombatSchool.None) return false;
            }
            if (row.Kind == MercenariesContentKind.Passive || row.Kind == MercenariesContentKind.Treasure)
            {
                if (!TryMetadata(row.School, CombatSchool.None, out _)) return false;
                switch (row.Effect) {
                    case "start-shield": case "start-taunt": case "damaged-shield-self": return row.Amount == 0 && row.Secondary == 0;
                    case "deploy-buff-self": case "damaged-buff-self": return row.Amount >= 0 && row.Secondary >= 0 && (row.Amount > 0 || row.Secondary > 0);
                    case "deploy-heal-self": case "end-turn-heal-self": case "end-turn-damage-enemies": case "death-damage-enemies":
                    case "ally-resolved-heal-self": return row.Amount > 0 && row.Secondary == 0;
                    default: return false;
                }
            }
            if (row.Kind != MercenariesContentKind.Ability && row.Kind != MercenariesContentKind.Equipment) return true;
            return row.Ranks.All(r => {
                switch (row.Effect)
                {
                    case "strike": case "shield": case "shield-self": case "cleanse": case "summon": return r.Amount == 0 && r.Secondary == 0;
                    case "damage": case "damage-all": case "damage-adjacent": case "damage-cleave": case "damage-random": case "multi-hit":
                    case "heal": case "heal-all": case "attack-debuff": case "damage-reduction": case "school-power": case "school-weakness": case "bleed": return r.Amount > 0 && r.Secondary == 0;
                    case "freeze": case "root": case "taunt": case "stealth": case "poison": return r.Amount >= 1 && r.Amount <= 100 && r.Secondary == 0;
                    case "speed": return r.Amount >= -100 && r.Amount <= 100 && r.Amount != 0 && r.Secondary == 0;
                    case "buff": case "buff-all": case "buff-self": case "attack-health": return r.Amount >= 0 && r.Secondary >= 0;
                    default: return false;
                }
            });
        }

        private static bool TryMetadata<T>(string name, T fallback, out T value) where T : struct
        {
            value = fallback;
            if (name == null) return true;
            foreach (string known in Enum.GetNames(typeof(T))) if (string.Equals(name, known, StringComparison.OrdinalIgnoreCase))
            { value = (T)Enum.Parse(typeof(T), known); return true; }
            return false;
        }

        private static T Metadata<T>(string name, T fallback) where T : struct =>
            TryMetadata(name, fallback, out T value) ? value : throw new InvalidOperationException("Unsupported Mercenaries effect metadata.");

        private static CampfireObjective TaskObjective(string effect)
        {
            foreach (CampfireObjective objective in Enum.GetValues(typeof(CampfireObjective)))
                if (TaskEffect(objective) == effect) return objective;
            throw new InvalidOperationException("Unsupported task objective.");
        }

        private static string TaskEffect(CampfireObjective objective)
        {
            switch (objective)
            {
                case CampfireObjective.CombatWin: return "count-win";
                case CampfireObjective.BountyClear: return "count-clear";
                case CampfireObjective.AbilityUse: return "count-ability";
                case CampfireObjective.DamageDealt: return "damage-dealt";
                case CampfireObjective.HealingDone: return "healing-done";
                default: return null;
            }
        }

        internal void Bootstrap()
        {
            if (admission.StarterIds.Count == 0 || admission.StarterIds.Any(id => !Row(MercenariesContentKind.Unit, id).Abilities
                .Any(a => Row(MercenariesContentKind.Ability, a).UnlockLevel == 1)))
                throw new InvalidOperationException("No usable admitted starter collection.");
            if (profile.MercenariesSnapshot() == null) profile.InitializeMercenaries(admission.StarterIds);
        }
        internal MercenariesProgressionCatalog Progression => progression;
        internal MercenariesTaskCatalog Tasks => tasks;
        internal IReadOnlyList<int> BountyIds
        {
            get {
                var clears = profile.MercenariesSnapshot()?.Clears ?? new List<LocalMercenariesClear>();
                return Array.AsReadOnly(admission.BountyIds.Where(id => {
                    var b = Row(MercenariesContentKind.Bounty, id);
                    var encounters = b.Encounters.Select(e => Row(MercenariesContentKind.Encounter, e)).ToArray();
                    return (b.PrerequisiteBounty == 0 || clears.Any(c => c.BountyId == b.PrerequisiteBounty && c.Count > 0))
                        && encounters.Count(e => e.Boss) == 1 && encounters.Count(e => !e.Boss && !e.Elite) >= 2
                        && (b.CombatRows == 0 || b.CombatRows <= 3 || encounters.Count(e => e.Elite) != 1);
                }).ToArray());
            }
        }
        internal IReadOnlyList<int> TeamIds => admission.TeamIds;

        private MercenariesCatalogRow Row(MercenariesContentKind kind, int id)
        {
            if (!admission.IsAdmitted(kind, id)) throw new InvalidOperationException("Mercenaries content is unavailable.");
            var row = admission.Catalog.Find(kind, id);
            if (!ValidRuntimeRow(row) || row.Effect != null && !Supports(kind, row.Effect)) throw new InvalidOperationException("Unsupported Mercenaries effect.");
            return row;
        }
        private LocalMercenariesState State() => profile.MercenariesSnapshot() ?? throw new InvalidOperationException("Mercenaries not initialized.");

        internal string StartBounty(int id, IReadOnlyList<int> party, int seed, int combatRows, bool debug = false, IReadOnlyList<int> eliteIds = null)
        {
            if (!BountyIds.Contains(id)) throw new InvalidOperationException("No playable admitted bounty layout.");
            var bounty = Row(MercenariesContentKind.Bounty, id);
            var encounters = bounty.Encounters.Select(e => Row(MercenariesContentKind.Encounter, e)).ToArray();
            var bosses = encounters.Where(e => e.Boss).ToArray();
            if (bosses.Length != 1) throw new InvalidOperationException("A native bounty needs one admitted final boss.");
            // Catalog v1 has no native elite marker; the approved local layout
            // may explicitly designate a subset. An absent layout means no elites.
            var reviewedElites = encounters.Where(e => e.Elite).Select(e => e.Id).ToArray();
            if (reviewedElites.Length != 0 && eliteIds != null && !reviewedElites.OrderBy(e => e).SequenceEqual(eliteIds.OrderBy(e => e)))
                throw new InvalidOperationException("Local elite layout does not match admitted encounter facts.");
            eliteIds = reviewedElites.Length != 0 ? reviewedElites : eliteIds ?? Array.Empty<int>();
            if (bounty.CombatRows != 0) combatRows = bounty.CombatRows;
            var route = AdmittedBounty.Generate(admission, id, seed, combatRows, encounters.Where(e => !e.Boss && !eliteIds.Contains(e.Id)).Select(e => e.Id).ToArray(), eliteIds);
            foreach (int member in party) Row(MercenariesContentKind.Unit, member);
            var nodes = route.Select(n => new LocalMercenariesNode { Id = n.Id, Row = n.Row,
                Kind = (MercenariesNodeKind)n.Kind, EncounterId = n.EncounterId, Children = n.Children.ToList() }).ToArray();
            return profile.StartMercenariesBounty(id, party, nodes, debug);
        }

        private CombatAbility Ability(MercenariesCatalogRow definition, int rank, int actorLevel)
        {
            if (rank < 0 || rank > definition.Ranks.Count) throw new InvalidOperationException("Unavailable ability rank.");
            var r = definition.Ranks[Math.Max(1, rank) - 1];
            bool unlocked = rank > 0;
            var recipients = EffectRecipients.Selected;
            var target = TargetMode.Enemy;
            CombatantDefinition summon = null;
            CombatEffectKind kind;
            switch (definition.Effect)
            {
                case "strike": kind = CombatEffectKind.Strike; break;
                case "summon": kind = CombatEffectKind.Summon; recipients = EffectRecipients.Self; target = TargetMode.None;
                    summon = Unit(definition.SummonUnit, null, 0, Array.Empty<int>(), Array.Empty<MercenariesCatalogRow>(),
                        actorLevel, MercenariesPveProgression.Rank(actorLevel), 0, false, true); break;
                case "damage": kind = CombatEffectKind.Damage; break;
                case "damage-all": kind = CombatEffectKind.Damage; recipients = EffectRecipients.AllEnemies; target = TargetMode.None; break;
                case "damage-adjacent": kind = CombatEffectKind.Damage; recipients = EffectRecipients.AdjacentToSelected; break;
                case "damage-cleave": kind = CombatEffectKind.Damage; recipients = EffectRecipients.SelectedAndAdjacent; break;
                case "damage-random": kind = CombatEffectKind.Damage; recipients = EffectRecipients.RandomEnemy; target = TargetMode.None; break;
                case "multi-hit": kind = CombatEffectKind.MultiHit; break;
                case "attack-debuff": kind = CombatEffectKind.AttackDebuff; break;
                case "damage-reduction": kind = CombatEffectKind.DamageReduction; target = TargetMode.Friendly; break;
                case "school-power": kind = CombatEffectKind.SchoolPower; target = TargetMode.Friendly; break;
                case "school-weakness": kind = CombatEffectKind.SchoolWeakness; break;
                case "bleed": kind = CombatEffectKind.Bleed; break;
                case "poison": kind = CombatEffectKind.Poison; target = TargetMode.Friendly; break;
                case "cleanse": kind = CombatEffectKind.Cleanse; target = TargetMode.Friendly; break;
                case "heal": kind = CombatEffectKind.Heal; target = TargetMode.Friendly; break;
                case "heal-all": kind = CombatEffectKind.Heal; recipients = EffectRecipients.AllAllies; target = TargetMode.None; break;
                case "buff": kind = CombatEffectKind.Buff; target = TargetMode.Friendly; break;
                case "buff-all": kind = CombatEffectKind.Buff; recipients = EffectRecipients.AllAllies; target = TargetMode.None; break;
                case "buff-self": kind = CombatEffectKind.Buff; recipients = EffectRecipients.Self; target = TargetMode.None; break;
                case "shield": kind = CombatEffectKind.Shield; target = TargetMode.Friendly; break;
                case "shield-self": kind = CombatEffectKind.Shield; recipients = EffectRecipients.Self; target = TargetMode.None; break;
                case "freeze": kind = CombatEffectKind.Freeze; break;
                case "root": kind = CombatEffectKind.Root; break;
                case "taunt": kind = CombatEffectKind.Taunt; target = TargetMode.Friendly; break;
                case "stealth": kind = CombatEffectKind.Stealth; target = TargetMode.Friendly; break;
                case "speed": kind = CombatEffectKind.Speed; target = r.Amount < 0 ? TargetMode.Friendly : TargetMode.Enemy; break;
                default: throw new InvalidOperationException("Unregistered ability effect.");
            }
            var school = Metadata(definition.School, CombatSchool.None);
            var condition = Metadata(definition.Condition, CombatEffectCondition.Always);
            return new CombatAbility(definition.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Speed,
                r.Cooldown, target, new[] { new CombatEffect(kind, recipients, r.Amount, r.Secondary, summon: summon, school: school,
                    tribe: Metadata(definition.ConditionTribe, CombatTribe.None), condition: condition, hits: definition.Hits,
                    conditionSchool: definition.ConditionSchool == null ? (CombatSchool?)null : Metadata(definition.ConditionSchool, school)) }, unlocked, school);
        }

        private static MercenaryRole Role(MercenariesContentRole role)
        {
            switch (role)
            {
                case MercenariesContentRole.Protector: return MercenaryRole.Protector;
                case MercenariesContentRole.Fighter: return MercenaryRole.Fighter;
                case MercenariesContentRole.Caster: return MercenaryRole.Caster;
                default: return MercenaryRole.Neutral;
            }
        }

        private CombatantDefinition Unit(int id, LocalMercenaryProgress member, int aiEquipment,
            IReadOnlyList<int> encounterPassives, IReadOnlyList<MercenariesCatalogRow> heldEffects, int aiLevel = 1, int aiAbilityRank = 1, int aiEquipmentRank = 1, bool pitStats = false, bool isSummon = false)
        {
            var u = Row(MercenariesContentKind.Unit, id);
            int level = member == null ? aiLevel : progression.Level(member.Experience);
            var abilities = u.Abilities.Select(a => {
                var def = Row(MercenariesContentKind.Ability, a);
                return Ability(def, member == null ? aiLevel < def.UnlockLevel ? 0 : Math.Min(aiAbilityRank, def.Ranks.Count)
                    : LocalProfile.MercenaryAbilityRank(progression, member, a), level);
            }).ToArray();
            int attack = pitStats ? MercenariesPitRules.AttackAtLevel(u.Attack, level) : u.Attack;
            int health = pitStats ? MercenariesPitRules.HealthAtLevel(u.Health, level) : u.Health;
            if (u.LevelStats.Count != 0) {
                var stats = u.LevelStats.SingleOrDefault(x => x.Level == level) ?? throw new InvalidOperationException("Reviewed Mercenaries level stat row unavailable.");
                attack = stats.Attack; health = stats.Health;
            }
            int equipId = member?.EquippedEquipmentId ?? aiEquipment;
            if (equipId != 0)
            {
                var equipment = Row(MercenariesContentKind.Equipment, equipId);
                if (equipment.Owner != id) throw new InvalidOperationException("Equipment mismatch.");
                int rank = member == null ? aiLevel < equipment.UnlockLevel ? 0 : Math.Min(aiEquipmentRank, equipment.Ranks.Count)
                    : LocalProfile.MercenaryEquipmentRank(progression, member, equipId);
                if (member != null && rank == 0 || rank < 0 || rank > equipment.Ranks.Count) throw new InvalidOperationException("Unavailable equipment rank.");
                if (rank > 0) {
                    var e = equipment.Ranks[rank - 1];
                    attack = (int)Math.Min(100000, checked((long)attack + e.Amount)); health = (int)Math.Min(100000, checked((long)health + e.Secondary));
                }
            }
            var effects = encounterPassives.Select(p => Row(MercenariesContentKind.Passive, p))
                .Where(p => p.Owner == 0 || p.Owner == id).Concat(heldEffects).ToArray();
            var passives = effects.Where(e => e.Effect != "start-taunt" && e.Effect != "start-shield").Select(Passive).ToArray();
            return new CombatantDefinition(id.ToString(System.Globalization.CultureInfo.InvariantCulture), Role(u.Role),
                attack, health, abilities, isSummon: isSummon, permanentTaunt: effects.Any(e => e.Effect == "start-taunt"), startsShielded: effects.Any(e => e.Effect == "start-shield"),
                passives: passives, tribe: Metadata(u.Tribe, CombatTribe.None), effectiveLevel: level);
        }

        private static CombatPassive Passive(MercenariesCatalogRow row)
        {
            CombatEffectKind kind; PassiveTrigger trigger; var recipients = EffectRecipients.Self;
            switch (row.Effect) {
                case "deploy-heal-self": trigger = PassiveTrigger.Deployment; kind = CombatEffectKind.Heal; break;
                case "deploy-buff-self": trigger = PassiveTrigger.Deployment; kind = CombatEffectKind.Buff; break;
                case "end-turn-heal-self": trigger = PassiveTrigger.EndTurn; kind = CombatEffectKind.Heal; break;
                case "end-turn-damage-enemies": trigger = PassiveTrigger.EndTurn; kind = CombatEffectKind.Damage; recipients = EffectRecipients.AllEnemies; break;
                case "death-damage-enemies": trigger = PassiveTrigger.Death; kind = CombatEffectKind.Damage; recipients = EffectRecipients.AllEnemies; break;
                case "damaged-shield-self": trigger = PassiveTrigger.DamageTaken; kind = CombatEffectKind.Shield; break;
                case "damaged-buff-self": trigger = PassiveTrigger.DamageTaken; kind = CombatEffectKind.Buff; break;
                case "ally-resolved-heal-self": trigger = PassiveTrigger.AllyResolved; kind = CombatEffectKind.Heal; break;
                default: throw new InvalidOperationException("Unsupported Mercenaries passive.");
            }
            return new CombatPassive(trigger, new[] { new CombatEffect(kind, recipients, row.Amount, row.Secondary, school: Metadata(row.School, CombatSchool.None)) });
        }

        private CombatantDefinition PlayerUnit(LocalMercenariesState state, int id, IReadOnlyList<MercenariesCatalogRow> heldEffects, bool pitStats = false)
        {
            var member = state.Collection.SingleOrDefault(m => m.Id == id && m.Owned)
                ?? throw new InvalidOperationException("Mercenary not owned.");
            return Unit(id, member, 0, Array.Empty<int>(), heldEffects, pitStats: pitStats);
        }

        internal MercenariesBattle BeginBounty(string mapId, int nodeId, int seed)
        {
            var state = State();
            var run = state.Run;
            if (run?.Active != true || run.MapId != mapId) throw new InvalidOperationException("Invalid bounty.");
            var node = run.Nodes.Single(n => n.Id == nodeId);
            if (node.State != MercenariesNodeState.Unlocked) throw new InvalidOperationException("Locked bounty node.");
            var bounty = Row(MercenariesContentKind.Bounty, run.BountyId);
            if (!bounty.Encounters.Contains(node.EncounterId)) throw new InvalidOperationException("Encounter not admitted in bounty.");
            var encounter = Row(MercenariesContentKind.Encounter, node.EncounterId);
            var player = run.Party.Select(id => PlayerUnit(state, id, HeldEffects(run, id)));
            int enemyLevel = encounter.Level == 0 ? bounty.Level : encounter.Level;
            int enemyRank = encounter.AbilityRank == 0 ? MercenariesPveProgression.Rank(enemyLevel) : encounter.AbilityRank;
            var enemy = encounter.Units.Select(id => Unit(id, null, 0, encounter.Passives, Array.Empty<MercenariesCatalogRow>(), enemyLevel, enemyRank));
            var combat = new MercenariesCombat(player, enemy, seed);
            var token = profile.BeginMercenariesFight(mapId, nodeId);
            return new MercenariesBattle(profile, combat, token, null, run.Party.ToArray(), node.Kind,
                bounty.Treasures.Select(id => new TreasureDefinition(id, 1, Array.Empty<int>())).ToArray(), seed, tasks, bounty.Id, progression.MaximumExperience, villageRules, bounty.Level);
        }

        internal MercenariesBattle BeginPit(IReadOnlyList<int> party, int seed, bool debug = false)
        {
            var state = State();
            var pool = admission.TeamIds.Select(id => {
                var team = Row(MercenariesContentKind.Team, id);
                return new MercenariesPitOpponent { Id = id, Rating = team.Rating, Tier = team.Tier, PreferredLevel = team.PreferredLevel, Archetype = team.Archetype, Party = team.Members.Select(m => m.Unit).ToArray() };
            }).ToArray();
            var pit = state.FightingPit;
            var power = MercenariesPitPower.From(state, party, progression);
            var opponent = MercenariesPitRules.Pick(pit, pool, seed, power.AverageLevel);
            var plan = MercenariesPitRules.Progression(pit?.Rating ?? 0, opponent.Rating, power);
            var enemyTeam = Row(MercenariesContentKind.Team, opponent.Id);
            var combat = new MercenariesCombat(party.Select(id => PlayerUnit(state, id, Array.Empty<MercenariesCatalogRow>(), scalePitStats)),
                enemyTeam.Members.Select((m, i) => Unit(m.Unit, null, m.Equipment, Array.Empty<int>(), Array.Empty<MercenariesCatalogRow>(),
                    plan.Levels[i], plan.AbilityRank, plan.EquipmentRank, scalePitStats)), seed, 50);
            var token = profile.BeginMercenariesPit(party, pool, seed, debug, power: power);
            return new MercenariesBattle(profile, combat, null, token, party.ToArray(), MercenariesNodeKind.Combat, Array.Empty<TreasureDefinition>(), seed, null, 0, progression.MaximumExperience, null, 1);
        }

        private IReadOnlyList<MercenariesCatalogRow> HeldEffects(LocalMercenariesRun run, int id)
        {
            // Run-scoped effects never appear in Fighting Pit or normal Hearthstone.
            return run.HeldTreasures.Where(t => t.MercenaryId == id)
                .Select(t => Row(MercenariesContentKind.Treasure, t.Treasure.TreasureId)).ToArray();
        }
    }

    internal sealed class MercenariesBattle
    {
        private readonly LocalProfile profile;
        private readonly MercenariesFightToken bounty;
        private readonly MercenariesPitToken pit;
        private readonly int[] party;
        private readonly MercenariesNodeKind node;
        private readonly TreasureDefinition[] treasures;
        private readonly int seed, bountyId, bountyLevel;
        private readonly long maxExperience;
        private readonly MercenariesTaskCatalog tasks;
        private readonly MercenariesVillageCatalog villageRules;
        private bool settled;
        internal MercenariesCombat Combat { get; }

        internal MercenariesBattle(LocalProfile profile, MercenariesCombat combat, MercenariesFightToken bounty,
            MercenariesPitToken pit, int[] party, MercenariesNodeKind node, TreasureDefinition[] treasures, int seed, MercenariesTaskCatalog tasks, int bountyId, long maxExperience, MercenariesVillageCatalog villageRules, int bountyLevel)
        { this.profile = profile; Combat = combat; this.bounty = bounty; this.pit = pit; this.party = party; this.node = node; this.treasures = treasures; this.seed = seed; this.tasks = tasks; this.bountyId = bountyId; this.maxExperience = maxExperience; this.villageRules = villageRules; this.bountyLevel = bountyLevel; }

        internal void MarkDebug()
        {
            if (bounty != null) profile.MarkMercenariesDebugFight(bounty);
            else profile.MarkMercenariesPitDebug(pit);
        }

        internal void Interrupt()
        {
            if (settled || Combat.Result != CombatResult.Ongoing)
                throw new InvalidOperationException("No ongoing Mercenaries battle to interrupt.");
            if (bounty != null) profile.ResolveMercenariesFight(bounty, MercenariesFightOutcome.Interrupted, 0);
            else profile.ResolveMercenariesPit(pit, MercenariesPitOutcome.Interrupted, 0);
            settled = true;
        }

        private IEnumerable<CampfireEvent> TaskEvents()
        {
            int index = 0;
            foreach (var e in Combat.Events)
            {
                index++;
                var actor = Combat.FindUnit(e.Actor);
                if (actor == null || actor.Side != CombatSide.Player || actor.Definition.IsSummon ||
                    !int.TryParse(actor.Definition.Id, out int id) || !party.Contains(id)) continue;
                CampfireObjective objective;
                int amount, ability = 0;
                if (e.Kind == CombatEventKind.Resolved && int.TryParse(e.Ability, out ability) && ability > 0)
                { objective = CampfireObjective.AbilityUse; amount = 1; }
                else if (e.Kind == CombatEventKind.Damage && e.Amount > 0)
                { objective = CampfireObjective.DamageDealt; amount = e.Amount; }
                else if (e.Kind == CombatEventKind.Healed && e.Amount > 0)
                { objective = CampfireObjective.HealingDone; amount = e.Amount; }
                else continue;
                yield return new CampfireEvent(bounty.FightId + ":action:" + index, objective, amount, bountyId, party, id, ability);
            }
        }

        internal void Settle()
        {
            if (settled || Combat.Result == CombatResult.Ongoing) throw new InvalidOperationException("No unsettled finished Mercenaries combat.");
            bool win = Combat.Result == CombatResult.PlayerWin;
            bool draw = Combat.Result == CombatResult.Draw;
            bool conceded = Combat.ConcededBy == CombatSide.Player;
            // These are intentionally local placeholder reward rules; no retail
            // currency table is claimed. A future admitted bounty reward table
            // may replace them without changing this transaction boundary.
            bool pitChest = pit != null && profile.MercenariesSnapshot().FightingPit.ChestWins == 4;
            var snapshot = profile.MercenariesSnapshot();
            var xp = win ? party.Select((id, i) => new MercenariesRewardDelta { MercenaryId = id,
                Experience = Math.Min(50, Math.Max(0, maxExperience - snapshot.Collection.Single(m => m.Id == id).Experience)),
                Coins = bounty != null ? node == MercenariesNodeKind.Boss ? 25 : 5 : pitChest && i < 3 ? 25 : 0 }).ToArray()
                : Array.Empty<MercenariesRewardDelta>();
            if (bounty != null)
            {
                var offer = win && node != MercenariesNodeKind.Boss && treasures.Length != 0
                    ? new MercenariesTreasureOfferSpec { MercenaryId = party[Math.Abs(seed % party.Length)], BountyLevel = bountyLevel, Seed = seed, Admitted = treasures } : null;
                profile.ResolveMercenariesFight(bounty, win ? MercenariesFightOutcome.Won : draw ? MercenariesFightOutcome.Tied : conceded ? MercenariesFightOutcome.Conceded : MercenariesFightOutcome.Lost,
                    Combat.Turn, xp, progression: new MercenariesSettlementProgression(tasks, DateTime.UtcNow.Ticks, TimeSpan.FromMinutes(30).Ticks, TaskEvents()), treasure: offer, villageRules: villageRules);
            }
            else profile.ResolveMercenariesPit(pit, win ? MercenariesPitOutcome.Won : draw ? MercenariesPitOutcome.Tied : conceded ? MercenariesPitOutcome.Conceded : MercenariesPitOutcome.Lost,
                Combat.Turn, xp);
            settled = true;
        }
    }
}
