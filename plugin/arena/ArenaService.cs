using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineCard = SabberStoneCore.Model.Card;

public sealed class ArenaService : IArenaService
{
    private readonly LocalProfile profile;
    private readonly Func<bool> opponentsAvailable;

    public ArenaService(LocalProfile profile, Func<bool> opponentsAvailable)
    {
        this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
        this.opponentsAvailable = opponentsAvailable ?? throw new ArgumentNullException(nameof(opponentsAvailable));
    }

    public ArenaView View()
    {
        var run = profile.ArenaRun;
        var rules = DraftRules.Arena(run?.RulesVersion ?? DraftRules.CurrentVersion);
        return new ArenaView {
            Phase = run?.Phase ?? ArenaPhase.None, RunId = run?.RunId, Wins = run?.Wins ?? 0, Losses = run?.Losses ?? 0,
            MaxWins = rules.MaxWins, MaxLosses = rules.MaxLosses, MaxSlot = rules.MaxSlot,
            Slot = run == null || run.Hero == null ? 0 : run.Picks.Count + (run.Phase == ArenaPhase.Drafting ? 1 : 0),
            HeroCardId = run?.Hero, HeroOffers = run?.HeroOffers.ToList() ?? new List<string>(),
            Offers = run?.Phase == ArenaPhase.Drafting ? run.PendingOffers.ToList() : new List<string>(),
            OfferPackages = run?.PendingPackages ?? new List<List<string>>(),
            OfferPremiums = run?.Phase == ArenaPhase.Drafting
                ? run.PendingOffers.Select(id => NextCopyPremium(run, id)).ToList() : new List<int>(),
            OfferPackagePremiums = run?.PendingPackages.Select(package => package.Select(id => NextCopyPremium(run, id)).ToList()).ToList()
                ?? new List<List<int>>(),
            Deck = run?.Deck.ToList() ?? new List<string>(),
            DeckPremiums = PaddedPremiums(run), Reward = ArenaRun.CopyReward(run?.Reward),
            EntryCost = rules.EntryGold, GoldBalance = profile.Gold,
            // Preview only: the generic Standard pack art. The paid set is chosen when the run ends (by missing copies), so no set is promised.
            RewardTable = rules.RewardTable(run?.GrindTier ?? profile.GrindTier.Id, DraftRules.PreviewPackType).Select(ArenaRun.CopyReward).ToList()
        };
    }

    // A drafted copy's premium: the next copy of the card after the ones already in the deck. The tier budgets are spent by
    // the deck's own premium slots of this card (as the client counts them), so a premium copy gained between picks still
    // covers the next copy when no drafted copy used that tier.
    private int NextCopyPremium(ArenaRun run, string id)
    {
        if (run.PremiumsDisabled) return 0;
        int usedSignature = 0, usedGolden = 0;
        bool first = true;
        for (int index = 0; index < run.Deck.Count; index++)
            if (run.Deck[index] == id)
            {
                first = false;
                if (index >= run.DeckPremiums.Count) continue;
                if (run.DeckPremiums[index] == 3) usedSignature++;
                else if (run.DeckPremiums[index] == 1) usedGolden++;
            }
        var card = KnownCard(id);
        return ArenaRun.NextPremium(first, usedSignature, usedGolden, card != null && card.Rarity == Rarity.LEGENDARY ? 1 : 2,
            profile.OwnedCount(id, 2), profile.OwnedCount(id, 3), profile.OwnedCount(id, 1));
    }

    // Legacy copies and decks with disabled premiums show Normal. Keep the saved pick-time premiums intact.
    internal static List<int> PaddedPremiums(ArenaRun run) => run == null ? new List<int>()
        : Enumerable.Range(0, run.Deck.Count)
            .Select(index => !run.PremiumsDisabled && index < run.DeckPremiums.Count ? run.DeckPremiums[index] : 0).ToList();

    // Per-copy premium entries for the drafted deck (match entry and the frozen achievement context), pick order, legacy picks Normal.
    internal static List<LocalDeckCard> PremiumEntries(ArenaRun run) => run == null ? new List<LocalDeckCard>()
        : run.Deck.Zip(PaddedPremiums(run), (id, premium) => new LocalDeckCard { Id = id, Premium = premium }).ToList();

