using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

// The Village uses an independently admitted, mode-local economy. Nothing in
// this file imports game tables, sets historical prices or touches ranked gold,
// reward-track XP, ordinary packs or payment systems.
internal enum MercenariesVillageCurrency { Supplies, Renown }
internal enum MercenariesVillageOfferKind { Packs, Coins, Portrait }
public enum MercenariesVillageItemKind { Mercenary, Portrait, Coins }
public enum MercenariesMythicKind { Ability, Equipment }

internal sealed class MercenariesVillageUnit
{
    internal readonly int Id, Weight, CoinsPerRenown;
    internal readonly long Coins, DuplicateCoins;
    internal readonly IReadOnlyList<int> Portraits;

    internal MercenariesVillageUnit(int id, int weight, long coins, long duplicateCoins, int coinsPerRenown,
        IEnumerable<int> alternatePortraits)
    {
        var portraits = alternatePortraits?.ToArray() ?? throw new ArgumentNullException(nameof(alternatePortraits));
        if (id <= 0 || weight <= 0 || coins <= 0 || duplicateCoins <= 0 || coinsPerRenown <= 0
            || portraits.Any(p => p <= 0) || portraits.Distinct().Count() != portraits.Length)
            throw new ArgumentException("Invalid Village unit rule.");
        Id = id; Weight = weight; Coins = coins; DuplicateCoins = duplicateCoins;
        CoinsPerRenown = coinsPerRenown; Portraits = Array.AsReadOnly(portraits);
    }
}

internal sealed class MercenariesVillageOffer
{
    internal readonly int Id, Mercenary, Portrait;
    internal readonly MercenariesVillageOfferKind Kind;
    internal readonly MercenariesVillageCurrency Currency;
    internal readonly long Cost, Amount;

    internal MercenariesVillageOffer(int id, MercenariesVillageOfferKind kind, MercenariesVillageCurrency currency,
        long cost, long amount, int mercenary = 0, int portrait = 0)
    {
        if (id <= 0 || !Enum.IsDefined(typeof(MercenariesVillageOfferKind), kind)
            || !Enum.IsDefined(typeof(MercenariesVillageCurrency), currency) || cost <= 0 || amount <= 0
            || (kind == MercenariesVillageOfferKind.Packs ? mercenary != 0 || portrait != 0 :
                kind == MercenariesVillageOfferKind.Coins ? mercenary <= 0 || portrait != 0 :
                mercenary <= 0 || portrait <= 0 || amount != 1))
            throw new ArgumentException("Invalid Village market offer.");
        Id = id; Kind = kind; Currency = currency; Cost = cost; Amount = amount; Mercenary = mercenary; Portrait = portrait;
    }
}

internal sealed class MercenariesVillageBuilding
{
    internal readonly int Id;
    internal readonly int RequiredBounty;
    private readonly long[] costs;
    internal int MaximumRank => costs.Length;
    internal MercenariesVillageBuilding(int id, int requiredBounty, params long[] rankCosts)
    {
        if (id <= 0 || requiredBounty < 0 || rankCosts == null || rankCosts.Length == 0 || rankCosts.Length > 100
            || rankCosts.Any(c => c <= 0))
            throw new ArgumentException("Invalid Village building rule.");
        Id = id; RequiredBounty = requiredBounty; costs = rankCosts.ToArray();
    }
    internal long NextCost(int rank) => rank >= 0 && rank < costs.Length ? costs[rank]
        : throw new InvalidOperationException("No next Village building rank.");
}

internal sealed class MercenariesMythicDefinition
{
    internal readonly int Mercenary, Item;
    internal readonly MercenariesMythicKind Kind;
    private readonly long[] costs;
    internal MercenariesMythicDefinition(int mercenary, MercenariesMythicKind kind, int item, params long[] rankCosts)
    {
        if (mercenary <= 0 || item <= 0 || !Enum.IsDefined(typeof(MercenariesMythicKind), kind) || rankCosts == null
            || rankCosts.Length == 0 || rankCosts.Length > 1000 || rankCosts.Any(c => c <= 0))
            throw new ArgumentException("Invalid Mythic upgrade rule.");
        Mercenary = mercenary; Kind = kind; Item = item; costs = rankCosts.ToArray();
    }
    internal long NextCost(int rank) => rank >= 0 && rank < costs.Length ? costs[rank]
        : throw new InvalidOperationException("No next Mythic rank.");
}

