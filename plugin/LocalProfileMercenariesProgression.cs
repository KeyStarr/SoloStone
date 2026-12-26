using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

// This layer owns progression, not a card database. All identities, XP levels,
// costs and unlock rules come from an admitted mode catalog; no client rows are
// embedded here. The save records purchases and ownership, not today's prices.
internal sealed class MercenariesProgressionCatalog
{
    private readonly long[] levelThresholds;
    private readonly IReadOnlyDictionary<int, MercenaryProgressionDefinition> definitions;
    internal MercenariesProgressionCatalog(IEnumerable<long> thresholds, IEnumerable<MercenaryProgressionDefinition> mercenaries)
    {
        levelThresholds = thresholds?.ToArray() ?? throw new ArgumentNullException(nameof(thresholds));
        if (levelThresholds.Length == 0 || levelThresholds.Length > 30 || levelThresholds[0] != 0 ||
            levelThresholds.Where((xp, i) => i > 0 && xp <= levelThresholds[i - 1]).Any())
            throw new ArgumentException("Invalid Mercenaries level table.");
        var rows = mercenaries?.ToArray() ?? throw new ArgumentNullException(nameof(mercenaries));
        if (rows.Length == 0 || rows.Any(m => m == null) || rows.Select(m => m.Id).Distinct().Count() != rows.Length ||
            rows.Any(m => m.Abilities.Values.Any(a => a.UnlockLevel > levelThresholds.Length)
                || m.Equipment.Values.Any(e => e.UnlockKind == MercenariesEquipmentUnlockKind.Level && e.UnlockValue > levelThresholds.Length)))
            throw new ArgumentException("Invalid Mercenaries progression catalog.");
        definitions = new ReadOnlyDictionary<int, MercenaryProgressionDefinition>(rows.ToDictionary(m => m.Id));
    }
    internal long MaximumExperience => levelThresholds[levelThresholds.Length - 1];
    internal int Level(long xp)
    {
        if (xp < 0) throw new ArgumentOutOfRangeException(nameof(xp));
        int index = Array.BinarySearch(levelThresholds, xp);
        return index >= 0 ? index + 1 : ~index;
    }
    internal MercenaryProgressionDefinition Require(int id) =>
        definitions.TryGetValue(id, out var definition) ? definition :
        throw new ArgumentException("Mercenary is not in the admitted progression catalog.");
}

internal sealed class MercenaryProgressionDefinition
{
    internal readonly int Id;
    internal readonly long CraftCost;
    internal readonly IReadOnlyDictionary<int, MercenaryAbilityProgression> Abilities;
    internal readonly IReadOnlyDictionary<int, MercenaryEquipmentProgression> Equipment;
    internal MercenaryProgressionDefinition(int id, long craftCost, IEnumerable<MercenaryAbilityProgression> abilities,
        IEnumerable<MercenaryEquipmentProgression> equipment)
    {
        if (id <= 0 || craftCost < 0) throw new ArgumentException("Invalid Mercenary identity or price.");
        Id = id; CraftCost = craftCost;
        var a = abilities?.ToArray() ?? throw new ArgumentNullException(nameof(abilities));
        var e = equipment?.ToArray() ?? throw new ArgumentNullException(nameof(equipment));
        if (a.Length == 0 || a.Length > 3 || e.Length > 3 || a.Any(row => row == null) || e.Any(row => row == null) ||
            a.Select(row => row.Id).Distinct().Count() != a.Length || e.Select(row => row.Id).Distinct().Count() != e.Length)
            throw new ArgumentException("Invalid Mercenary ability or equipment list.");
        Abilities = new ReadOnlyDictionary<int, MercenaryAbilityProgression>(a.ToDictionary(row => row.Id));
        Equipment = new ReadOnlyDictionary<int, MercenaryEquipmentProgression>(e.ToDictionary(row => row.Id));
    }
    internal MercenaryAbilityProgression Ability(int id) => Abilities.TryGetValue(id, out var row) ? row :
        throw new ArgumentException("Ability does not belong to this Mercenary.");
    internal MercenaryEquipmentProgression Item(int id) => Equipment.TryGetValue(id, out var row) ? row :
        throw new ArgumentException("Equipment does not belong to this Mercenary.");
}

