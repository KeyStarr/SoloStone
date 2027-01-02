using System;
using System.IO;
using System.Linq;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;

// Regular Arena at a past point in time (LocalDecks.Era): offers only that time's cards and classes, keeps Regular's limits
// and rewards, and stays in the era the run started in whatever the option says later.
internal static class EraArenaChecks
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception("EraArena: " + message); }
    private static void Ok(ArenaView view) => Check(view.Error == null, view.Error ?? "");

    private static void Tables()
    {
        var regular = DraftRules.For(ArenaMode.Regular);
        Check(ReferenceEquals(regular, DraftRules.For(ArenaMode.Regular, DraftRules.CurrentVersion, null)), "no era is today's Arena");
        foreach (var era in EraCatalog.All)
        {
            var rules = DraftRules.For(ArenaMode.Regular, DraftRules.CurrentVersion, era.Id);
            Check(rules.EntryGold == regular.EntryGold && rules.MaxWins == regular.MaxWins && rules.MaxLosses == regular.MaxLosses
                && rules.DeckSize == 30 && rules.MaxSlot == 30 && rules.LegendaryPackageSize == 0 && rules.SynergyEarlyChance == 0, era.Id + " limits");
            Check(rules.Heroes.Count == LocalCoreProgression.Heroes.Count(hero => EraCatalog.HasClass(era.Id, LocalDecks.HeroClass(hero))), era.Id + " classes");
            Check(rules.Pool.Count > 300 && rules.Pool.All(card => EraCatalog.IsLegal(era.Id, card.Id)), era.Id + " pool " + rules.Pool.Count);
            foreach (string hero in rules.Heroes)
            {
                var draft = DraftBot.DraftPlain(rules, era.Index * 100 + 7, 0.75, hero);
                Check(draft.Deck.Count == 30 && draft.Deck.All(id => LocalDecks.IsAllowedInDeck(Cards.FromId(id), LocalDecks.HeroClass(hero))), era.Id + " " + hero + " draft");
                LocalDecks.ArenaDeckFor("arena:test", hero, draft.Deck).Build();
            }
        }
        foreach (var (mode, era) in new[] { (ArenaMode.Underground, "naxxramas"), (ArenaMode.Classic, "naxxramas"), (ArenaMode.Regular, "no-such-era") })
        {
            bool refused = false;
            try { DraftRules.For(mode, DraftRules.CurrentVersion, era); } catch (InvalidOperationException) { refused = true; }
            Check(refused, mode + " " + era + " accepted");
        }
    }

    private static void Run(string root)
    {
        string path = Path.Combine(root, "era-run.xml");
        try
        {
            LocalDecks.Era = "naxxramas";
            using (var profile = new LocalProfile(path))
            {
                profile.CommitChange(next => { next.GoldBalance = 100000; return true; });
                var service = new ArenaService(profile, () => true);
                Check(service.View().Era == "naxxramas", "the next run's era is shown before entry");
                Ok(service.Begin("era-1"));
                LocalDecks.Era = "darkmoon";   // a later change never touches the run
                Ok(service.Choose(0, 0));
                for (int slot = 1; slot <= 30; slot++)
                {
                    Check(service.View().OfferPackages.Count == 0 && service.View().Offers.All(id => EraCatalog.IsLegal("naxxramas", id)), "slot " + slot + " offers");
                    Ok(service.Choose(slot, slot % 3));
                }
                Check(service.View().Phase == ArenaPhase.Ready && new ArenaService(profile, () => true, ArenaMode.Underground).View().Era == null, "drafted; Underground has no era");
            }
            LocalDecks.Era = null;
            using (var profile = new LocalProfile(path))
            {
                var service = new ArenaService(profile, () => true);
                var run = profile.ArenaRun;
                Check(run.Era == "naxxramas" && run.Deck.Count == 30 && service.View().Era == "naxxramas", "the run reloads in its era");
                var deck = LocalDecks.ArenaDeckFor(ArenaRules.DeckKey(run.RunId), run.Hero, run.Deck);
                for (int loss = 1; loss <= 2; loss++)
                {
                    var context = profile.AchievementContextFor(deck, true, "npc.g.0001", 1300, "Gold", ArenaService.PremiumEntries(run), null, true);
                    var match = profile.BeginLaunch(deck.Id, "npc-arena-era-naxxramas-001", 11 + loss, "npc.g.0001", "npc-arena-era-naxxramas-001", 1300, context, ArenaRules.Mode, _ => { });
                    profile.Settle(match.Id, "Lost", 8, false);
                    Check(profile.AcknowledgeRewardPresentation(match.Id), "match acknowledged");
                }
                Check(service.View().Phase == ArenaPhase.RewardPending, "two losses end the run");
                Ok(service.AcknowledgeReward(run.RunId));
                Ok(service.Begin("era-2"));
                Check(profile.ArenaRun.Era == null, "with the option off the next run is today's Arena");
            }
            using (var profile = new LocalProfile(path)) Check(profile.ArenaRun.Era == null, "history of an era run loads");
        }
        finally { LocalDecks.Era = null; }
    }

    internal static void RunAll(string root)
    {
        Tables(); Run(root);
        Console.WriteLine("PASS EraArena: " + EraCatalog.All.Count + " era tables, run keeps its era, settlement and reload");
    }
}