internal sealed class MercenariesVillageBountyReward
{
    internal readonly int Bounty;
    internal readonly long Supplies, Packs, Renown;
    internal MercenariesVillageBountyReward(int bounty, long supplies, long packs, long renown = 0)
    {
        if (bounty <= 0 || supplies < 0 || packs < 0 || renown < 0 || (supplies == 0 && packs == 0 && renown == 0))
            throw new ArgumentException("Invalid Village bounty reward.");
        Bounty = bounty; Supplies = supplies; Packs = packs; Renown = renown;
    }
}

// Caller constructs only from an admitted manifest. The Village checks
// identity and progression references rather than trusting prices from a UI.
internal sealed class MercenariesVillageCatalog
{
    internal readonly MercenariesProgressionCatalog Progression;
    internal readonly IReadOnlyDictionary<int, MercenariesVillageUnit> Units;
    internal readonly IReadOnlyDictionary<int, MercenariesVillageOffer> Offers;
    internal readonly IReadOnlyDictionary<int, MercenariesVillageBuilding> Buildings;
    internal readonly IReadOnlyList<MercenariesMythicDefinition> Mythic;
    internal readonly IReadOnlyDictionary<int, MercenariesVillageBountyReward> BountyRewards;
    internal readonly long StarterSupplies, StarterPacks;
    internal readonly int PackSlots, BonusCardWeight, BonusPortraitWeight;
    internal readonly int MythicBuilding, MythicBuildingRank;

    internal MercenariesVillageCatalog(MercenariesProgressionCatalog progression,
        IEnumerable<MercenariesVillageUnit> units, IEnumerable<MercenariesVillageOffer> offers,
        IEnumerable<MercenariesVillageBuilding> buildings, IEnumerable<MercenariesMythicDefinition> mythic,
        IEnumerable<MercenariesVillageBountyReward> bountyRewards, long starterSupplies, long starterPacks,
        int packSlots, int bonusCardWeight, int bonusPortraitWeight, int mythicBuilding = 0, int mythicBuildingRank = 0)
    {
        Progression = progression ?? throw new ArgumentNullException(nameof(progression));
        var u = Rows(units, x => x.Id); var o = Rows(offers, x => x.Id); var b = Rows(buildings, x => x.Id);
        var rewards = Rows(bountyRewards, x => x.Bounty);
        var mythicRows = mythic?.ToArray() ?? throw new ArgumentNullException(nameof(mythic));
        if (u.Count == 0 || u.Values.Sum(x => (long)x.Weight) > int.MaxValue || starterSupplies < 0 || starterPacks < 0
            || packSlots < 1 || packSlots > 20 || bonusCardWeight < 0 || bonusPortraitWeight < 0
            || (long)bonusCardWeight + bonusPortraitWeight > 1000
            || (mythicBuilding == 0 ? mythicBuildingRank != 0 : !b.TryGetValue(mythicBuilding, out var building)
                || mythicBuildingRank < 1 || mythicBuildingRank > building.MaximumRank)
            || mythicRows.Any(x => x == null) || mythicRows.Select(x => (x.Mercenary, x.Kind, x.Item)).Distinct().Count() != mythicRows.Length)
            throw new ArgumentException("Invalid Village catalog.");
        foreach (var x in u.Values) progression.Require(x.Id);
        foreach (var x in o.Values)
            if (x.Kind != MercenariesVillageOfferKind.Packs && (!u.TryGetValue(x.Mercenary, out var unit)
                || x.Kind == MercenariesVillageOfferKind.Portrait && !unit.Portraits.Contains(x.Portrait)))
                throw new ArgumentException("Unknown Village market reward.");
        foreach (var x in mythicRows)
        {
            if (!u.ContainsKey(x.Mercenary) || mythicBuilding == 0)
                throw new ArgumentException("Mythic rules need an admitted unit and building unlock.");
            var def = progression.Require(x.Mercenary);
            if (x.Kind == MercenariesMythicKind.Ability) def.Ability(x.Item);
            else def.Item(x.Item);
        }
        Units = u; Offers = o; Buildings = b; Mythic = Array.AsReadOnly(mythicRows); BountyRewards = rewards;
        StarterSupplies = starterSupplies; StarterPacks = starterPacks; PackSlots = packSlots;
        BonusCardWeight = bonusCardWeight; BonusPortraitWeight = bonusPortraitWeight;
        MythicBuilding = mythicBuilding; MythicBuildingRank = mythicBuildingRank;
    }