internal sealed class MercenaryAbilityProgression
{
    internal readonly int Id, UnlockLevel;
    private readonly long[] upgrades;
    internal MercenaryAbilityProgression(int id, int unlockLevel, params long[] upgradeCosts)
    {
        if (id <= 0 || unlockLevel <= 0 || upgradeCosts == null || upgradeCosts.Length > 4 || upgradeCosts.Any(c => c < 0))
            throw new ArgumentException("Invalid ability progression.");
        Id = id; UnlockLevel = unlockLevel; upgrades = upgradeCosts.ToArray();
    }
    internal long PriceFrom(int rank)
    {
        if (rank < 1 || rank > upgrades.Length) throw new InvalidOperationException("No next ability rank.");
        return upgrades[rank - 1];
    }
}

internal enum MercenariesEquipmentUnlockKind { Level, BountyWithMercenary, TaskClaimed, Unavailable }

internal sealed class MercenaryEquipmentProgression
{
    internal readonly int Id, InitialRank, UnlockValue;
    internal readonly MercenariesEquipmentUnlockKind UnlockKind;
    private readonly long[] upgrades;
    internal MercenaryEquipmentProgression(int id, int initialRank, MercenariesEquipmentUnlockKind kind, int value, params long[] upgradeCosts)
    {
        if (id <= 0 || initialRank < 1 || initialRank > 4 || !Enum.IsDefined(typeof(MercenariesEquipmentUnlockKind), kind) ||
            (kind == MercenariesEquipmentUnlockKind.Unavailable ? value != 0 : value <= 0) ||
            upgradeCosts == null || upgradeCosts.Length > 4 - initialRank || upgradeCosts.Any(c => c < 0))
            throw new ArgumentException("Invalid equipment progression.");
        Id = id; InitialRank = initialRank; UnlockKind = kind; UnlockValue = value; upgrades = upgradeCosts.ToArray();
    }
    internal long PriceFrom(int rank)
    {
        int index = rank - InitialRank;
        if (index < 0 || index >= upgrades.Length) throw new InvalidOperationException("No next equipment rank.");
        return upgrades[index];
    }
}

public sealed class LocalMercenariesRank
{
    public int Id;
    public int Rank;
    internal LocalMercenariesRank Copy() => new LocalMercenariesRank { Id = Id, Rank = Rank };
}

public sealed class LocalMercenariesTeam
{
    public string Id;
    public string Name;
    public List<int> Party = new List<int>();
    internal LocalMercenariesTeam Copy() => new LocalMercenariesTeam { Id = Id, Name = Name, Party = Party.ToList() };
}

public sealed partial class LocalMercenaryProgress
{
    // Optional for pre-progression saves: rank one is derived when the ability
    // unlocks, purchased ranks survive the catalog being refreshed.
    public List<LocalMercenariesRank> AbilityRanks = new List<LocalMercenariesRank>();
    public List<LocalMercenariesRank> EquipmentRanks = new List<LocalMercenariesRank>();
    public int EquippedEquipmentId;
    public List<int> ClearedBountyIds = new List<int>();
    public bool ShouldSerializeAbilityRanks() => AbilityRanks.Count != 0;
    public bool ShouldSerializeEquipmentRanks() => EquipmentRanks.Count != 0;
    public bool ShouldSerializeEquippedEquipmentId() => EquippedEquipmentId != 0;
    public bool ShouldSerializeClearedBountyIds() => ClearedBountyIds.Count != 0;

    internal LocalMercenaryProgress CopyProgression() => new LocalMercenaryProgress
    {
        Id = Id, Owned = Owned, Experience = Experience, Coins = Coins, EquippedEquipmentId = EquippedEquipmentId,
        AbilityRanks = AbilityRanks.Select(a => a.Copy()).ToList(), EquipmentRanks = EquipmentRanks.Select(e => e.Copy()).ToList(),
        ClearedBountyIds = ClearedBountyIds.ToList(), Training = Training?.Copy(),
        Tasks = Tasks.Select(task => task.Copy()).ToList()
    };
}

