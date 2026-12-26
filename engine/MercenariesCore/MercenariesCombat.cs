// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStone.Mercenaries
{
    /// <summary>
    /// The mode-scoped port of the standalone nomination, speed queue, targeting and role-damage rules.
    /// A battle is reproducible from its seed and submitted choices; it has no profile, client or shared engine state.
    /// Static ability/passive definitions are supplied by a separately admitted content catalog.
    /// </summary>
    public sealed class MercenariesCombat
    {
        private const int MaxParty = 6, MaxMercenaries = 3, MaxBoard = 6, MaxStat = 1000000;
        private const int MaxDeployments = 2048;
        private readonly List<Unit> units = new List<Unit>();
        private readonly List<CombatEvent> events = new List<CombatEvent>();
        private readonly List<Unit> deploymentQueue = new List<Unit>();
        private readonly Dictionary<int, Command> commands = new Dictionary<int, Command>();
        private readonly Dictionary<int, bool> playerFirst = new Dictionary<int, bool>();
        private uint randomState;
        private readonly int turnLimit;
        private int nextId, selection;
        private bool effectLimitReached, resolvingEndTurn;
        public int Turn { get; private set; }
        public CombatPhase Phase { get; private set; } = CombatPhase.Nomination;
        public CombatResult Result { get; private set; } = CombatResult.Ongoing;
        public CombatSide? ConcededBy { get; private set; }
        public IReadOnlyList<CombatantView> Units => Array.AsReadOnly(units.Select(View).ToArray());
        public IReadOnlyList<CombatEvent> Events => Array.AsReadOnly(events.ToArray());

        public MercenariesCombat(IEnumerable<CombatantDefinition> playerParty,
            IEnumerable<CombatantDefinition> opponentParty, int seed, int turnLimit = 200)
        {
            if (turnLimit < 1 || turnLimit > 1000) throw new ArgumentOutOfRangeException(nameof(turnLimit));
            this.turnLimit = turnLimit;
            randomState = unchecked((uint)seed) ^ 0x9e3779b9u;
            if (randomState == 0) randomState = 1;
            AddParty(playerParty, CombatSide.Player);
            AddParty(opponentParty, CombatSide.Opponent);
        }

        private sealed class Unit
        {
            public int Id, Position = -1, Attack, Hp, MaxHp, FreezeThrough, RootThrough, TauntThrough, StealthThrough,
                SpeedDelta, NextSpeedDelta, ActedTurn;
            public bool Shield;
            public CombatSide Side;
            public CombatZone Zone = CombatZone.Reserve;
            public CombatantDefinition Def;
            public int[] Cooldowns;
        }

        private sealed class Command
        {
            public Unit Actor;
            public int AbilityIndex, Target, Sequence;
            public int Speed => Math.Max(0, Math.Min(Math.Max(10, Ability.Speed), Ability.Speed + Actor.SpeedDelta));
            public CombatAbility Ability => Actor.Def.Abilities[AbilityIndex];
        }

        private void AddParty(IEnumerable<CombatantDefinition> party, CombatSide side)
        {
            var list = party?.ToArray() ?? throw new ArgumentNullException(nameof(party));
            if (list.Length < 1 || list.Length > MaxParty || list.Any(d => d == null || d.IsSummon) ||
                list.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() != list.Length)
                throw new ArgumentException("A starting party needs 1–6 unique non-summon definitions.");
            foreach (var definition in list) NewUnit(definition, side);
        }

        private Unit NewUnit(CombatantDefinition definition, CombatSide side)
        {
            var unit = new Unit
            {
                Id = ++nextId, Side = side, Def = definition, Hp = definition.Health,
                MaxHp = definition.Health, Attack = definition.Attack, Shield = definition.StartsShielded,
                Cooldowns = definition.Abilities.Select(a => a.Cooldown).ToArray()
            };
            units.Add(unit);
            return unit;
        }

        private Unit Get(int id) => units.FirstOrDefault(u => u.Id == id);
        private bool Active(Unit u) => u != null && u.Zone == CombatZone.Active && u.Hp > 0;
        private List<Unit> ActiveUnits(CombatSide side) => units.Where(u => u.Side == side && Active(u))
            .OrderBy(u => u.Position).ThenBy(u => u.Id).ToList();
        private bool Taunt(Unit u) => u.Def.PermanentTaunt || u.TauntThrough >= Math.Max(1, Turn);
        private bool Stealth(Unit u) => u.StealthThrough >= Math.Max(1, Turn);
        private bool Frozen(Unit u) => u.FreezeThrough >= Math.Max(1, Turn);
        private bool Rooted(Unit u) => u.RootThrough >= Math.Max(1, Turn);
        private static CombatSide Opposite(CombatSide side) => side == CombatSide.Player ? CombatSide.Opponent : CombatSide.Player;

        private CombatantView View(Unit u) => new CombatantView(u.Id, u.Def, u.Side, u.Zone, u.Position,
            u.Attack, u.Hp, u.MaxHp, u.Shield, Taunt(u), Stealth(u), Frozen(u), Rooted(u), u.Cooldowns);

        public CombatantView FindUnit(int runtimeId)
        {
            var unit = Get(runtimeId);
            return unit == null ? null : View(unit);
        }

        private void Emit(CombatEventKind kind, Unit actor = null, Unit target = null, string ability = null,
            int amount = 0, bool critical = false) =>
            events.Add(new CombatEvent(Turn, kind, actor?.Id ?? 0, target?.Id ?? 0, ability, amount,
                critical, target == null ? null : View(target)));

        // Explicit portable seed progression: no shared RNG or dependence on framework-specific Random implementation.
        private int Draw(int max)
        {
            if (max <= 0) throw new InvalidOperationException("An empty random choice is not legal.");
            uint bound = (uint)max, threshold = unchecked(0u - bound) % bound;
            uint value;
            do
            {
                randomState ^= randomState << 13;
                randomState ^= randomState >> 17;
                randomState ^= randomState << 5;
                value = randomState;
            } while (value < threshold);
            return (int)(value % bound);
        }

        public int RequiredNomination(CombatSide side)
        {
            if (!Enum.IsDefined(typeof(CombatSide), side)) throw new ArgumentOutOfRangeException(nameof(side));
            var active = ActiveUnits(side);
            int available = units.Count(u => u.Side == side && u.Zone == CombatZone.Reserve && u.Hp > 0);
            return Math.Max(0, Math.Min(available, Math.Min(MaxMercenaries - active.Count(u => !u.Def.IsSummon),
                MaxBoard - active.Count)));
        }

        public bool TryDeploy(CombatSide side, int runtimeId)
        {
            var u = Get(runtimeId);
            if (Phase != CombatPhase.Nomination || u == null || u.Side != side || u.Zone != CombatZone.Reserve ||
                u.Hp <= 0 || RequiredNomination(side) == 0) return false;
            Deploy(u, false);
            return true;
        }

        private void Deploy(Unit u, bool summoned)
        {
            var active = ActiveUnits(u.Side);
            u.Position = active.Count == 0 ? 0 : active.Max(a => a.Position) + 1;
            u.Zone = CombatZone.Active;
            Emit(summoned ? CombatEventKind.Summoned : CombatEventKind.Deployed, u, u);
            if (summoned) FirePassives(u, PassiveTrigger.Deployment);
            else deploymentQueue.Add(u);
        }

        public bool ConfirmNomination()
        {
            if (Phase != CombatPhase.Nomination) return false;
            foreach (var side in new[] { CombatSide.Player, CombatSide.Opponent })
                while (RequiredNomination(side) > 0 && Result == CombatResult.Ongoing)
                    TryDeploy(side, units.First(u => u.Side == side && u.Zone == CombatZone.Reserve && u.Hp > 0).Id);
            // Both boards must exist before opening/reinforcement passive effects. This prevents
            // the manual side's deployment effects from always missing the still-hidden opponent.
            var nominated = deploymentQueue.ToArray();
            deploymentQueue.Clear();
            foreach (var unit in nominated)
            {
                if (Active(unit)) FirePassives(unit, PassiveTrigger.Deployment);
                ProcessDeaths();
            }
            if (CheckResult()) return true;
            if (RequiredNomination(CombatSide.Player) == 0 && RequiredNomination(CombatSide.Opponent) == 0)
                BeginPreparation();
            return true;
        }

        private void BeginPreparation()
        {
            Turn++;
            commands.Clear();
            playerFirst.Clear();
            selection = 0;
            Phase = CombatPhase.Preparation;
            Emit(CombatEventKind.Preparation);
        }

        private List<Unit> LegalTargets(Unit actor, CombatAbility ability)
        {
            var legal = new List<Unit>();
            if (!Active(actor) || ability.TargetMode == TargetMode.None) return legal;
            var allies = ActiveUnits(actor.Side);
            var opponents = ActiveUnits(Opposite(actor.Side)).Where(u => !Stealth(u)).ToList();
            switch (ability.TargetMode)
            {
                case TargetMode.Enemy:
                    if (ability.IsAttack && opponents.Any(Taunt)) return opponents.Where(Taunt).ToList();
                    return opponents;
                case TargetMode.Friendly: return allies;
                case TargetMode.OtherFriendly: return allies.Where(u => u != actor).ToList();
                case TargetMode.AnyUnit: return allies.Concat(opponents).ToList();
                default: return legal;
            }
        }

        public IReadOnlyList<int> LegalTargets(int actorId, int abilityIndex)
        {
            var actor = Get(actorId);
            if (actor == null || abilityIndex < 0 || abilityIndex >= actor.Def.Abilities.Count)
                return Array.Empty<int>();
            return Array.AsReadOnly(LegalTargets(actor, actor.Def.Abilities[abilityIndex]).Select(u => u.Id).ToArray());
        }

        private bool Usable(Unit actor, int abilityIndex)
        {
            if (!Active(actor) || abilityIndex < 0 || abilityIndex >= actor.Def.Abilities.Count || Frozen(actor))
                return false;
            var ability = actor.Def.Abilities[abilityIndex];
            return ability.Unlocked && actor.Cooldowns[abilityIndex] == 0 && !(ability.IsAttack && Rooted(actor)) &&
                (ability.TargetMode == TargetMode.None || LegalTargets(actor, ability).Count != 0);
        }

        public bool TryChooseAction(CombatSide side, int actorId, int abilityIndex, int targetId = 0)
        {
            var actor = Get(actorId);
            if (Phase != CombatPhase.Preparation || actor == null || actor.Side != side || !Usable(actor, abilityIndex))
                return false;
            var ability = actor.Def.Abilities[abilityIndex];
            if (ability.TargetMode == TargetMode.None ? targetId != 0 :
                !LegalTargets(actor, ability).Any(u => u.Id == targetId)) return false;
            var command = new Command { Actor = actor, AbilityIndex = abilityIndex, Target = targetId, Sequence = ++selection };
            commands[actorId] = command;
            Emit(CombatEventKind.Queued, actor, Get(targetId), ability.Id, command.Speed);
            return true;
        }

        public bool ClearAction(CombatSide side, int actorId)
        {
            return Phase == CombatPhase.Preparation && Get(actorId)?.Side == side && commands.Remove(actorId);
        }

        // An offline pilot scores only the current board and its own usable abilities; it never examines
        // the opponent's queued actions, the identities of reserve units or future random draws.
        public int ChooseAiActions(CombatSide side)
        {
            if (Phase != CombatPhase.Preparation) return 0;
            int chosen = 0;
            foreach (var actor in ActiveUnits(side))
            {
                if (commands.ContainsKey(actor.Id)) continue;
                int bestScore = int.MinValue, bestAbility = -1, bestTarget = 0;
                for (int a = 0; a < actor.Def.Abilities.Count; a++)
                {
                    if (!Usable(actor, a)) continue;
                    var ability = actor.Def.Abilities[a];
                    var targets = ability.TargetMode == TargetMode.None ? new List<Unit> { null } : LegalTargets(actor, ability);
                    foreach (var target in targets)
                    {
                        int utility = 0;
                        bool hostileProgress = false;
                        foreach (var effect in ability.Effects)
                        {
                            utility += ScoreEffect(actor, effect, target, out bool damagesOpponent);
                            hostileProgress |= damagesOpponent;
                        }
                        // Do not queue an ineffective self-heal or zero-damage ability merely because it is fast.
                        // A real damaging action stays eligible even when retaliation or speed makes its estimate
                        // negative: passing forever against a shielded target cannot progress the battle.
                        if (utility <= 0 && !hostileProgress) continue;
                        int score = utility - ability.Speed;
                        if (score > bestScore)
                        {
                            bestScore = score; bestAbility = a; bestTarget = target?.Id ?? 0;
                        }
                    }
                }
                if (bestAbility >= 0 && TryChooseAction(side, actor.Id, bestAbility, bestTarget))
                    chosen++;
            }
            return chosen;
        }

        private int ScoreEffect(Unit actor, CombatEffect effect, Unit selected, out bool hostileProgress)
        {
            hostileProgress = false;
            if (effect.Kind == CombatEffectKind.Summon) return ActiveUnits(actor.Side).Count < MaxBoard ? 15 : 0;
            int score = 0;
            foreach (var target in EffectTargets(actor, effect.Recipients, selected))
            {
                bool ally = actor.Side == target.Side;
                int direction = ally ? 1 : -1;
                switch (effect.Kind)
                {
                    case CombatEffectKind.Damage:
                    case CombatEffectKind.Strike:
                        int damage = (effect.Kind == CombatEffectKind.Strike ? actor.Attack : effect.Amount) *
                            (HasRoleAdvantage(actor.Def.Role, target.Def.Role) ? 2 : 1);
                        int hit = target.Shield ? 0 : Math.Min(target.Hp, damage);
                        // A shield absorbs the hit but is removed by positive damage; value this as an
                        // opening for subsequent attacks, rather than as an ineffective action.
                        int shieldBreak = target.Shield && damage > 0 ? Math.Max(10, Math.Min(target.Hp, damage) * 5) : 0;
                        if (!ally && damage > 0) hostileProgress = true;
                        score -= direction * (hit * 10 + shieldBreak + (hit >= target.Hp ? 30 : 0));
                        if (effect.Kind == CombatEffectKind.Strike && !actor.Shield)
                            score -= Math.Min(actor.Hp, target.Attack * (HasRoleAdvantage(target.Def.Role, actor.Def.Role) ? 2 : 1)) * 3;
                        break;
                    case CombatEffectKind.Heal:
                        score += direction * Math.Min(target.MaxHp - target.Hp, effect.Amount) * 9;
                        break;
                    case CombatEffectKind.Buff:
                        score += direction * (Math.Min(MaxStat - target.Attack, effect.Amount) * 4 +
                            Math.Min(MaxStat - target.MaxHp, effect.Secondary) * 3);
                        break;
                    case CombatEffectKind.Root:
                        if (target.RootThrough < Turn + effect.Amount - 1 && target.Def.Abilities.Any(a => a.IsAttack && a.Unlocked))
                            score -= direction * 15;
                        break;
                    case CombatEffectKind.Freeze:
                        if (target.FreezeThrough < Turn + effect.Amount - 1)
                            score -= direction * 15;
                        break;
                    case CombatEffectKind.Shield:
                        if (!target.Shield) score += direction * 15;
                        break;
                    case CombatEffectKind.Speed:
                        int newSpeedDelta = Math.Max(-100, Math.Min(100, target.SpeedDelta + effect.Amount));
                        score -= direction * (newSpeedDelta - target.SpeedDelta) * 4;
                        break;
                    case CombatEffectKind.Taunt:
                        if (!target.Def.PermanentTaunt && target.TauntThrough < Turn + effect.Amount - 1)
                            score += direction * 7;
                        break;
                    case CombatEffectKind.Stealth:
                        if (target.StealthThrough < Turn + effect.Amount - 1) score += direction * 7;
                        break;
                }
            }
            return score;
        }

        public static bool HasRoleAdvantage(MercenaryRole source, MercenaryRole target) =>
            (source == MercenaryRole.Protector && target == MercenaryRole.Fighter) ||
            (source == MercenaryRole.Fighter && target == MercenaryRole.Caster) ||
            (source == MercenaryRole.Caster && target == MercenaryRole.Protector);

        private bool PlayerFirst(int speed)
        {
            if (!playerFirst.TryGetValue(speed, out bool first))
                playerFirst[speed] = first = Draw(2) == 0;
            return first;
        }

        private int CompareCommands(Command a, Command b)
        {
            int result = a.Speed.CompareTo(b.Speed);
            if (result != 0) return result;
            if (a.Actor.Side != b.Actor.Side)
                return (a.Actor.Side == CombatSide.Player) == playerFirst[a.Speed] ? -1 : 1;
            result = a.Sequence.CompareTo(b.Sequence);
            return result != 0 ? result : a.Actor.Id.CompareTo(b.Actor.Id);
        }

        // Player choices are never auto-filled. The caller may opt in to either-side AI before resolving.
        public bool ResolveTurn()
        {
            if (Phase != CombatPhase.Preparation) return false;
            Phase = CombatPhase.Combat;
            var remaining = commands.Values.ToList();
            commands.Clear();
            while (remaining.Count != 0 && Result == CombatResult.Ongoing)
            {
                // Roll each necessary tie in sorted order, independently of list sort implementation;
                // retain the same side priority if a mid-turn speed change later creates the same tie.
                foreach (int speed in remaining.GroupBy(c => c.Speed)
                    .Where(g => g.Any(c => c.Actor.Side == CombatSide.Player) && g.Any(c => c.Actor.Side == CombatSide.Opponent))
                    .Select(g => g.Key).OrderBy(s => s)) PlayerFirst(speed);
                remaining.Sort(CompareCommands);
                var next = remaining[0];
                remaining.RemoveAt(0);
                Execute(next);
                ProcessDeaths();
                if (CheckResult()) return true;
            }

            resolvingEndTurn = true;
            try
            {
                foreach (var unit in units.Where(Active).OrderBy(u => u.Side).ThenBy(u => u.Position).ToArray())
                {
                    if (Active(unit)) FirePassives(unit, PassiveTrigger.EndTurn);
                    ProcessDeaths();
                    if (CheckResult()) return true;
                }
            }
            finally { resolvingEndTurn = false; }
            foreach (var unit in units.Where(u => u.Zone != CombatZone.Defeated))
            {
                for (int i = 0; i < unit.Cooldowns.Length; i++)
                    if (unit.Cooldowns[i] > 0) unit.Cooldowns[i]--;
                unit.SpeedDelta = unit.NextSpeedDelta;
                unit.NextSpeedDelta = 0;
            }

            if (Turn >= turnLimit) { Finish(CombatResult.Draw); return true; }
            if (RequiredNomination(CombatSide.Player) > 0 || RequiredNomination(CombatSide.Opponent) > 0)
                Phase = CombatPhase.Nomination;
            else BeginPreparation();
            return true;
        }

        private void Execute(Command action)
        {
            var actor = action.Actor;
            var ability = action.Ability;
            // A prior action may freeze/root the actor, kill the target, or change attack legality.
            if (!Usable(actor, action.AbilityIndex))
            {
                Emit(CombatEventKind.Skipped, actor, Get(action.Target), ability.Id);
                return;
            }
            var selected = Get(action.Target);
            if (ability.TargetMode != TargetMode.None)
            {
                var legal = LegalTargets(actor, ability);
                if (!legal.Contains(selected)) selected = legal[Draw(legal.Count)];
            }
            Emit(CombatEventKind.Resolved, actor, selected, ability.Id, action.Speed);
            actor.ActedTurn = Turn;
            actor.Cooldowns[action.AbilityIndex] = ability.Cooldown + 1;
            foreach (var effect in ability.Effects)
            {
                if (!Active(actor)) break;
                ApplyEffect(actor, effect, selected, ability.Id);
                ProcessDeaths();
            }
        }

        private List<Unit> EffectTargets(Unit actor, EffectRecipients recipients, Unit selected)
        {
            switch (recipients)
            {
                case EffectRecipients.Selected: return Active(selected) ? new List<Unit> { selected } : new List<Unit>();
                case EffectRecipients.Self: return Active(actor) ? new List<Unit> { actor } : new List<Unit>();
                case EffectRecipients.AllAllies: return ActiveUnits(actor.Side);
                case EffectRecipients.AllEnemies: return ActiveUnits(Opposite(actor.Side));
                default: return new List<Unit>();
            }
        }

        private void ApplyEffect(Unit actor, CombatEffect effect, Unit selected, string ability)
        {
            if (effect.Kind == CombatEffectKind.Summon)
            {
                if (ActiveUnits(actor.Side).Count >= MaxBoard) return;
                if (nextId >= MaxDeployments) { effectLimitReached = true; return; }
                Deploy(NewUnit(effect.Summon, actor.Side), true);
                return;
            }
            foreach (var target in EffectTargets(actor, effect.Recipients, selected))
            {
                if (!Active(target)) continue;
                switch (effect.Kind)
                {
                    case CombatEffectKind.Strike:
                        if (!Active(actor)) break;
                        actor.StealthThrough = 0;
                        Emit(CombatEventKind.Attack, actor, target, ability, actor.Attack);
                        int retaliation = target.Attack;
                        // Both strikes occur before death processing; a killed defender still retaliates.
                        Damage(actor, target, actor.Attack, ability);
                        Damage(target, actor, retaliation, ability);
                        break;
                    case CombatEffectKind.Damage: Damage(actor, target, effect.Amount, ability); break;
                    case CombatEffectKind.Heal:
                        int healed = Math.Min(effect.Amount, target.MaxHp - target.Hp);
                        target.Hp += healed;
                        Emit(CombatEventKind.Healed, actor, target, ability, healed);
                        break;
                    case CombatEffectKind.Buff:
                        target.Attack = Math.Min(MaxStat, target.Attack + effect.Amount);
                        int hpGain = Math.Min(MaxStat - target.MaxHp, effect.Secondary);
                        target.MaxHp += hpGain; target.Hp += hpGain;
                        Emit(CombatEventKind.Buffed, actor, target, ability, hpGain);
                        break;
                    case CombatEffectKind.Freeze:
                        // A frozen unit that already acted must miss the next opportunity.
                        int frozenFrom = Math.Max(1, Turn + (resolvingEndTurn || (target.ActedTurn == Turn && Turn > 0) ? 1 : 0));
                        target.FreezeThrough = Math.Max(target.FreezeThrough, frozenFrom + effect.Amount - 1);
                        Emit(CombatEventKind.Status, actor, target, ability, effect.Amount); break;
                    case CombatEffectKind.Root:
                        target.RootThrough = Math.Max(target.RootThrough, Math.Max(1, Turn + (resolvingEndTurn ? 1 : 0)) + effect.Amount - 1);
                        Emit(CombatEventKind.Status, actor, target, ability, effect.Amount); break;
                    case CombatEffectKind.Taunt:
                        target.TauntThrough = Math.Max(target.TauntThrough, Math.Max(1, Turn + (resolvingEndTurn ? 1 : 0)) + effect.Amount - 1);
                        Emit(CombatEventKind.Status, actor, target, ability, effect.Amount); break;
                    case CombatEffectKind.Stealth:
                        target.StealthThrough = Math.Max(target.StealthThrough, Math.Max(1, Turn + (resolvingEndTurn ? 1 : 0)) + effect.Amount - 1);
                        Emit(CombatEventKind.Status, actor, target, ability, effect.Amount); break;
                    case CombatEffectKind.Shield:
                        target.Shield = true;
                        Emit(CombatEventKind.Status, actor, target, ability); break;
                    case CombatEffectKind.Speed:
                        if (resolvingEndTurn)
                            target.NextSpeedDelta = Math.Max(-100, Math.Min(100, target.NextSpeedDelta + effect.Amount));
                        else
                            target.SpeedDelta = Math.Max(-100, Math.Min(100, target.SpeedDelta + effect.Amount));
                        Emit(CombatEventKind.Status, actor, target, ability, effect.Amount); break;
                }
            }
        }

        private void Damage(Unit source, Unit target, int raw, string ability)
        {
            if (raw <= 0 || !Active(target)) return;
            bool crit = HasRoleAdvantage(source.Def.Role, target.Def.Role);
            int amount = Math.Min(target.Hp, raw * (crit ? 2 : 1));
            if (target.Shield) { target.Shield = false; amount = 0; }
            target.Hp -= amount;
            Emit(CombatEventKind.Damage, source, target, ability, amount, crit);
        }

        private void FirePassives(Unit unit, PassiveTrigger trigger)
        {
            foreach (var passive in unit.Def.Passives.Where(p => p.Trigger == trigger))
            {
                Emit(CombatEventKind.Passive, unit);
                foreach (var effect in passive.Effects)
                    ApplyEffect(unit, effect, null, null);
            }
        }

        private void ProcessDeaths()
        {
            while (true)
            {
                var dead = units.Where(u => u.Zone == CombatZone.Active && u.Hp <= 0)
                    .OrderBy(u => u.Side).ThenBy(u => u.Position).ToArray();
                if (dead.Length == 0 || effectLimitReached) break;
                foreach (var u in dead)
                {
                    u.Zone = CombatZone.Defeated; u.Position = -1;
                    Emit(CombatEventKind.Defeated, u, u);
                }
                foreach (var u in dead) FirePassives(u, PassiveTrigger.Death);
                foreach (var side in new[] { CombatSide.Player, CombatSide.Opponent })
                {
                    int slot = 0;
                    foreach (var u in ActiveUnits(side)) u.Position = slot++;
                }
            }
        }

        private bool CheckResult()
        {
            if (Result != CombatResult.Ongoing) return true;
            bool playerAlive = units.Any(u => u.Side == CombatSide.Player && !u.Def.IsSummon && u.Hp > 0);
            bool opponentAlive = units.Any(u => u.Side == CombatSide.Opponent && !u.Def.IsSummon && u.Hp > 0);
            if (effectLimitReached || (!playerAlive && !opponentAlive)) Finish(CombatResult.Draw);
            else if (!playerAlive) Finish(CombatResult.OpponentWin);
            else if (!opponentAlive) Finish(CombatResult.PlayerWin);
            return Result != CombatResult.Ongoing;
        }

        public void Concede(CombatSide side)
        {
            if (!Enum.IsDefined(typeof(CombatSide), side)) throw new ArgumentOutOfRangeException(nameof(side));
            if (Result == CombatResult.Ongoing)
            {
                ConcededBy = side;
                Finish(side == CombatSide.Player ? CombatResult.OpponentWin : CombatResult.PlayerWin);
            }
        }

        private void Finish(CombatResult result)
        {
            Result = result;
            Phase = CombatPhase.Ended;
            commands.Clear();
            deploymentQueue.Clear();
            Emit(CombatEventKind.Finished, amount: (int)result);
        }
    }
}