    private static IReadOnlyDictionary<int,T> Rows<T>(IEnumerable<T> source, Func<T,int> key) where T : class
    {
        var rows = source?.ToArray() ?? throw new ArgumentNullException(nameof(source));
        if (rows.Any(r => r == null) || rows.Select(key).Distinct().Count() != rows.Length)
            throw new ArgumentException("Duplicate Village rule identity.");
        return new ReadOnlyDictionary<int,T>(rows.ToDictionary(key));
    }
    internal MercenariesVillageUnit RequireUnit(int id) => Units.TryGetValue(id, out var unit) ? unit
        : throw new ArgumentException("Mercenary does not have an admitted Village definition.");
}

public sealed class LocalMercenariesVillageItem
{
    public MercenariesVillageItemKind Kind;
    public int MercenaryId, PortraitId;
    public long Coins;
    internal LocalMercenariesVillageItem Copy() => new LocalMercenariesVillageItem {
        Kind = Kind, MercenaryId = MercenaryId, PortraitId = PortraitId, Coins = Coins };
    internal bool Valid() => Enum.IsDefined(typeof(MercenariesVillageItemKind), Kind) && MercenaryId > 0
        && (Kind == MercenariesVillageItemKind.Coins ? Coins > 0 && PortraitId == 0 :
            Kind == MercenariesVillageItemKind.Portrait ? Coins == 0 && PortraitId > 0 : Coins == 0 && PortraitId == 0);
}

public sealed class LocalMercenariesVillagePortrait
{
    public int MercenaryId, PortraitId;
    internal LocalMercenariesVillagePortrait Copy() => new LocalMercenariesVillagePortrait { MercenaryId = MercenaryId, PortraitId = PortraitId };
}
public sealed class LocalMercenariesMythicRank
{
    public int MercenaryId, ItemId, Rank;
    public MercenariesMythicKind Kind;
    internal LocalMercenariesMythicRank Copy() => new LocalMercenariesMythicRank { MercenaryId = MercenaryId, ItemId = ItemId, Rank = Rank, Kind = Kind };
}
public sealed class LocalMercenariesVillageReceipt
{
    public long Sequence;
    public List<LocalMercenariesVillageItem> Pack = new List<LocalMercenariesVillageItem>();
    internal LocalMercenariesVillageReceipt Copy() => new LocalMercenariesVillageReceipt {
        Sequence = Sequence, Pack = Pack.Select(x => x.Copy()).ToList() };
}

public sealed class LocalMercenariesVillage
{
    public long Supplies, Packs, Renown, Sequence;
    // Persisted deterministic seed makes a failed commit/retry roll the same pack.
    public int PackSeed;
    public List<LocalMercenariesVillagePortrait> Portraits = new List<LocalMercenariesVillagePortrait>();
    public List<LocalMercenariesVillagePortrait> EquippedPortraits = new List<LocalMercenariesVillagePortrait>();
    public List<LocalMercenariesRank> Buildings = new List<LocalMercenariesRank>();
    public List<LocalMercenariesMythicRank> MythicRanks = new List<LocalMercenariesMythicRank>();
    public List<LocalMercenariesClear> ClaimedBountyClears = new List<LocalMercenariesClear>();
    public LocalMercenariesVillageReceipt LastPack;

