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
        internal MercenariesMode(LocalProfile profile, MercenariesContentCatalog catalog,
            Func<MercenariesCatalogRow, bool> verifiedProvenance, IEnumerable<long> xpTable, IEnumerable<MercenaryPersonalTaskDefinition> taskRules = null)
            : this(profile, MercenariesContentAdmission.Evaluate(catalog, row => verifiedProvenance(row) && ValidRuntimeRow(row), Supports), xpTable, taskRules) { }

        internal MercenariesMode(LocalProfile profile, MercenariesContentAdmission admission, IEnumerable<long> xpTable, IEnumerable<MercenaryPersonalTaskDefinition> taskRules = null)
        {
            this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
            this.admission = admission ?? throw new ArgumentNullException(nameof(admission));
            var taskRows = (taskRules ?? Enumerable.Empty<MercenaryPersonalTaskDefinition>()).ToArray();
            foreach (var def in taskRows)
            {
                var row = Row(MercenariesContentKind.Task, def.Task.Id);
                if (row.Owner != def.MercenaryId || row.Effect != TaskEffect(def.Task.Objective))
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
                case MercenariesContentKind.Ability: return new[] { "strike", "damage", "heal", "buff", "damage-all", "heal-all", "buff-all", "buff-self", "shield", "shield-self", "freeze", "root", "taunt", "stealth", "speed" }.Contains(effect);
                case MercenariesContentKind.Equipment: return effect == "attack-health";
                case MercenariesContentKind.Passive: return effect == "start-taunt" || effect == "start-shield";
                case MercenariesContentKind.Treasure: return effect == "start-shield" || effect == "start-taunt";
                case MercenariesContentKind.Task: return Enum.GetValues(typeof(CampfireObjective)).Cast<CampfireObjective>().Any(o => effect == TaskEffect(o));
                default: return false;
            }
        }

        private static bool ValidRuntimeRow(MercenariesCatalogRow row)
        {
            if (row.Kind != MercenariesContentKind.Ability && row.Kind != MercenariesContentKind.Equipment) return true;
            return row.Ranks.All(r => {
                switch (row.Effect)
                {
                    case "strike": case "shield": case "shield-self": return r.Amount == 0 && r.Secondary == 0;
                    case "damage": case "damage-all": case "heal": case "heal-all": return r.Amount > 0 && r.Secondary == 0;
                    case "freeze": case "root": case "taunt": case "stealth": return r.Amount >= 1 && r.Amount <= 100 && r.Secondary == 0;
                    case "speed": return r.Amount >= -100 && r.Amount <= 100 && r.Amount != 0 && r.Secondary == 0;
                    case "buff": case "buff-all": case "buff-self": case "attack-health": return r.Amount >= 0 && r.Secondary >= 0;
                    default: return false;
                }
            });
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
        internal IReadOnlyList<int> BountyIds => Array.AsReadOnly(admission.BountyIds.Where(id => {
            var b = Row(MercenariesContentKind.Bounty, id);
            var encounters = b.Encounters.Select(e => Row(MercenariesContentKind.Encounter, e)).ToArray();
            return encounters.Count(e => e.Boss) == 1 && encounters.Count(e => !e.Boss) >= 2;
        }).ToArray());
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
            eliteIds = eliteIds ?? Array.Empty<int>();
            var route = AdmittedBounty.Generate(admission, id, seed, combatRows, encounters.Where(e => !e.Boss && !eliteIds.Contains(e.Id)).Select(e => e.Id).ToArray(), eliteIds);
            foreach (int member in party) Row(MercenariesContentKind.Unit, member);
            var nodes = route.Select(n => new LocalMercenariesNode { Id = n.Id, Row = n.Row,
                Kind = (MercenariesNodeKind)n.Kind, EncounterId = n.EncounterId, Children = n.Children.ToList() }).ToArray();
            return profile.StartMercenariesBounty(id, party, nodes, debug);
        }

        private CombatAbility Ability(MercenariesCatalogRow definition, int rank)
        {
            if (rank < 0 || rank > definition.Ranks.Count) throw new InvalidOperationException("Unavailable ability rank.");
            var r = definition.Ranks[Math.Max(1, rank) - 1];
            bool unlocked = rank > 0;
            var recipients = EffectRecipients.Selected;
            var target = TargetMode.Enemy;
            CombatEffectKind kind;
            switch (definition.Effect)
            {
                case "strike": kind = CombatEffectKind.Strike; break;
                case "damage": kind = CombatEffectKind.Damage; break;
                case "damage-all": kind = CombatEffectKind.Damage; recipients = EffectRecipients.AllEnemies; target = TargetMode.None; break;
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
            return new CombatAbility(definition.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Speed,
                r.Cooldown, target, new[] { new CombatEffect(kind, recipients, r.Amount, r.Secondary) }, unlocked);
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
            IReadOnlyList<int> encounterPassives, IReadOnlyList<string> heldEffects)
        {
            var u = Row(MercenariesContentKind.Unit, id);
            var abilities = u.Abilities.Select(a => Ability(Row(MercenariesContentKind.Ability, a),
                member == null ? 1 : LocalProfile.MercenaryAbilityRank(progression, member, a))).ToArray();
            int attack = u.Attack, health = u.Health;
            int equipId = member?.EquippedEquipmentId ?? aiEquipment;
            if (equipId != 0)
            {
                var equipment = Row(MercenariesContentKind.Equipment, equipId);
                if (equipment.Owner != id) throw new InvalidOperationException("Equipment mismatch.");
                int rank = member == null ? 1 : LocalProfile.MercenaryEquipmentRank(progression, member, equipId);
                if (rank < 1 || rank > equipment.Ranks.Count) throw new InvalidOperationException("Unavailable equipment rank.");
                var e = equipment.Ranks[rank - 1];
                attack = checked(attack + e.Amount); health = checked(health + e.Secondary);
            }
            var effects = encounterPassives.Select(p => Row(MercenariesContentKind.Passive, p).Effect).Concat(heldEffects).ToArray();
            return new CombatantDefinition(id.ToString(System.Globalization.CultureInfo.InvariantCulture), Role(u.Role),
                attack, health, abilities, permanentTaunt: effects.Contains("start-taunt"), startsShielded: effects.Contains("start-shield"));
        }

        private CombatantDefinition PlayerUnit(LocalMercenariesState state, int id, IReadOnlyList<string> heldEffects)
        {
            var member = state.Collection.SingleOrDefault(m => m.Id == id && m.Owned)
                ?? throw new InvalidOperationException("Mercenary not owned.");
            return Unit(id, member, 0, Array.Empty<int>(), heldEffects);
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
            var enemy = encounter.Units.Select(id => Unit(id, null, 0, encounter.Passives, Array.Empty<string>()));
            var combat = new MercenariesCombat(player, enemy, seed);
            var token = profile.BeginMercenariesFight(mapId, nodeId);
            return new MercenariesBattle(profile, combat, token, null, run.Party.ToArray(), node.Kind,
                bounty.Treasures.Select(id => new TreasureDefinition(id, 1, Array.Empty<int>())).ToArray(), seed, tasks, bounty.Id, progression.MaximumExperience);
        }

        internal MercenariesBattle BeginPit(IReadOnlyList<int> party, int seed, bool debug = false)
        {
            var state = State();
            var pool = admission.TeamIds.Select(id => {
                var team = Row(MercenariesContentKind.Team, id);
                return new MercenariesPitOpponent { Id = id, Rating = 0, Party = team.Members.Select(m => m.Unit).ToArray() };
            }).ToArray();
            var pit = state.FightingPit;
            var opponent = MercenariesPitRules.Pick(pit?.Rating ?? 0, pit?.History ?? new List<LocalMercenariesPitResult>(), pool, seed);
            var enemyTeam = Row(MercenariesContentKind.Team, opponent.Id);
            var combat = new MercenariesCombat(party.Select(id => PlayerUnit(state, id, Array.Empty<string>())),
                enemyTeam.Members.Select(m => Unit(m.Unit, null, m.Equipment, Array.Empty<int>(), Array.Empty<string>())), seed, 50);
            var token = profile.BeginMercenariesPit(party, pool, seed, debug);
            return new MercenariesBattle(profile, combat, null, token, party.ToArray(), MercenariesNodeKind.Combat, Array.Empty<TreasureDefinition>(), seed, null, 0, progression.MaximumExperience);
        }

        private IReadOnlyList<string> HeldEffects(LocalMercenariesRun run, int id)
        {
            // Run-scoped effects never appear in Fighting Pit or normal Hearthstone.
            return run.HeldTreasures.Where(t => t.MercenaryId == id)
                .Select(t => Row(MercenariesContentKind.Treasure, t.Treasure.TreasureId).Effect).ToArray();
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
        private readonly int seed, bountyId;
        private readonly long maxExperience;
        private readonly MercenariesTaskCatalog tasks;
        private bool settled;
        internal MercenariesCombat Combat { get; }

        internal MercenariesBattle(LocalProfile profile, MercenariesCombat combat, MercenariesFightToken bounty,
            MercenariesPitToken pit, int[] party, MercenariesNodeKind node, TreasureDefinition[] treasures, int seed, MercenariesTaskCatalog tasks, int bountyId, long maxExperience)
        { this.profile = profile; Combat = combat; this.bounty = bounty; this.pit = pit; this.party = party; this.node = node; this.treasures = treasures; this.seed = seed; this.tasks = tasks; this.bountyId = bountyId; this.maxExperience = maxExperience; }

        internal void MarkDebug()
        {
            if (bounty != null) profile.MarkMercenariesDebugFight(bounty);
            else profile.MarkMercenariesPitDebug(pit);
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
                    ? new MercenariesTreasureOfferSpec { MercenaryId = party[Math.Abs(seed % party.Length)], BountyLevel = 1, Seed = seed, Admitted = treasures } : null;
                profile.ResolveMercenariesFight(bounty, win ? MercenariesFightOutcome.Won : draw ? MercenariesFightOutcome.Tied : conceded ? MercenariesFightOutcome.Conceded : MercenariesFightOutcome.Lost,
                    Combat.Turn, xp, progression: new MercenariesSettlementProgression(tasks, DateTime.UtcNow.Ticks, TimeSpan.FromMinutes(30).Ticks, TaskEvents()), treasure: offer);
            }
            else profile.ResolveMercenariesPit(pit, win ? MercenariesPitOutcome.Won : draw ? MercenariesPitOutcome.Tied : conceded ? MercenariesPitOutcome.Conceded : MercenariesPitOutcome.Lost,
                Combat.Turn, xp);
            settled = true;
        }
    }
}