    private static EngineCard KnownCard(string id) { try { return Cards.FromId(id); } catch (KeyNotFoundException) { return null; } }

    private ArenaView Error(string error) { var view = View(); view.Error = error; return view; }
    private ArenaView Change(Action<LocalProfileData> change)
    {
        try { profile.CommitChange(next => { change(next); return true; }); return View(); }
        catch (Exception error) { return Error(error.Message); }
    }

    public ArenaView Begin(string requestId)
    {
        if (!ArenaRun.ValidRequest(requestId)) return Error("Invalid entry request id.");
        if (profile.ArenaRequestSeen(requestId)) {
            // A retry of the entry that started the current run is the same call; any other seen id is spent (its run is gone).
            var current = profile.ArenaRun;
            return current != null && current.EntryRequestId == requestId ? View() : Error("Entry request already used.");
        }
        if (profile.ArenaRun != null) return Error("An Arena run is already active.");
        if (profile.Pending != null) return Error("A match is pending.");
        if (profile.HasPendingRewardPresentation || profile.PackRevealPending) return Error("A reward presentation is pending.");
        if (!opponentsAvailable()) return Error("Arena opponents are unavailable.");
        var rules = DraftRules.Arena();
        if (profile.Gold < rules.EntryGold) return Error("Arena costs " + rules.EntryGold + " gold. You have " + profile.Gold + " gold.");
        return Change(next => {
            if (next.ArenaEntryRequestIds.Count >= LocalProfile.MaximumArenaRequests) throw new InvalidOperationException("Arena entry receipt limit reached.");
            string id = Guid.NewGuid().ToString("D");
            long seed = BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0);
            if (!profile.InfiniteGold) next.GoldBalance = checked(next.GoldBalance - rules.EntryGold);
            next.ArenaRun = new ArenaRun { RunId = id, Seed = seed, RulesVersion = rules.Version, GrindTier = profile.GrindTier.Id,
                Phase = ArenaPhase.ChoosingHero, HeroOffers = rules.HeroOffers(seed).ToList(), EntryGold = rules.EntryGold, EntryRequestId = requestId };
            next.ArenaEntryRequestIds.Add(requestId);
        });
    }

    public ArenaView Choose(int slot, int index)
    {
        var run = profile.ArenaRun;
        if (run == null) return Error("No Arena run.");
        var rules = DraftRules.Arena(run.RulesVersion);
        if (index < 0 || index >= rules.OfferSize) return Error("Invalid choice index.");
        int expected = run.Hero == null ? 0 : run.Picks.Count + 1;
        if (expected > 0 && slot == expected - 1 && (slot == 0 ? run.HeroIndex : run.Picks[slot - 1].Index) == index) return View();
        if (slot != expected || run.Phase != ArenaPhase.ChoosingHero && run.Phase != ArenaPhase.Drafting)
            return Error("Invalid choice slot.");
        return Change(next => {
            var current = next.ArenaRun;
            // The profile commit works from its current snapshot. A concurrent choice must never use a stale slot.
            if (current?.RunId != run.RunId || current.Phase != run.Phase || current.Picks.Count != run.Picks.Count)
                throw new InvalidOperationException("Invalid choice slot.");
            // The offer shown is the stored one; the rules generate an offer only when it is first created (next pick below).
            if (slot == 0) {
                current.HeroIndex = index; current.Hero = current.HeroOffers[index]; current.Phase = ArenaPhase.Drafting;
                current.PendingOffers = rules.Offers(current.Seed, 1, current.Hero, current.Deck).ToList();
                if (rules.LegendaryPackageSize > 0)
                    current.PendingPackages = current.PendingOffers.Select(id => rules.PackageFor(id).ToList()).ToList();
            } else {
                var packages = current.PendingPackages;
                var pick = new ArenaPick { Offers = current.PendingOffers, Index = index,
                    PackageCards = packages.Count == 0 ? new List<string>() : packages[index] };
                var cards = new[] { pick.Offers[index] }.Concat(pick.PackageCards).ToList();
                // Packages contain distinct ids. Read each copy's premium before adding the pick to the deck.
                var premiums = cards.Select(id => NextCopyPremium(current, id)).ToList();
                while (current.DeckPremiums.Count < current.Deck.Count) current.DeckPremiums.Add(0);
                current.Picks.Add(pick);
                current.Deck.AddRange(cards);
                current.DeckPremiums.AddRange(premiums);
                current.PendingPackages = new List<List<string>>();
                if (current.Deck.Count == rules.DeckSize) { current.Phase = ArenaPhase.Ready; current.PendingOffers = new List<string>(); }
                else current.PendingOffers = rules.Offers(current.Seed, current.Picks.Count + 1, current.Hero, current.Deck).ToList();
            }
        });
    }

    public ArenaView DisablePremiums()
    {
        var run = profile.ArenaRun;
        if (run == null || run.Phase == ArenaPhase.RewardPending) return Error("No active Arena draft or deck.");
        if (run.PremiumsDisabled) return View();
        return Change(next => {
            if (next.ArenaRun?.RunId != run.RunId || next.ArenaRun.Phase == ArenaPhase.RewardPending)
                throw new InvalidOperationException("No active Arena draft or deck.");
            next.ArenaRun.PremiumsDisabled = true;
        });
    }

    public ArenaView Retire()
    {
        var run = profile.ArenaRun;
        if (run == null) return Error("No Arena run.");
        if (run.Phase == ArenaPhase.RewardPending) return View();
        if (profile.Pending != null) return Error("A match is pending.");
        return Change(next => {
            next.ArenaRun.End(true, LocalProfile.RewardPackSet(next, new LocalMatchRecord { Id = run.RunId, Seed = unchecked((int)run.Seed) }));
            LocalProfile.PayArenaReward(next);
        });
    }

    public ArenaView AcknowledgeReward(string runId)
    {
        var run = profile.ArenaRun;
        if (run == null && profile.ArenaReceiptSeen(runId)) return View();
        if (run?.Phase != ArenaPhase.RewardPending || run.RunId != runId) return Error("No matching Arena reward.");
        return Change(next => next.ArenaRun = null);
    }

    // Ready only. The plugin binds MatchStarter (LocalLadder.StartArenaMatch): it builds the drafted deck, picks the Arena NPC and
    // stages the native match. Builds without the plugin (unit tests) have none, so the start is refused with a reason.
    public bool StartMatch(out string error)
    {
        var run = profile.ArenaRun;
        if (run == null || run.Phase != ArenaPhase.Ready) { error = "No Ready Arena run."; return false; }
        if (profile.Pending != null) { error = "A match is pending."; return false; }
        if (profile.HasPendingRewardPresentation || profile.PackRevealPending) { error = "A reward presentation is pending."; return false; }
        var starter = ArenaMatchHook.MatchStarter;
        if (starter == null) { error = "Arena matches are not available here."; return false; }
        return starter(run, out error);
    }
}