    internal LocalMercenariesVillage Copy() => new LocalMercenariesVillage {
        Supplies = Supplies, Packs = Packs, Renown = Renown, Sequence = Sequence, PackSeed = PackSeed,
        Portraits = Portraits.Select(x => x.Copy()).ToList(), EquippedPortraits = EquippedPortraits.Select(x => x.Copy()).ToList(),
        Buildings = Buildings.Select(x => x.Copy()).ToList(), MythicRanks = MythicRanks.Select(x => x.Copy()).ToList(),
        ClaimedBountyClears = ClaimedBountyClears.Select(x => new LocalMercenariesClear { BountyId = x.BountyId, Count = x.Count }).ToList(),
        LastPack = LastPack?.Copy()
    };
    internal void Validate()
    {
        // Shape-only. User-edited currency/ranks are allowed and content can be withheld later.
        if (Supplies < 0 || Packs < 0 || Renown < 0 || Sequence < 0 ||
            Portraits == null || Portraits.Any(x => x == null || x.MercenaryId <= 0 || x.PortraitId <= 0) ||
            Portraits.Select(x => (x.MercenaryId, x.PortraitId)).Distinct().Count() != Portraits.Count ||
            EquippedPortraits == null || EquippedPortraits.Any(x => x == null || x.MercenaryId <= 0 || x.PortraitId <= 0
                || !Portraits.Any(p => p.MercenaryId == x.MercenaryId && p.PortraitId == x.PortraitId)) ||
            EquippedPortraits.Select(x => x.MercenaryId).Distinct().Count() != EquippedPortraits.Count ||
            Buildings == null || Buildings.Any(x => x == null || x.Id <= 0 || x.Rank <= 0) ||
            Buildings.Select(x => x.Id).Distinct().Count() != Buildings.Count ||
            MythicRanks == null || MythicRanks.Any(x => x == null || x.MercenaryId <= 0 || x.ItemId <= 0 || x.Rank <= 0
                || !Enum.IsDefined(typeof(MercenariesMythicKind), x.Kind)) ||
            MythicRanks.Select(x => (x.MercenaryId, x.Kind, x.ItemId)).Distinct().Count() != MythicRanks.Count ||
            ClaimedBountyClears == null || ClaimedBountyClears.Any(x => x == null || x.BountyId <= 0 || x.Count <= 0)
            || ClaimedBountyClears.Select(x => x.BountyId).Distinct().Count() != ClaimedBountyClears.Count ||
            LastPack != null && (LastPack.Sequence <= 0 || LastPack.Sequence > Sequence || LastPack.Pack == null ||
                LastPack.Pack.Count < 1 || LastPack.Pack.Count > 20 || LastPack.Pack.Any(x => x == null || !x.Valid())))
            throw new InvalidOperationException("Invalid Mercenaries Village shape.");
    }
    internal int BuildingRank(int id) => Buildings.FirstOrDefault(x => x.Id == id)?.Rank ?? 0;
    internal int MythicRank(int mercenary, MercenariesMythicKind kind, int item)
        => MythicRanks.FirstOrDefault(x => x.MercenaryId == mercenary && x.Kind == kind && x.ItemId == item)?.Rank ?? 0;
}

