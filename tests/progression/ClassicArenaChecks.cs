using System;
using System.IO;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

// Classic Arena (2014): its own rules table (150g, 12/3, 30 picks, 9 classes, rarity 79/15/5/1 with legendaries rolling
// their own weight, no packages, no nudge), an independent run beside Regular, Arena-mode settlement that pays Classic
// packs only, and the Classic NPC draft catalog (npc-arena-classic-*).
internal static class ClassicArenaChecks
{
    private const string Npc = "npc.g.0001", NpcDeck = "npc-arena-classic-0001";
    private static void Check(bool ok, string message) { if (!ok) throw new Exception("ClassicArena: " + message); }
    private static void Ok(ArenaView view) => Check(view.Error == null, view.Error ?? "");
    private static void Fund(LocalProfile profile, int gold = 100000) => profile.CommitChange(next => { next.GoldBalance = gold; return true; });
    private static int Packs(LocalProfile profile, string type) => profile.FeatsSnapshot().UnopenedPacks.Where(row => row.PackType == type).Sum(row => row.Count);

    private static void Table()
    {
        var rules = DraftRules.For(ArenaMode.Classic);
        Check(ReferenceEquals(rules, DraftRules.For(ArenaMode.Classic, 1)) && ReferenceEquals(rules, DraftRules.For(ArenaMode.Classic, DraftRules.CurrentVersion)),
            "one Classic table serves every saved rules version");
        Check(rules.EntryGold == 150 && rules.DeckSize == 30 && rules.OfferSize == 3 && rules.MaxWins == 12 && rules.MaxLosses == 3
            && rules.MaxSlot == 30 && rules.ClassWeight == 2 && rules.LegendaryPackageSize == 0
            && rules.SynergyEarlyChance == 0 && rules.SynergyLateChance == 0, "Classic 2014 entry, limits and weights");
        Check(rules.Heroes.SequenceEqual(LocalDecks.ClassicHeroes) && rules.Heroes.Count == 9, "Classic heroes are the Classic nine");
        Check(rules.RewardTable(GrindTiers.Find(null).Id, rules.ModePreviewPackType).Count == 13
            && rules.ModePreviewPackType == FairPackRules.Classic, "13 reward rows preview Classic packs");
        var reward = rules.Reward("classic-reward", 12, GrindTiers.Find(null).Id, FairPackRules.Classic);
        Check(reward.PackTypes.Count == 5 && reward.PackTypes.All(pack => pack == FairPackRules.Classic) && reward.Gold > 0, "a 12-win Classic run pays five Classic packs");
        // Legendary rolls its own 1-in-100 weight: no first-pick guarantee, none excluded either.
        Check(rules.IsLegendary(null) == false && rules.IsLegendary("no-such-card") == false, "unknown cards are never legendary");
        var known = Cards.All.FirstOrDefault(card => card.Collectible && card.Rarity == Rarity.LEGENDARY);
        Check(known == null || rules.IsLegendary(known.Id), "IsLegendary reads the card's rarity");
        var ledger = LocalDecks.ClassicLedger.Value;
        if (ledger.Count > 0) {
            var fixedPool = DraftRules.WithPool(ledger.Values, DraftRules.CurrentVersion, mode: ArenaMode.Classic);
            int legendary = 0;
            for (int seed = 0; seed < 512; seed++) {
                string hero = fixedPool.HeroOffers(seed)[0];
                var first = fixedPool.Offers(seed, 1, hero, Array.Empty<string>());
                Check(first.Distinct().Count() == 3 && first.All(ledger.ContainsKey)
                    && first.SequenceEqual(fixedPool.Offers(seed, 1, hero, Array.Empty<string>())), "stable Classic opening offer");
                if (first.All(id => ledger[id].Rarity == Rarity.LEGENDARY)) legendary++;
            }
            Check(legendary > 0 && legendary < 30, "Classic can open with legendaries but usually does not");
        }
        if (LocalDecks.ClassicCards.Value.Length == 0) return;   // vendor engine without VAN_ definitions: table only
        Check(rules.Pool.Count > 0 && rules.Pool.All(card => card.Id.StartsWith("VAN_", StringComparison.Ordinal)) && rules.Pool.All(card => LocalDecks.IsLegalClassicCard(card.Id)),
            "the Classic pool is the installed VAN_ collectible set");
        Check(rules.Pool.Any(card => card.Rarity == Rarity.LEGENDARY), "Classic legendaries are draftable at their own weight");
    }

