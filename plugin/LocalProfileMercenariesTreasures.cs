using System;
using System.Collections.Generic;
using System.Linq;
using SoloStone.Mercenaries.Bounty;

public sealed class LocalMercenariesTreasure
{
    public int TreasureId;
    public int Rank;
    internal LocalMercenariesTreasure Copy() => new LocalMercenariesTreasure { TreasureId = TreasureId, Rank = Rank };
    internal TreasureChoice Choice() => new TreasureChoice(TreasureId, Rank);
    internal bool Valid() => TreasureId > 0 && Rank >= 1 && Rank <= 5;
}

public sealed class LocalMercenariesHeldTreasure
{
    public int MercenaryId;
    public LocalMercenariesTreasure Treasure;
    internal LocalMercenariesHeldTreasure Copy() => new LocalMercenariesHeldTreasure { MercenaryId = MercenaryId, Treasure = Treasure.Copy() };
}

public sealed class LocalMercenariesPendingTreasure
{
    public string OfferId;
    public int MercenaryId;
    public List<LocalMercenariesTreasure> Choices = new List<LocalMercenariesTreasure>();
    internal LocalMercenariesPendingTreasure Copy() => new LocalMercenariesPendingTreasure
    { OfferId = OfferId, MercenaryId = MercenaryId, Choices = Choices.Select(x => x.Copy()).ToList() };
}

// Supplied by the admitted content/session adapter. Not a public client input.
internal sealed class MercenariesTreasureOfferSpec
{
    internal int MercenaryId;
    internal int BountyLevel;
    internal int Seed;
    internal IReadOnlyList<TreasureDefinition> Admitted;
}

public sealed partial class LocalMercenariesRun
{
    public LocalMercenariesPendingTreasure PendingTreasure;
    public List<LocalMercenariesHeldTreasure> HeldTreasures = new List<LocalMercenariesHeldTreasure>();
    public bool ShouldSerializePendingTreasure() => PendingTreasure != null;
    public bool ShouldSerializeHeldTreasures() => HeldTreasures.Count != 0;

    internal void ValidateTreasures()
    {
        if (HeldTreasures == null || HeldTreasures.Any(t => t == null || !Party.Contains(t.MercenaryId) || t.Treasure == null || !t.Treasure.Valid())
            || HeldTreasures.Select(x => x.MercenaryId).Distinct().Count() != HeldTreasures.Count)
            throw new InvalidOperationException("Invalid held Mercenaries treasures.");
        if (PendingTreasure == null) return;
        if (!Active || FightId != null || !Party.Contains(PendingTreasure.MercenaryId)
            || string.IsNullOrWhiteSpace(PendingTreasure.OfferId) || PendingTreasure.OfferId.Length > 64
            || PendingTreasure.Choices == null || PendingTreasure.Choices.Count < 1 || PendingTreasure.Choices.Count > 3
            || PendingTreasure.Choices.Any(t => t == null || !t.Valid())
            || PendingTreasure.Choices.Select(t => t.TreasureId).Distinct().Count() != PendingTreasure.Choices.Count)
            throw new InvalidOperationException("Invalid pending Mercenaries treasure offer.");
        var held = HeldTreasures.SingleOrDefault(x => x.MercenaryId == PendingTreasure.MercenaryId);
        if (held != null && PendingTreasure.Choices.Any(t => t.TreasureId == held.Treasure.TreasureId && t.Rank <= held.Treasure.Rank))
            throw new InvalidOperationException("Treasure offer would downgrade the held treasure.");
    }

    // Called within the same settlement snapshot/commit as the combat win.
    internal void OfferTreasure(MercenariesTreasureOfferSpec spec, bool elite)
    {
        if (spec == null || !Party.Contains(spec.MercenaryId) || PendingTreasure != null || !Active || FightId != null)
            throw new InvalidOperationException("No eligible pending treasure recipient.");
        var held = HeldTreasures.SingleOrDefault(h => h.MercenaryId == spec.MercenaryId);
        var choices = TreasureChoices.Offer(spec.MercenaryId, spec.BountyLevel, elite, spec.Seed, spec.Admitted, held?.Treasure.Choice());
        if (choices.Count == 0) return;
        PendingTreasure = new LocalMercenariesPendingTreasure
        {
            OfferId = Guid.NewGuid().ToString("N"), MercenaryId = spec.MercenaryId,
            Choices = choices.Select(c => new LocalMercenariesTreasure { TreasureId = c.Id, Rank = c.Rank }).ToList()
        };
    }
}

public sealed partial class LocalProfile
{
    internal void SelectMercenariesTreasure(string mapId, string offerId, int mercenaryId, int treasureId, int rank) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var run = CurrentMercenariesRun(next, mapId);
        var offer = run.PendingTreasure;
        if (offer == null || offer.OfferId != offerId || offer.MercenaryId != mercenaryId)
            throw new InvalidOperationException("No matching pending Mercenaries offer.");
        var choice = TreasureChoices.Select(offer.Choices.Select(c => c.Choice()).ToArray(), treasureId, rank);
        var held = run.HeldTreasures.SingleOrDefault(x => x.MercenaryId == mercenaryId);
        if (held == null) run.HeldTreasures.Add(held = new LocalMercenariesHeldTreasure { MercenaryId = mercenaryId });
        held.Treasure = new LocalMercenariesTreasure { TreasureId = choice.Id, Rank = choice.Rank };
        run.PendingTreasure = null;
        return 0;
    });

    internal void SkipMercenariesTreasure(string mapId, string offerId) => CommitChange(next =>
    {
        RequireMercenariesIdle(next);
        var run = CurrentMercenariesRun(next, mapId);
        if (run.PendingTreasure == null || run.PendingTreasure.OfferId != offerId)
            throw new InvalidOperationException("No matching pending Mercenaries offer.");
        run.PendingTreasure = null;
        return 0;
    });
}