// Pure portable deterministic pack roller; weighted identities and amounts
// come solely from the independently reviewed rule table. Every first slot
// grants an unowned unit, then an unowned portrait, then duplicate coins.
internal static class MercenariesVillagePackRoller
{
    private sealed class RandomSequence
    {
        private uint state;
        internal RandomSequence(int seed, long sequence)
        {
            state = unchecked((uint)seed ^ (uint)sequence ^ (uint)((ulong)sequence >> 32) * 2654435761U);
            if (state == 0) state = 0x6D2B79F5;
        }
        internal int Next(int count)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            // Reject the incomplete high interval instead of introducing modulo bias.
            uint limit = uint.MaxValue - uint.MaxValue % (uint)count, sample;
            do { state ^= state << 13; state ^= state >> 17; state ^= state << 5; sample = state - 1; }
            while (sample >= limit);
            return (int)(sample % (uint)count);
        }
    }
    internal static List<LocalMercenariesVillageItem> Roll(MercenariesVillageCatalog rules, LocalMercenariesState state,
        LocalMercenariesVillage village)
    {
        var rng = new RandomSequence(village.PackSeed, village.Sequence + 1);
        var units = rules.Units.Values.OrderBy(x => x.Id).ToArray();
        var owned = new HashSet<int>(state.Collection.Where(x => x.Owned).Select(x => x.Id));
        var portraits = new HashSet<(int, int)>(village.Portraits.Select(x => (x.MercenaryId, x.PortraitId)));
        var items = new List<LocalMercenariesVillageItem>();
        MercenariesVillageUnit Pick(IEnumerable<MercenariesVillageUnit> pool)
        {
            var eligible = pool.ToArray();
            if (eligible.Length == 0) return null;
            int ticket = rng.Next(eligible.Sum(x => x.Weight));
            foreach (var unit in eligible)
            {
                if (ticket < unit.Weight) return unit;
                ticket -= unit.Weight;
            }
            throw new InvalidOperationException("Pack weight mismatch.");
        }
        LocalMercenariesVillageItem NewUnit()
        {
            var unit = Pick(units.Where(x => !owned.Contains(x.Id)));
            if (unit == null) return null;
            owned.Add(unit.Id);
            return new LocalMercenariesVillageItem { Kind = MercenariesVillageItemKind.Mercenary, MercenaryId = unit.Id };
        }
        LocalMercenariesVillageItem NewPortrait()
        {
            var unit = Pick(units.Where(x => owned.Contains(x.Id) && x.Portraits.Any(p => !portraits.Contains((x.Id, p)))));
            if (unit == null) return null;
            var available = unit.Portraits.Where(p => !portraits.Contains((unit.Id, p))).OrderBy(p => p).ToArray();
            int portrait = available[rng.Next(available.Length)];
            portraits.Add((unit.Id, portrait));
            return new LocalMercenariesVillageItem { Kind = MercenariesVillageItemKind.Portrait, MercenaryId = unit.Id, PortraitId = portrait };
        }
        LocalMercenariesVillageItem Coins(bool duplicate)
        {
            var unit = Pick(units);
            return new LocalMercenariesVillageItem { Kind = MercenariesVillageItemKind.Coins, MercenaryId = unit.Id,
                Coins = duplicate ? unit.DuplicateCoins : unit.Coins };
        }
        items.Add(NewUnit() ?? NewPortrait() ?? Coins(true));
        for (int i = 1; i < rules.PackSlots; i++)
        {
            int roll = rng.Next(1000);
            items.Add(roll < rules.BonusCardWeight ? NewUnit() ?? NewPortrait() ?? Coins(true) :
                roll < rules.BonusCardWeight + rules.BonusPortraitWeight ? NewPortrait() ?? Coins(false) : Coins(false));
        }
        return items;
    }
}

public sealed partial class LocalProfile
{
    private LocalMercenariesState RequireVillageIdle(LocalProfileData next)
    {
        RequireMercenariesIdle(next);
        var mercs = RequireMercenaries(next);
        if (IsSandbox || mercs.Run?.Active == true)
            throw new InvalidOperationException("Village purchases and rewards require the normal, idle Village.");
        return mercs;
    }
    private static LocalMercenariesVillage RequireVillage(LocalMercenariesState mercs, long expectedSequence)
    {
        var v = mercs.Village ?? throw new InvalidOperationException("Village has not been initialized.");
        if (expectedSequence != v.Sequence)
            throw new InvalidOperationException("The Village state changed. Refresh before retrying.");
        return v;
    }
    private static void AdvanceVillage(LocalMercenariesVillage v) => v.Sequence = checked(v.Sequence + 1);

