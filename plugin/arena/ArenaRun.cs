using System;
using System.Collections.Generic;
using System.Linq;

public sealed class ArenaPick
{
    public List<string> Offers = new List<string>();
    public int Index;
    public List<string> PackageCards = new List<string>();
    public bool ShouldSerializePackageCards() => PackageCards != null && PackageCards.Count != 0;
    internal ArenaPick Copy() => new ArenaPick { Offers = Offers.ToList(), Index = Index, PackageCards = PackageCards.ToList() };
}

public sealed class ArenaRun
{
    public string RunId;
    public ArenaMode Mode;
    public bool ShouldSerializeMode() => Mode != ArenaMode.Legacy;
    public long Seed;
    public int RulesVersion;
    public string GrindTier;
    public ArenaPhase Phase;
    public List<string> HeroOffers = new List<string>();
    public string Hero;
    public int HeroIndex = -1;
    public const int ExtraPicks = ArenaView.ExtraPicks;
    public List<ArenaPick> RedraftPicks = new List<ArenaPick>();
    public bool ShouldSerializeRedraftPicks() => RedraftPicks.Count != 0;
    private IEnumerable<string> InitialDraft() => Picks.SelectMany(pick => new[] { pick.Offers[pick.Index] }.Concat(pick.PackageCards));
    internal bool UsesRedraftCard() => RedraftPicks.Count != 0
        && !InitialDraft().OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(Deck.OrderBy(id => id, StringComparer.Ordinal));
    internal IEnumerable<string> DraftPool() => InitialDraft()
        .Concat(RedraftPicks.Select(pick => pick.Offers[pick.Index]));

    internal List<string> Reserve()
    {
        var pool = DraftPool().ToList();
        foreach (var id in Deck) pool.Remove(id);
        return pool;
    }

    internal bool OwnsDeck(IEnumerable<string> cards)
    {
        var pool = DraftPool().ToList();
        return cards.All(id => pool.Remove(id));
    }

    public List<ArenaPick> Picks = new List<ArenaPick>();
    public List<string> Deck = new List<string>();
    // The offer of the pick in progress, stored when it is generated: a later card-pool or rules change never rerolls it.
    public List<string> PendingOffers = new List<string>();
    public bool ShouldSerializePendingOffers() => PendingOffers != null && PendingOffers.Count != 0;
    public List<List<string>> PendingPackages = new List<List<string>>();
    public bool ShouldSerializePendingPackages() => PendingPackages != null && PendingPackages.Count != 0;
    public int Wins, Losses;
    public int EntryGold;
    public string EntryRequestId;
    public ArenaReward Reward;
    public bool Retired;

    public ArenaRun Copy() => new ArenaRun {
        RunId = RunId, Mode = Mode, Seed = Seed, RulesVersion = RulesVersion, GrindTier = GrindTier, Phase = Phase,
        HeroOffers = HeroOffers.ToList(), Hero = Hero, HeroIndex = HeroIndex,
        RedraftPicks = RedraftPicks.Select(pick => pick.Copy()).ToList(),
        Picks = Picks.Select(pick => pick.Copy()).ToList(), Deck = Deck.ToList(), PendingOffers = PendingOffers?.ToList() ?? new List<string>(), Wins = Wins, Losses = Losses,
        PendingPackages = PendingPackages.Select(package => package.ToList()).ToList(),
        EntryGold = EntryGold, EntryRequestId = EntryRequestId, Reward = CopyReward(Reward), Retired = Retired
    };

    internal static ArenaReward CopyReward(ArenaReward reward) => reward == null ? null : new ArenaReward {
        RunId = reward.RunId, Wins = reward.Wins, Gold = reward.Gold, Dust = reward.Dust, PackTypes = reward.PackTypes.ToList()
    };