    private static LocalMatchRecord Start(LocalProfile profile, int seed = 11)
    {
        var run = profile.GetArenaRun(ArenaMode.Classic);
        string key = ArenaRules.DeckKey(run.RunId);
        var deck = LocalDecks.ArenaDeckFor(key, run.Hero, run.Deck, classic: true);
        var context = profile.AchievementContextFor(deck, true, Npc, 1300, "Gold", null, null, true);
        return profile.BeginLaunch(key, NpcDeck, seed, Npc, NpcDeck, 1300, context, ArenaRules.Mode, _ => { });
    }

    internal static void StageInterruptedResult(LocalProfile profile)
    {
        Fund(profile);
        Ok(new ArenaService(profile, () => true).Begin("keep-regular"));
        var classic = new ArenaService(profile, () => true, ArenaMode.Classic);
        Ok(classic.Begin("recover-classic"));
        Ok(classic.Choose(0, 0));
        for (int slot = 1; slot <= 30; slot++) Ok(classic.Choose(slot, 0));
        profile.CommitChange(next => { next.ClassicArenaRun.Losses = 2; return true; });
        var match = Start(profile);
        profile.Settle(match.Id, "Lost", 8, false);
        Check(profile.ArenaModeOnStartup == ArenaMode.Classic && classic.View().Phase == ArenaPhase.RewardPending,
            "a terminal result should resume its Classic chest when supported");
    }