internal delegate bool ArenaMatchStarter(ArenaRun run, out string error);

internal static class ArenaMatchHook
{
    internal static ArenaMatchStarter MatchStarter;   // set by the plugin when a save is bound
}

public sealed partial class LocalProfile
{
    internal const int MaximumArenaRequests = MaximumRecords;
    public ArenaRun ArenaRun => data.ArenaRun?.Copy();
    internal bool ArenaPremiumsDisabled => data.ArenaRun?.PremiumsDisabled == true;
    internal bool ArenaRequestSeen(string id) => data.ArenaEntryRequestIds.Contains(id);
    internal bool ArenaReceiptSeen(string id) => data.ArenaReceipts.Any(row => row.RunId == id);

    // Follow-up match integration calls this inside its existing CommitChange, alongside per-match XP.
    public static void SettleArenaMatch(LocalProfileData next, string result)
    {
        if (next.ArenaRun == null) throw new InvalidOperationException("No Arena run.");
        var run = next.ArenaRun;
        string pack = RewardPackSet(next, new LocalMatchRecord { Id = run.RunId, Seed = unchecked((int)run.Seed) });
        next.ArenaRun = run.SettleMatch(result, pack);
        if (next.ArenaRun.Phase == ArenaPhase.RewardPending) PayArenaReward(next);
    }