    // Pure transition. The caller credits Reward and stores this returned record in the same profile commit.
    public ArenaRun SettleMatch(string result, string packType)
    {
        Validate();
        if (Phase != ArenaPhase.Ready) throw new InvalidOperationException("Arena run is not ready.");
        var next = Copy();
        if (result == "Won") next.Wins++;
        else if (result == "Lost" || result == "Conceded" || result == "Abandoned") next.Losses++;
        else if (result != "Tied") throw new InvalidOperationException("Invalid Arena match result.");
        var rules = DraftRules.For(Mode, RulesVersion);
        if (next.Wins == rules.MaxWins || next.Losses == rules.MaxLosses) next.End(false, packType);
        else if (Mode == ArenaMode.Underground && next.Losses > Losses) next.Phase = ArenaPhase.RedraftPending;
        next.Validate();
        return next;
    }

    internal void End(bool retired, string packType)
    {
        Retired = retired; Phase = ArenaPhase.RewardPending; PendingOffers.Clear(); PendingPackages.Clear();
        Reward = DraftRules.For(Mode, RulesVersion).Reward(RunId, Wins, GrindTier, packType);
    }

    // Validate the stored draft history without rechecking today's card pool or reward table.
    internal void Validate()
    {
        var rules = DraftRules.For(Mode, RulesVersion);
        if (!Guid.TryParseExact(RunId, "D", out _) || !ValidRequest(EntryRequestId) || !GrindTiers.IsKnown(GrindTier)
            || EntryGold <= 0 || HeroOffers == null || Picks == null || Deck == null || PendingOffers == null || PendingPackages == null
            || !ValidOffer(HeroOffers, rules.OfferSize) || Picks.Count > rules.MaxSlot || Deck.Count > rules.DeckSize
            || Wins < 0 || Wins > rules.MaxWins || Losses < 0 || Losses > rules.MaxLosses
            || Wins == rules.MaxWins && Losses == rules.MaxLosses
            || Retired && (Wins == rules.MaxWins || Losses == rules.MaxLosses)
            || Phase == ArenaPhase.None || !Enum.IsDefined(typeof(ArenaPhase), Phase)) Invalid();
        if (Hero == null) {
            if (HeroIndex != -1 || Picks.Count != 0 || Deck.Count != 0
                || Phase != ArenaPhase.ChoosingHero && Phase != ArenaPhase.RewardPending) Invalid();
        } else if (HeroIndex < 0 || HeroIndex >= rules.OfferSize || Hero != HeroOffers[HeroIndex]
            || Phase == ArenaPhase.ChoosingHero) Invalid();
        var drafted = new List<string>();
        for (int i = 0; i < Picks.Count; i++) {
            var pick = Picks[i];
            if (pick == null || pick.Index < 0 || pick.Index >= rules.OfferSize || !ValidOffer(pick.Offers, rules.OfferSize)) Invalid();
            string chosen = pick.Offers[pick.Index];
            bool packaged = i == 0 && rules.LegendaryPackageSize > 0;
            if (packaged ? !rules.MatchesStaticPackage(chosen, Hero, pick.PackageCards) : pick.PackageCards?.Count != 0) Invalid();
            drafted.Add(chosen);
            drafted.AddRange(pick.PackageCards);
        }
        if (RedraftPicks == null || RedraftPicks.Count > 2 * ExtraPicks) Invalid();
        bool redraft = Phase == ArenaPhase.RedraftPending || Phase == ArenaPhase.Redrafting || Phase == ArenaPhase.Editing;
        if (redraft || RedraftPicks.Count != 0) {
            if (Mode != ArenaMode.Underground || Losses == 0 || drafted.Count != rules.DeckSize || Deck.Count != rules.DeckSize) Invalid();
            foreach (var pick in RedraftPicks)
                if (pick == null || pick.Index < 0 || pick.Index >= rules.OfferSize || !ValidOffer(pick.Offers, rules.OfferSize)
                    || pick.PackageCards?.Count != 0) Invalid();
            if (!OwnsDeck(Deck)) Invalid();
        } else if (!Deck.SequenceEqual(drafted)) Invalid();
        if (Mode == ArenaMode.Underground) {
            int due = Math.Min(Losses, rules.MaxLosses - 1) * ExtraPicks;
            int missing = due - RedraftPicks.Count;
            if (missing < 0 || missing > ExtraPicks || Phase == ArenaPhase.RedraftPending && missing != ExtraPicks
                || Phase == ArenaPhase.Redrafting && missing == 0 || !Retired && Phase != ArenaPhase.Redrafting
                    && Phase != ArenaPhase.RedraftPending && missing != 0) Invalid();
        }
        bool complete = Deck.Count == rules.DeckSize;
        if (Phase == ArenaPhase.Drafting) {
            if (Hero == null || complete || !ValidOffer(PendingOffers, rules.OfferSize)) Invalid();
            int packageSize = Picks.Count == 0 ? rules.LegendaryPackageSize : 0;
            if (PendingPackages.Count != (packageSize == 0 ? 0 : rules.OfferSize)) Invalid();
            for (int i = 0; i < PendingPackages.Count; i++)
                if (!rules.MatchesStaticPackage(PendingOffers[i], Hero, PendingPackages[i])) Invalid();
        } else if (Phase == ArenaPhase.Redrafting) {
            if (PendingPackages.Count != 0 || !ValidOffer(PendingOffers, rules.OfferSize)) Invalid();
        } else if (PendingOffers.Count != 0 || PendingPackages.Count != 0) Invalid();
        if ((Phase == ArenaPhase.Ready || Phase == ArenaPhase.RewardPending && !Retired) && !complete
            || Phase != ArenaPhase.RewardPending && (Reward != null || Retired || Wins == rules.MaxWins || Losses == rules.MaxLosses)
            || !complete && (Wins != 0 || Losses != 0)) Invalid();
        if (Phase == ArenaPhase.RewardPending) {
            if (!Retired && Wins != rules.MaxWins && Losses != rules.MaxLosses) Invalid();
            ValidateReward(Reward, RunId, Wins, rules);
        }
    }