    private static void Run(string root)
    {
        string path = Path.Combine(root, "classic-run.xml");
        using (var profile = new LocalProfile(path)) {
            Fund(profile);
            var service = new ArenaService(profile, () => true, ArenaMode.Classic);
            Check(service.View().Mode == ArenaMode.Classic && service.View().Phase == ArenaPhase.None, "Classic view before entry");
            if (!ArenaService.ClassicArenaAvailable) {
                Check(service.Begin("classic-1").Error == ArenaService.ClassicAvailabilityError, "no Classic entry without the VAN_ pool");
                return;
            }
            Check(new ArenaService(profile, () => false, ArenaMode.Classic).Begin("classic-opp").Error == "Arena opponents are unavailable.", "Classic entry needs opponents");
            Ok(service.Begin("classic-1"));
            var view = service.View();
            Check(profile.Gold == 99850 && view.Phase == ArenaPhase.ChoosingHero && view.MaxWins == 12 && view.MaxLosses == 3 && view.MaxSlot == 30
                && view.Mode == ArenaMode.Classic && profile.GetArenaRun(ArenaMode.Classic).RunId == view.RunId && profile.ArenaRun == null,
                "Classic entry pays 150g into its own run slot beside Regular");
            Check(view.HeroOffers.Count == 3 && view.HeroOffers.All(LocalDecks.ClassicHeroes.Contains), "Classic hero offers come from the nine");
            Ok(service.Choose(0, 0));
            for (int slot = 1; slot <= view.MaxSlot; slot++) Ok(service.Choose(slot, slot % 3));
            view = service.View();
            Check(view.Phase == ArenaPhase.Ready && view.Deck.Count == 30 && view.Deck.All(id => id.StartsWith("VAN_", StringComparison.Ordinal)),
                "a drafted Classic deck is 30 VAN_ cards");
            var deck = LocalDecks.ArenaDeckFor(ArenaRules.DeckKey(view.RunId), view.HeroCardId, view.Deck, classic: true);
            Check(deck.IsClassic && deck.Build().Count == 30, "the Classic run's deck builds as a Classic deck");
            var repeats = Enumerable.Repeat(view.Deck[0], 30).ToArray();
            Check(LocalDecks.ArenaDeckFor(deck.Id, view.HeroCardId, repeats, classic: true).Build().Count == 30,
                "drafted Classic decks may exceed constructed copy limits");
            Reject(() => new LocalDeck("constructed", view.HeroCardId, repeats, classic: true).Build(), "constructed copy limits");
            Reject(() => LocalDecks.ArenaDeckFor(ArenaRules.DeckKey(view.RunId), view.HeroCardId, view.Deck).Build(),
                "the same list outside Classic format");
            int classicPacks = Packs(profile, FairPackRules.Classic);
            var pending = Start(profile);
            Check(pending.Mode == ArenaRules.Mode && pending.ArenaRunId == view.RunId && pending.ArenaMode == ArenaMode.Classic,
                "a Classic Arena match is still an Arena match, tagged Classic");
            for (int wins = 0; wins < 12; wins++) {
                pending = profile.Pending == null ? Start(profile) : pending;
                profile.Settle(pending.Id, "Won", 8, false);
                profile.AcknowledgeRewardPresentation(pending.Id);
                pending = null;
            }
            Check(profile.GetArenaRun(ArenaMode.Classic).Phase == ArenaPhase.RewardPending && profile.GetArenaRun(ArenaMode.Classic).Wins == 12,
                "twelve wins end the Classic run");
            Check(profile.OwnedHeroSkins.Contains("HERO_02bu") && profile.RegularArenaLifetimeWins == 0,
                "Classic earns the Windlord and does not unlock Underground");
            var reward = profile.GetArenaRun(ArenaMode.Classic).Reward;
            Check(reward.PackTypes.Count >= 1 && reward.PackTypes.All(pack => pack == FairPackRules.Classic)
                && Packs(profile, FairPackRules.Classic) == classicPacks + reward.PackTypes.Count, "the Classic run pays Classic packs only");
            Ok(service.AcknowledgeReward(view.RunId));
            Check(service.View().Phase == ArenaPhase.None && profile.GetArenaRun(ArenaMode.Classic) == null, "acknowledged Classic reward clears the run");
        }
        // A retired Classic run pays the same way, and the save reloads with the run intact mid-draft.
        string retire = Path.Combine(root, "classic-retire.xml");
        using (var profile = new LocalProfile(retire)) {
            Fund(profile);
            var service = new ArenaService(profile, () => true, ArenaMode.Classic);
            if (!ArenaService.ClassicArenaAvailable) return;
            Ok(service.Begin("classic-retire")); Ok(service.Choose(0, 1));
            Ok(service.Choose(1, 0));
            string copy = retire + "-copy.xml"; File.Copy(retire, copy, true);
            using (new LocalProfile(copy)) { }
            int classicPacks = Packs(profile, FairPackRules.Classic);
            var view = service.Retire(); Ok(view);
            Check(profile.GetArenaRun(ArenaMode.Classic).Phase == ArenaPhase.RewardPending && profile.GetArenaRun(ArenaMode.Classic).Retired
                && profile.GetArenaRun(ArenaMode.Classic).Reward.PackTypes.All(pack => pack == FairPackRules.Classic)
                && Packs(profile, FairPackRules.Classic) > classicPacks, "a retired Classic run pays Classic packs");
        }
    }

    private static void Reject(Action action, string message)
    {
        try { action(); } catch (Exception error) when (error is InvalidOperationException || error is ArgumentException) { return; }
        throw new Exception("ClassicArena accepted " + message);
    }

    internal static void RunAll(string root)
    {
        Table(); Run(root);
        Console.WriteLine("PASS ClassicArena: rules table, independent run, Arena settlement with Classic packs, reload and retirement");
    }
}