public sealed partial class LocalMercenariesState
{
    public List<LocalMercenariesTeam> Teams = new List<LocalMercenariesTeam>();
    public bool ShouldSerializeTeams() => Teams.Count != 0;
    internal void ValidateProgression()
    {
        // Shape only, independent of catalog changes and intentional local edits.
        bool ValidRanks(List<LocalMercenariesRank> rows, int maximum) => rows != null &&
            rows.All(r => r != null && r.Id > 0 && r.Rank > 0 && r.Rank <= maximum) &&
            rows.Select(r => r.Id).Distinct().Count() == rows.Count;
        if (Collection.Any(m => !ValidRanks(m.AbilityRanks, 5) || !ValidRanks(m.EquipmentRanks, 4)
            || m.EquippedEquipmentId < 0 || m.ClearedBountyIds == null || m.ClearedBountyIds.Any(id => id <= 0) ||
            m.ClearedBountyIds.Distinct().Count() != m.ClearedBountyIds.Count || !m.ValidActivities()))
            throw new InvalidOperationException("Invalid Mercenaries progression shape.");
        if (Teams == null || Teams.Any(t => t == null || string.IsNullOrWhiteSpace(t.Id) || t.Id.Length > 64 ||
            string.IsNullOrWhiteSpace(t.Name) || t.Name.Length > 100 || t.Party == null || t.Party.Count > 6 ||
            t.Party.Any(id => id <= 0) || t.Party.Distinct().Count() != t.Party.Count) ||
            Teams.Select(t => t.Id).Distinct(StringComparer.Ordinal).Count() != Teams.Count)
            throw new InvalidOperationException("Invalid Mercenaries saved team shape.");
    }
}

public sealed partial class LocalProfile
{
    private static LocalMercenaryProgress RequireOwnedMercenary(LocalMercenariesState mercs, int id)
    {
        var row = mercs.Collection.FirstOrDefault(m => m.Id == id && m.Owned);
        return row ?? throw new InvalidOperationException("Mercenary is not owned.");
    }