    internal static void PayArenaReward(LocalProfileData next)
    {
        var run = next.ArenaRun;
        if (run?.Phase != ArenaPhase.RewardPending || run.Reward == null || next.ArenaReceipts.Any(row => row.RunId == run.RunId))
            throw new InvalidOperationException("Arena reward already paid or not due.");
        next.GoldBalance = checked(next.GoldBalance + run.Reward.Gold);
        next.DustBalance = checked(next.DustBalance + run.Reward.Dust);
        foreach (string pack in run.Reward.PackTypes) AddPacks(next, pack, 1);
        next.ArenaReceipts.Add(new ArenaReceipt { RunId = run.RunId, EntryRequestId = run.EntryRequestId,
            RulesVersion = run.RulesVersion, GrindTier = run.GrindTier, Wins = run.Wins, Losses = run.Losses,
            Reward = ArenaRun.CopyReward(run.Reward), Retired = run.Retired });
        if (next.ArenaReceipts.Count > 20) next.ArenaReceipts.RemoveAt(0);
    }

    private static void ValidateArena(LocalProfileData next)
    {
        if (next.ArenaReceipts == null || next.ArenaEntryRequestIds == null || next.ArenaReceipts.Count > 20
            || next.ArenaEntryRequestIds.Count > MaximumArenaRequests || next.ArenaEntryRequestIds.Any(id => !ArenaRun.ValidRequest(id))
            || next.ArenaEntryRequestIds.Distinct(StringComparer.Ordinal).Count() != next.ArenaEntryRequestIds.Count
            || next.ArenaReceipts.Any(row => row == null)
            || next.ArenaReceipts.Select(row => row.RunId).Distinct(StringComparer.Ordinal).Count() != next.ArenaReceipts.Count
            || next.ArenaReceipts.Select(row => row.EntryRequestId).Distinct(StringComparer.Ordinal).Count() != next.ArenaReceipts.Count) ArenaRun.Invalid();
        foreach (var row in next.ArenaReceipts) {
            var rules = DraftRules.Arena(row.RulesVersion);
            if (!Guid.TryParseExact(row.RunId, "D", out _) || !next.ArenaEntryRequestIds.Contains(row.EntryRequestId)
                || !GrindTiers.IsKnown(row.GrindTier) || row.Wins < 0 || row.Wins > rules.MaxWins || row.Losses < 0 || row.Losses > rules.MaxLosses
                || row.Wins == rules.MaxWins && row.Losses == rules.MaxLosses
                || row.Retired && (row.Wins == rules.MaxWins || row.Losses == rules.MaxLosses)
                || !row.Retired && row.Wins != rules.MaxWins && row.Losses != rules.MaxLosses) ArenaRun.Invalid();
            ArenaRun.ValidateReward(row.Reward, row.RunId, row.Wins, row.GrindTier, row.RulesVersion);
        }
        var run = next.ArenaRun;
        if (run == null) return;
        run.Validate();
        if (!next.ArenaEntryRequestIds.Contains(run.EntryRequestId)) ArenaRun.Invalid();
        var receipt = next.ArenaReceipts.SingleOrDefault(row => row.RunId == run.RunId || row.EntryRequestId == run.EntryRequestId);
        if (run.Phase != ArenaPhase.RewardPending) { if (receipt != null) ArenaRun.Invalid(); }
        else if (receipt == null || receipt.RunId != run.RunId || receipt.EntryRequestId != run.EntryRequestId
            || receipt.Wins != run.Wins || receipt.Losses != run.Losses || receipt.Retired != run.Retired
            || receipt.GrindTier != run.GrindTier || receipt.RulesVersion != run.RulesVersion
            || receipt.Reward.Gold != run.Reward.Gold || receipt.Reward.Dust != run.Reward.Dust
            || !receipt.Reward.PackTypes.SequenceEqual(run.Reward.PackTypes)) ArenaRun.Invalid();
    }
}