    internal void InitializeMercenariesVillage(MercenariesVillageCatalog rules, int seed) => CommitChange(next =>
    {
        var mercs = RequireVillageIdle(next);
        if (rules == null || mercs.Village != null || mercs.Collection.Where(m => m.Owned).Any(m => !rules.Units.ContainsKey(m.Id)))
            throw new InvalidOperationException("Village is already initialized or ownership exceeds admitted rules.");
        mercs.Village = new LocalMercenariesVillage { Supplies = rules.StarterSupplies, Packs = rules.StarterPacks, PackSeed = seed };
        return 0;
    });

    internal LocalMercenariesVillageReceipt OpenMercenariesPack(MercenariesVillageCatalog rules, long expectedSequence) => CommitChange(next =>
    {
        var mercs = RequireVillageIdle(next);
        var v = RequireVillage(mercs, expectedSequence);
        if (v.Packs <= 0) throw new InvalidOperationException("No Mercenaries packs.");
        var items = MercenariesVillagePackRoller.Roll(rules, mercs, v);
        foreach (var item in items)
        {
            var row = mercs.Collection.FirstOrDefault(x => x.Id == item.MercenaryId);
            if (row == null) mercs.Collection.Add(row = new LocalMercenaryProgress { Id = item.MercenaryId });
            if (item.Kind == MercenariesVillageItemKind.Mercenary)
            {
                if (row.Owned) throw new InvalidOperationException("Duplicate protected ownership.");
                row.Owned = true;
            }
            else if (item.Kind == MercenariesVillageItemKind.Portrait)
                GrantVillagePortrait(v, row, item.PortraitId);
            else row.Coins = checked(row.Coins + item.Coins);
        }
        v.Packs--; AdvanceVillage(v);
        v.LastPack = new LocalMercenariesVillageReceipt { Sequence = v.Sequence, Pack = items };
        return v.LastPack.Copy();
    });

    private static void GrantVillagePortrait(LocalMercenariesVillage v, LocalMercenaryProgress row, int portrait)
    {
        if (!row.Owned || v.Portraits.Any(p => p.MercenaryId == row.Id && p.PortraitId == portrait))
            throw new InvalidOperationException("Portrait is unavailable or already owned.");
        v.Portraits.Add(new LocalMercenariesVillagePortrait { MercenaryId = row.Id, PortraitId = portrait });
    }
    private static void SpendVillage(LocalMercenariesVillage v, MercenariesVillageCurrency currency, long cost)
    {
        long balance = currency == MercenariesVillageCurrency.Supplies ? v.Supplies : v.Renown;
        if (balance < cost) throw new InvalidOperationException("Insufficient Village currency.");
        if (currency == MercenariesVillageCurrency.Supplies) v.Supplies -= cost;
        else v.Renown -= cost;
    }

    internal void BuyMercenariesVillageOffer(MercenariesVillageCatalog rules, int offerId, long expectedSequence) => CommitChange(next =>
    {
        var mercs = RequireVillageIdle(next);
        var v = RequireVillage(mercs, expectedSequence);
        if (!rules.Offers.TryGetValue(offerId, out var offer)) throw new ArgumentException("Unknown Village offer.");
        SpendVillage(v, offer.Currency, offer.Cost);
        if (offer.Kind == MercenariesVillageOfferKind.Packs) v.Packs = checked(v.Packs + offer.Amount);
        else
        {
            var row = mercs.Collection.FirstOrDefault(x => x.Id == offer.Mercenary);
            if (row == null) mercs.Collection.Add(row = new LocalMercenaryProgress { Id = offer.Mercenary });
            if (offer.Kind == MercenariesVillageOfferKind.Coins) row.Coins = checked(row.Coins + offer.Amount);
            else GrantVillagePortrait(v, row, offer.Portrait);
        }
        AdvanceVillage(v);
        return 0;
    });