    // Prices are not accepted from the UI: the admitted catalog dictates them.
    // Ownership and spending occur in one profile commit.
    internal long CraftMercenary(MercenariesProgressionCatalog catalog, int id) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var def = catalog.Require(id);
        var mercs = RequireMercenaries(next);
        var row = mercs.Collection.FirstOrDefault(m => m.Id == id);
        if (row?.Owned == true) throw new InvalidOperationException("Mercenary is already owned.");
        if ((row?.Coins ?? 0) < def.CraftCost) throw new InvalidOperationException("Not enough Mercenary Coins.");
        if (row == null) mercs.Collection.Add(row = new LocalMercenaryProgress { Id = id });
        row.Coins -= def.CraftCost;
        row.Owned = true;
        return row.Coins;
    });

    internal static int MercenaryAbilityRank(MercenariesProgressionCatalog catalog, LocalMercenaryProgress row, int abilityId)
    {
        if (row == null || !row.Owned) return 0;
        var ability = catalog.Require(row.Id).Ability(abilityId);
        if (catalog.Level(row.Experience) < ability.UnlockLevel) return 0;
        return row.AbilityRanks.FirstOrDefault(r => r.Id == abilityId)?.Rank ?? 1;
    }

    internal static int MercenaryEquipmentRank(MercenariesProgressionCatalog catalog, LocalMercenaryProgress row, int equipmentId)
    {
        if (row == null || !row.Owned) return 0;
        var equipment = catalog.Require(row.Id).Item(equipmentId);
        var purchased = row.EquipmentRanks.FirstOrDefault(r => r.Id == equipmentId);
        if (purchased != null) return purchased.Rank;
        bool unlocked = equipment.UnlockKind == MercenariesEquipmentUnlockKind.Level
            ? catalog.Level(row.Experience) >= equipment.UnlockValue
            : equipment.UnlockKind == MercenariesEquipmentUnlockKind.BountyWithMercenary
                ? row.ClearedBountyIds.Contains(equipment.UnlockValue)
                : equipment.UnlockKind == MercenariesEquipmentUnlockKind.TaskClaimed && row.Tasks.Any(t => t.TaskId == equipment.UnlockValue && t.Claimed);
        return unlocked ? equipment.InitialRank : 0;
    }

    internal long UpgradeMercenaryAbility(MercenariesProgressionCatalog catalog, int mercId, int abilityId, int expectedRank) =>
        CommitChange(next =>
        {
            RequireMercenariesIdle(next);
            var row = RequireOwnedMercenary(RequireMercenaries(next), mercId);
            var ability = catalog.Require(mercId).Ability(abilityId);
            int rank = MercenaryAbilityRank(catalog, row, abilityId);
            if (rank == 0 || rank != expectedRank) throw new InvalidOperationException("Ability is locked or rank has changed.");
            return BuyMercenaryRank(row, row.AbilityRanks, abilityId, rank, ability.PriceFrom(rank));
        });

    internal long UpgradeMercenaryEquipment(MercenariesProgressionCatalog catalog, int mercId, int equipmentId, int expectedRank) =>
        CommitChange(next =>
        {
            RequireMercenariesIdle(next);
            var row = RequireOwnedMercenary(RequireMercenaries(next), mercId);
            var equipment = catalog.Require(mercId).Item(equipmentId);
            int rank = MercenaryEquipmentRank(catalog, row, equipmentId);
            if (rank == 0 || rank != expectedRank) throw new InvalidOperationException("Equipment is locked or rank has changed.");
            return BuyMercenaryRank(row, row.EquipmentRanks, equipmentId, rank, equipment.PriceFrom(rank));
        });

    private static long BuyMercenaryRank(LocalMercenaryProgress row, List<LocalMercenariesRank> ranks, int id, int rank, long price)
    {
        if (row.Coins < price) throw new InvalidOperationException("Not enough Mercenary Coins.");
        row.Coins -= price;
        var existing = ranks.FirstOrDefault(r => r.Id == id);
        if (existing == null) ranks.Add(existing = new LocalMercenariesRank { Id = id });
        existing.Rank = rank + 1;
        return row.Coins;
    }

    internal void EquipMercenary(MercenariesProgressionCatalog catalog, int mercId, int equipmentId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var row = RequireOwnedMercenary(RequireMercenaries(next), mercId);
        catalog.Require(mercId);
        if (equipmentId != 0)
        {
            int rank = MercenaryEquipmentRank(catalog, row, equipmentId);
            if (rank == 0) throw new InvalidOperationException("Equipment is not unlocked.");
            if (!row.EquipmentRanks.Any(r => r.Id == equipmentId))
                row.EquipmentRanks.Add(new LocalMercenariesRank { Id = equipmentId, Rank = rank });
        }
        row.EquippedEquipmentId = equipmentId;
        return 0;
    });

    internal LocalMercenariesTeam SaveMercenariesTeam(string id, string name, IReadOnlyList<int> party) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var mercs = RequireMercenaries(next);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || party == null || party.Count > 6 ||
            party.Distinct().Count() != party.Count || party.Any(m => !mercs.Collection.Any(row => row.Id == m && row.Owned)))
            throw new ArgumentException("Invalid Mercenaries team.");
        var team = id == null ? null : mercs.Teams.FirstOrDefault(t => t.Id == id);
        if (id != null && team == null) throw new InvalidOperationException("Mercenaries team no longer exists.");
        if (team == null)
        {
            team = new LocalMercenariesTeam { Id = Guid.NewGuid().ToString("N") };
            mercs.Teams.Add(team);
        }
        team.Name = name.Trim();
        team.Party = party.ToList();
        return team.Copy();
    });

    internal void DeleteMercenariesTeam(string id) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var teams = RequireMercenaries(next).Teams;
        var row = teams.FirstOrDefault(t => t.Id == id) ?? throw new InvalidOperationException("Mercenaries team no longer exists.");
        teams.Remove(row);
        return 0;
    });
}