    // Offers are three distinct card-id-shaped strings (no card lookup: a card retired later must not break a saved run).
    internal static bool ValidOffer(List<string> offers, int size) => offers != null && offers.Count == size
        && offers.All(id => id != null && id.Length > 0 && id.Length <= 64 && id.All(c => char.IsLetterOrDigit(c) || c == '_'))
        && offers.Distinct(StringComparer.Ordinal).Count() == offers.Count;

    internal static bool ValidRequest(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 128 && !id.Any(char.IsControl);
    internal static void Invalid() => throw new InvalidOperationException("Invalid Arena run record.");
    // A paid reward is a receipt: amounts are history (paid under the table and pace of their day), so only shape and bounds are checked.
    internal static void ValidateReward(ArenaReward reward, string runId, int wins, DraftRules rules)
    {
        if (reward == null || reward.PackTypes == null || reward.PackTypes.Count == 0 || reward.PackTypes.Count > 16
            || reward.PackTypes.Any(pack => string.IsNullOrEmpty(pack) || pack.Length > 64) || reward.RunId != runId || reward.Wins != wins
            || wins < 0 || wins > rules.MaxWins || reward.Gold < 0 || reward.Dust < 0 || reward.Gold > 10000000 || reward.Dust > 10000000) Invalid();
    }
}

public sealed class ArenaReceipt
{
    public string RunId;
    public ArenaMode Mode;
    public bool ShouldSerializeMode() => Mode != ArenaMode.Legacy;
    public string EntryRequestId;
    public int RulesVersion;
    public string GrindTier;
    public int Wins, Losses;
    public ArenaReward Reward;
    public bool Retired;
    internal ArenaReceipt Copy() => new ArenaReceipt { RunId = RunId, Mode = Mode, EntryRequestId = EntryRequestId,
        RulesVersion = RulesVersion, GrindTier = GrindTier, Wins = Wins, Losses = Losses,
        Reward = ArenaRun.CopyReward(Reward), Retired = Retired };
}