    internal void EquipMercenariesPortrait(MercenariesVillageCatalog rules, int mercenary, int portrait,
        long expectedSequence) => CommitChange(next =>
    {
        var mercs = RequireVillageIdle(next);
        RequireOwnedMercenary(mercs, mercenary);
        var v = RequireVillage(mercs, expectedSequence);
        var unit = rules.RequireUnit(mercenary);
        if (portrait != 0 && (!unit.Portraits.Contains(portrait) ||
            !v.Portraits.Any(p => p.MercenaryId == mercenary && p.PortraitId == portrait)))
            throw new InvalidOperationException("Portrait is not admitted or owned by this Mercenary.");
        v.EquippedPortraits.RemoveAll(x => x.MercenaryId == mercenary);
        if (portrait != 0) v.EquippedPortraits.Add(new LocalMercenariesVillagePortrait { MercenaryId = mercenary, PortraitId = portrait });
        AdvanceVillage(v);
        return 0;
    });

    // Claim only normal boss clears recorded by the same profile. One receipt
    // per actual clear, not per button click; debug clears never increment Clears.
    internal void ClaimMercenariesVillageBountyReward(MercenariesVillageCatalog rules, int bounty, long expectedSequence) => CommitChange(next =>
    {
        var mercs = RequireVillageIdle(next);
        var v = RequireVillage(mercs, expectedSequence);
        if (!rules.BountyRewards.ContainsKey(bounty)) throw new ArgumentException("No admitted Village bounty reward.");
        if (!ApplyVillageBountyReward(mercs, v, bounty, rules))
            throw new InvalidOperationException("No unclaimed Village bounty reward.");
        return 0;
    });

    // Optional mode coordinator hook: called only by a normal boss settlement,
    // after updating the actual clear counter inside that same profile commit.
    private static void ApplyMercenariesVillageBountyReward(LocalMercenariesState mercs, int bountyId, MercenariesVillageCatalog rules)
    {
        if (rules != null && mercs.Village != null) ApplyVillageBountyReward(mercs, mercs.Village, bountyId, rules);
    }

    private static bool ApplyVillageBountyReward(LocalMercenariesState mercs, LocalMercenariesVillage v, int bounty,
        MercenariesVillageCatalog rules)
    {
        if (!rules.BountyRewards.TryGetValue(bounty, out var reward)) return false;
        var earned = mercs.Clears.FirstOrDefault(x => x.BountyId == bounty)?.Count ?? 0;
        var claim = v.ClaimedBountyClears.FirstOrDefault(x => x.BountyId == bounty);
        if (earned <= (claim?.Count ?? 0)) return false;
        if (claim == null) v.ClaimedBountyClears.Add(claim = new LocalMercenariesClear { BountyId = bounty });
        // Claim the accumulated, actual number of cleared runs in one atom.
        int amount = earned - claim.Count;
        v.Supplies = checked(v.Supplies + checked(reward.Supplies * amount));
        v.Packs = checked(v.Packs + checked(reward.Packs * amount));
        v.Renown = checked(v.Renown + checked(reward.Renown * amount));
        claim.Count = earned; AdvanceVillage(v);
        return true;
    }

    internal void UpgradeMercenariesVillageBuilding(MercenariesVillageCatalog rules, int building, int expectedRank,
        long expectedSequence) => CommitChange(next =>
    {
        var mercs = RequireVillageIdle(next);
        var v = RequireVillage(mercs, expectedSequence);
        if (!rules.Buildings.TryGetValue(building, out var def)) throw new ArgumentException("Unknown Village building.");
        if (def.RequiredBounty != 0 && !mercs.Clears.Any(x => x.BountyId == def.RequiredBounty))
            throw new InvalidOperationException("Village building unlock is not earned.");
        int rank = v.BuildingRank(building);
        if (rank != expectedRank) throw new InvalidOperationException("Village building rank changed.");
        SpendVillage(v, MercenariesVillageCurrency.Supplies, def.NextCost(rank));
        var row = v.Buildings.FirstOrDefault(x => x.Id == building);
        if (row == null) v.Buildings.Add(row = new LocalMercenariesRank { Id = building });
        row.Rank = rank + 1; AdvanceVillage(v);
        return 0;
    });

