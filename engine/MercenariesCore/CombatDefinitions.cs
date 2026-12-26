// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStone.Mercenaries
{
    public enum MercenaryRole { Neutral, Caster, Fighter, Protector }
    public enum CombatSide { Player, Opponent }
    public enum CombatPhase { Nomination, Preparation, Combat, Ended }
    public enum CombatZone { Reserve, Active, Defeated }
    public enum CombatResult { Ongoing, PlayerWin, OpponentWin, Draw }
    public enum TargetMode { None, Enemy, Friendly, OtherFriendly, AnyUnit }
    public enum EffectRecipients { Selected, Self, AllAllies, AllEnemies, AdjacentToSelected, SelectedAndAdjacent, OtherAllies, RandomEnemy }
    // These are semantic names, not client enum values.
    public enum CombatSchool { None, Arcane, Fire, Frost, Holy, Nature, Shadow, Fel }
    public enum CombatTribe { None, Beast, Demon, Dragon, Elemental, Human, Mech, Murloc, Naga, Orc, Pirate, Quilboar, Tauren, Troll, Undead, Dwarf, Elf, Gnome, Draenei, Pandaren }
    public enum CombatEffectCondition { Always, PriorAllyAction, PriorAllySchool, PriorAllyTribe, AllyOfTribe, ActorDamaged, TargetDamaged, TargetOfTribe }
    public enum CombatEffectKind { Strike, Damage, Heal, Buff, Freeze, Root, Taunt, Shield, Stealth, Speed, Summon, MultiHit, AttackDebuff, DamageReduction, SchoolPower, SchoolWeakness, Bleed, Poison, Cleanse }
    public enum PassiveTrigger { Deployment, Death, EndTurn, DamageTaken, DamageDealt, AllyResolved }
    public enum CombatEventKind
    {
        Deployed, Preparation, Queued, Resolved, Skipped, Attack, Damage, Healed,
        Buffed, Status, Summoned, Defeated, Passive, Finished
    }

    // Caller-supplied rules; never obtain definitions from ordinary card pools.
    // This initial effect vocabulary intentionally has no historical content IDs.
    public sealed class CombatEffect
    {
        public CombatEffectKind Kind { get; }
        public EffectRecipients Recipients { get; }
        public int Amount { get; }
        public int Secondary { get; }
        public CombatantDefinition Summon { get; }
        public CombatSchool School { get; }
        public CombatSchool ConditionSchool { get; }
        public CombatTribe Tribe { get; }
        public CombatEffectCondition Condition { get; }
        public int Hits { get; }

        internal bool UsesSelected => Recipients == EffectRecipients.Selected || Recipients == EffectRecipients.AdjacentToSelected ||
            Recipients == EffectRecipients.SelectedAndAdjacent;

        public CombatEffect(CombatEffectKind kind, EffectRecipients recipients, int amount = 0, int secondary = 0,
            CombatantDefinition summon = null, CombatSchool school = CombatSchool.None, CombatTribe tribe = CombatTribe.None,
            CombatEffectCondition condition = CombatEffectCondition.Always, int hits = 1, CombatSchool? conditionSchool = null)
        {
            if (!Enum.IsDefined(typeof(CombatEffectKind), kind) || !Enum.IsDefined(typeof(EffectRecipients), recipients))
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (!Enum.IsDefined(typeof(CombatSchool), school) || (conditionSchool.HasValue && !Enum.IsDefined(typeof(CombatSchool), conditionSchool.Value)) || !Enum.IsDefined(typeof(CombatTribe), tribe) ||
                !Enum.IsDefined(typeof(CombatEffectCondition), condition) || hits < 1 || hits > 16)
                throw new ArgumentOutOfRangeException(nameof(condition));
            if (kind != CombatEffectKind.MultiHit && hits != 1)
                throw new ArgumentException("Only MultiHit takes an explicit hit count.");
            if ((kind == CombatEffectKind.SchoolPower || kind == CombatEffectKind.SchoolWeakness) && school == CombatSchool.None)
                throw new ArgumentException("School-specific effects need a school.");
            if (condition == CombatEffectCondition.PriorAllySchool && (conditionSchool ?? school) == CombatSchool.None)
                throw new ArgumentException("School condition needs a school.");
            if (conditionSchool.HasValue && condition != CombatEffectCondition.PriorAllySchool)
                throw new ArgumentException("Unused condition school.");
            if ((condition == CombatEffectCondition.PriorAllyTribe || condition == CombatEffectCondition.AllyOfTribe ||
                 condition == CombatEffectCondition.TargetOfTribe) && tribe == CombatTribe.None)
                throw new ArgumentException("Tribe-specific conditions need a tribe.");
            if (amount < (kind == CombatEffectKind.Speed ? -100 : 0) || amount > 100000 ||
                secondary < 0 || secondary > 100000) throw new ArgumentOutOfRangeException(nameof(amount));
            if (kind == CombatEffectKind.Strike && recipients != EffectRecipients.Selected)
                throw new ArgumentException("Strikes need an explicit target.");
            if ((kind == CombatEffectKind.Summon) != (summon != null) ||
                (summon != null && (recipients != EffectRecipients.Self || !summon.IsSummon)))
                throw new ArgumentException("Summons must name a summon-only definition and use Self.");
            if ((kind == CombatEffectKind.Freeze || kind == CombatEffectKind.Root || kind == CombatEffectKind.Taunt ||
                 kind == CombatEffectKind.Stealth || kind == CombatEffectKind.Poison) && (amount < 1 || amount > 100))
                throw new ArgumentException("A status duration must be 1–100 turns.");
            Kind = kind;
            Recipients = recipients;
            Amount = amount;
            Secondary = secondary;
            Summon = summon; School = school; ConditionSchool = conditionSchool ?? school; Tribe = tribe; Condition = condition; Hits = hits;
        }

        internal static IReadOnlyList<CombatEffect> CopyEffects(IEnumerable<CombatEffect> effects)
        {
            var values = effects?.ToArray() ?? throw new ArgumentNullException(nameof(effects));
            if (values.Length == 0 || values.Length > 16 || values.Any(e => e == null))
                throw new ArgumentException("A definition needs 1–16 valid effects.");
            return Array.AsReadOnly(values);
        }
    }

    public sealed class CombatAbility
    {
        public string Id { get; }
        public int Speed { get; }
        public int Cooldown { get; }
        public bool Unlocked { get; }
        public TargetMode TargetMode { get; }
        public IReadOnlyList<CombatEffect> Effects { get; }
        public bool IsAttack { get; }
        public CombatSchool School { get; }

        public CombatAbility(string id, int speed, int cooldown, TargetMode targetMode,
            IEnumerable<CombatEffect> effects, bool unlocked = true, CombatSchool school = CombatSchool.None)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("An ability needs an identity.");
            if (speed < 0 || speed > 100 || cooldown < 0 || cooldown > 100)
                throw new ArgumentOutOfRangeException(nameof(speed));
            if (!Enum.IsDefined(typeof(TargetMode), targetMode)) throw new ArgumentOutOfRangeException(nameof(targetMode));
            Effects = CombatEffect.CopyEffects(effects);
            bool selected = Effects.Any(e => e.UsesSelected);
            if (selected != (targetMode != TargetMode.None)) throw new ArgumentException("Target mode and effect targets disagree.");
            IsAttack = Effects.Any(e => e.Kind == CombatEffectKind.Strike);
            if (IsAttack && targetMode != TargetMode.Enemy) throw new ArgumentException("Strikes require an enemy target.");
            Id = id;
            Speed = speed;
            Cooldown = cooldown;
            TargetMode = targetMode;
            Unlocked = unlocked;
            if (!Enum.IsDefined(typeof(CombatSchool), school)) throw new ArgumentOutOfRangeException(nameof(school));
            School = school;
        }
    }

    public sealed class CombatPassive
    {
        public PassiveTrigger Trigger { get; }
        public IReadOnlyList<CombatEffect> Effects { get; }

        public CombatPassive(PassiveTrigger trigger, IEnumerable<CombatEffect> effects)
        {
            if (!Enum.IsDefined(typeof(PassiveTrigger), trigger)) throw new ArgumentOutOfRangeException(nameof(trigger));
            Effects = CombatEffect.CopyEffects(effects);
            if (Effects.Any(e => e.UsesSelected || e.Kind == CombatEffectKind.Strike))
                throw new ArgumentException("Passives cannot depend on selected targets.");
            Trigger = trigger;
        }
    }

    public sealed class CombatantDefinition
    {
        public string Id { get; }
        public MercenaryRole Role { get; }
        public CombatTribe Tribe { get; }
        public int Attack { get; }
        public int Health { get; }
        public int EffectiveLevel { get; }
        public bool IsSummon { get; }
        public bool PermanentTaunt { get; }
        public bool StartsShielded { get; }
        public IReadOnlyList<CombatAbility> Abilities { get; }
        public IReadOnlyList<CombatPassive> Passives { get; }

        public CombatantDefinition(string id, MercenaryRole role, int attack, int health,
            IEnumerable<CombatAbility> abilities, bool isSummon = false, bool permanentTaunt = false,
            bool startsShielded = false, IEnumerable<CombatPassive> passives = null, CombatTribe tribe = CombatTribe.None, int effectiveLevel = 1)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A combatant needs an identity.");
            if (!Enum.IsDefined(typeof(MercenaryRole), role)) throw new ArgumentOutOfRangeException(nameof(role));
            if (attack < 0 || attack > 100000 || health < 1 || health > 100000 || effectiveLevel < 1 || effectiveLevel > 30)
                throw new ArgumentOutOfRangeException(nameof(health));
            var values = abilities?.ToArray() ?? throw new ArgumentNullException(nameof(abilities));
            var triggers = passives?.ToArray() ?? Array.Empty<CombatPassive>();
            if (values.Length > 8 || values.Any(a => a == null) ||
                values.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != values.Length ||
                triggers.Length > 8 || triggers.Any(p => p == null)) throw new ArgumentException("Invalid combatant rules.");
            Id = id;
            Role = role;
            if (!Enum.IsDefined(typeof(CombatTribe), tribe)) throw new ArgumentOutOfRangeException(nameof(tribe));
            Tribe = tribe;
            EffectiveLevel = effectiveLevel;
            Attack = attack;
            Health = health;
            IsSummon = isSummon;
            PermanentTaunt = permanentTaunt;
            StartsShielded = startsShielded;
            Abilities = Array.AsReadOnly(values);
            Passives = Array.AsReadOnly(triggers);
        }
    }

    // Snapshots expose no live state references.
    public sealed class CombatantView
    {
        public int RuntimeId { get; }
        public CombatantDefinition Definition { get; }
        public CombatSide Side { get; }
        public CombatZone Zone { get; }
        public int BoardPosition { get; }
        public int Attack { get; }
        public int Health { get; }
        public int MaximumHealth { get; }
        public bool Shield { get; }
        public bool HasTaunt { get; }
        public bool Stealth { get; }
        public bool Frozen { get; }
        public bool Rooted { get; }
        public IReadOnlyList<int> Cooldowns { get; }
        public int Bleed { get; }
        public bool Poisonous { get; }
        public int DamageReduction { get; }
        public IReadOnlyDictionary<CombatSchool, int> SchoolPower { get; }
        public IReadOnlyDictionary<CombatSchool, int> SchoolWeakness { get; }
        public IReadOnlyDictionary<CombatSchool, int> SchoolResistance { get; }
        internal CombatantView(int id, CombatantDefinition definition, CombatSide side, CombatZone zone,
            int position, int attack, int health, int maximumHealth, bool shield, bool taunt, bool stealth,
            bool frozen, bool rooted, IEnumerable<int> cooldowns, int bleed, bool poisonous, int damageReduction,
            IDictionary<CombatSchool, int> schoolPower, IDictionary<CombatSchool, int> schoolWeakness,
            IDictionary<CombatSchool, int> schoolResistance)
        {
            RuntimeId = id; Definition = definition; Side = side; Zone = zone; BoardPosition = position;
            Attack = attack; Health = health; MaximumHealth = maximumHealth; Shield = shield;
            HasTaunt = taunt; Stealth = stealth; Frozen = frozen; Rooted = rooted;
            Cooldowns = Array.AsReadOnly(cooldowns.ToArray());
            Bleed = bleed; Poisonous = poisonous; DamageReduction = damageReduction;
            SchoolPower = new System.Collections.ObjectModel.ReadOnlyDictionary<CombatSchool, int>(new Dictionary<CombatSchool, int>(schoolPower));
            SchoolWeakness = new System.Collections.ObjectModel.ReadOnlyDictionary<CombatSchool, int>(new Dictionary<CombatSchool, int>(schoolWeakness));
            SchoolResistance = new System.Collections.ObjectModel.ReadOnlyDictionary<CombatSchool, int>(new Dictionary<CombatSchool, int>(schoolResistance));
        }
    }

    public sealed class CombatEvent
    {
        public int Turn { get; }
        public CombatEventKind Kind { get; }
        public int Actor { get; }
        public int Target { get; }
        public string Ability { get; }
        public int Amount { get; }
        public bool Critical { get; }
        public CombatantView TargetAfter { get; }
        internal CombatEvent(int turn, CombatEventKind kind, int actor, int target, string ability,
            int amount, bool critical, CombatantView targetAfter)
        {
            Turn = turn; Kind = kind; Actor = actor; Target = target; Ability = ability;
            Amount = amount; Critical = critical; TargetAfter = targetAfter;
        }
    }
}