    private static bool AtMaximumRank(Func<int, long> price, int rank, int initial)
    {
        if (rank < initial) return false;
        // Rank beyond the current admitted table is not an upgrade entitlement.
        if (rank > initial)
        {
            try { price(rank - 1); }
            catch (InvalidOperationException) { return false; }
        }
        try { price(rank); return false; }
        catch (InvalidOperationException) { return true; }
    }
    private static bool FullyUpgraded(MercenariesVillageCatalog rules, LocalMercenaryProgress row)
    {
        if (row?.Owned != true || row.Experience < rules.Progression.MaximumExperience) return false;
        var def = rules.Progression.Require(row.Id);
        return def.Abilities.Values.All(a => AtMaximumRank(a.PriceFrom, MercenaryAbilityRank(rules.Progression, row, a.Id), 1))
            && def.Equipment.Values.All(e => AtMaximumRank(e.PriceFrom, MercenaryEquipmentRank(rules.Progression, row, e.Id), e.InitialRank));
    }

    // Only excess coins of fully-upgraded members convert; any remainder below
    // one Renown stays. Rate and all other costs come from admitted rules.
    internal long ConvertMercenariesCoinsToRenown(MercenariesVillageCatalog rules, IReadOnlyList<int> mercenaries,
        long expectedSequence) => CommitChange(next =>
    {
        var mercs = RequireVillageIdle(next);
        var v = RequireVillage(mercs, expectedSequence);
        if (mercenaries == null || mercenaries.Count == 0 || mercenaries.Distinct().Count() != mercenaries.Count)
            throw new ArgumentException("Choose distinct Mercenaries.");
        long converted = 0;
        foreach (int id in mercenaries)
        {
            var unit = rules.RequireUnit(id);
            var row = RequireOwnedMercenary(mercs, id);
            if (!FullyUpgraded(rules, row)) throw new InvalidOperationException("Only fully upgraded Mercenaries have excess coins.");
            long amount = row.Coins / unit.CoinsPerRenown;
            converted = checked(converted + amount);
            row.Coins -= checked(amount * unit.CoinsPerRenown);
        }
        if (converted == 0) throw new InvalidOperationException("No excess coins.");
        v.Renown = checked(v.Renown + converted); AdvanceVillage(v);
        return converted;
    });

    internal void UpgradeMercenariesMythic(MercenariesVillageCatalog rules, int mercenary, MercenariesMythicKind kind,
        int item, int expectedRank, long expectedSequence) => CommitChange(next =>
    {
        var mercs = RequireVillageIdle(next);
        var v = RequireVillage(mercs, expectedSequence);
        if (rules.MythicBuilding == 0 || v.BuildingRank(rules.MythicBuilding) < rules.MythicBuildingRank
            || !FullyUpgraded(rules, RequireOwnedMercenary(mercs, mercenary)))
            throw new InvalidOperationException("Mythic rank is locked.");
        var def = rules.Mythic.FirstOrDefault(x => x.Mercenary == mercenary && x.Kind == kind && x.Item == item)
            ?? throw new ArgumentException("No admitted Mythic upgrade.");
        int rank = v.MythicRank(mercenary, kind, item);
        if (rank != expectedRank) throw new InvalidOperationException("Mythic rank changed.");
        SpendVillage(v, MercenariesVillageCurrency.Renown, def.NextCost(rank));
        var row = v.MythicRanks.FirstOrDefault(x => x.MercenaryId == mercenary && x.Kind == kind && x.ItemId == item);
        if (row == null) v.MythicRanks.Add(row = new LocalMercenariesMythicRank { MercenaryId = mercenary, ItemId = item, Kind = kind });
        row.Rank = rank + 1; AdvanceVillage(v);
        return 0;
    });
}
