using NativeArenaBoundary;
using NativeArenaBoundary.PegasusShared;

internal static class UndergroundArenaChecks
{
    private static void Check(bool ok, string why) { if (!ok) throw new Exception("Underground: " + why); }
    private static ArenaView Ok(ArenaView view) { Check(view.Error == null, view.Error); return view; }
    private static void Draft(ArenaService service, string request)
    {
        var entry = Ok(service.Begin(request));
        Ok(service.Choose(0, 0));
        for (int i = 1; i <= entry.MaxSlot; i++) Ok(service.Choose(i, 0));
        Check(service.View().Phase == ArenaPhase.Ready, "draft did not finish");
    }

    private static LocalMatchRecord Play(LocalProfile profile, ArenaService service, string result, bool acknowledge = true)
    {
        var view = service.View();
        string key = ArenaRules.DeckKey(view.RunId);
        const string npc = "npc.g.0001", id = "npc-arena-0001";
        var deck = LocalDecks.ArenaDeckFor(key, view.HeroCardId, view.Deck);
        var context = profile.AchievementContextFor(deck, true, npc, 1300, "Gold", null, null, true);
        var match = profile.BeginLaunch(key, id, 11, npc, id, 1300, context, ArenaRules.Mode, _ => { });
        var done = profile.Settle(match.Id, result, 9, false);
        if (acknowledge) profile.AcknowledgeRewardPresentation(match.Id);
        return done;
    }

    internal static void Run(string root)
    {
        var path = Path.Combine(root, "underground.xml");
        string[] offers;
        string id;
        using (var profile = new LocalProfile(path)) {
            var regular = new ArenaService(profile, () => true);
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            profile.CommitChange(next => { next.GoldBalance = 5000; return true; });
            for (int round = 0; round < 2; round++) {
                Draft(regular, "regular-" + round);
                for (int i = 0; i < (round == 0 ? 4 : 2); i++) Play(profile, regular, "Won");
                if (round == 0) Ok(regular.AcknowledgeReward(Ok(regular.Retire()).RunId));
            }
            int balance = profile.Gold;
            Check(!profile.UndergroundUnlocked && service.Begin("underground").Error != null && balance == profile.Gold,
                "six wins cannot start or spend");
            Play(profile, regular, "Won");
            Check(profile.UndergroundUnlocked && profile.RegularArenaLifetimeWins == 7, "seventh win across two runs");
            balance = profile.Gold;
            Draft(service, "underground");
            id = service.View().RunId;
            Check(profile.Gold == balance - 300 && service.View().MaxWins == 12 && service.View().MaxLosses == 3, "entry");
            var rating = profile.RegularArenaRating;
            Play(profile, service, "Lost", acknowledge: false);
            Check(profile.RegularArenaRating == rating && profile.UndergroundArenaRating < 1250
                && service.View().Phase == ArenaPhase.RedraftPending && !service.StartMatch(out _), "loss requires redraft");
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true, profile.ArenaModeOnStartup);
            Check(service.Mode == ArenaMode.Underground && service.View().RunId == id && profile.ArenaRun.Wins == 3,
                "recovered results must return to the Underground run with Regular still in progress");
            profile.AcknowledgeRewardPresentation(profile.PendingRewardPresentation.Id);
            Check(profile.ArenaModeOnStartup == ArenaMode.Regular && service.View().Phase == ArenaPhase.RedraftPending,
                "acknowledging the recovered result keeps the selected redraft");
            var session = NativeArena.BuildSession(service.View());
            Check(session.UndergroundSession.State == ArenaSessionState.MIDRUN_REDRAFT_PENDING && !session.Session.IsActive
                && session.CurrentSeason.UndergroundRewards.Count == 13, "native redraft session");
            Ok(service.BeginRedraft());
            Ok(service.Redraft(1, 0));
            Check(service.Redraft(1, 1).Error != null, "stale choice");
            offers = Ok(service.Redraft(2, 1)).Offers.ToArray();
        }
        using (var profile = new LocalProfile(path)) {
            var service = new ArenaService(profile, () => true, ArenaMode.Underground);
            var view = service.View();
            Check(view.RunId == id && view.RedraftSlot == 3 && view.Offers.SequenceEqual(offers)
                && view.Reserve.Count == 2 && view.Deck.Count == 30, "reload pending choice");
            var contents = NativeArena.BuildContents(view);
            Check(contents.IsUnderground && contents.RedraftSlot + 1 == 3 && contents.MaxRedraftSlot + 1 == 5
                && contents.Choices.Count == 3 && contents.DeckInfo.Cards.Sum(card => card.Count) == 30
                && contents.RedraftDeckId != contents.DeckInfo.Deck && contents.RedraftDeckInfo.Cards.Sum(card => card.Count) == 2,
                "native redraft restores the next choice and a separate reserve");
            var unchanged = profile.GetArenaRun(ArenaMode.Underground);
            unchanged.RedraftPicks[0].Offers[unchanged.RedraftPicks[0].Index] = unchanged.Deck[0];
            unchanged.Deck.Reverse();
            Check(!unchanged.UsesRedraftCard(), "duplicate reserve cards and reordering alone do not earn Second Wind");
            for (int loss = 1; loss <= 2; loss++) {
                if (loss == 2) {
                    Play(profile, service, "Lost");
                    Ok(service.BeginRedraft());
                }
                var picks = new List<string>(loss == 1 ? view.Reserve : Array.Empty<string>());
                for (int slot = loss == 1 ? 3 : 1; slot <= 5; slot++) {
                    var partial = service.View();
                    Check(NativeArena.BuildContents(partial).RedraftDeckInfo.Cards.Sum(card => card.Count) == slot - 1,
                        "resuming a redraft must not replay earlier discards");
                    picks.Add(partial.Offers[0]);
                    Ok(service.Redraft(slot, 0));
                }
                view = service.View();
                Check(view.Phase == ArenaPhase.Editing && view.Reserve.Count == loss * 5 && view.Deck.Count == 30,
                    "thirty plus five reserve cards per non-final loss");
                var editor = NativeArena.BuildContents(view);
                var additions = editor.RedraftDeckInfo.Cards.SelectMany(card => Enumerable.Repeat(card.DbId, card.Count));
                Check(editor.DeckInfo.Cards.Sum(card => card.Count) == 30
                    && additions.OrderBy(x => x).SequenceEqual(picks.Select(GameUtils.TranslateCardIdToDbId).OrderBy(x => x)),
                    "the native editor must open with exactly the current five picks and the last playable deck");
                var before = File.ReadAllBytes(path);
                Check(service.SaveDeck(view.Deck.Skip(1).ToList()).Error != null
                    && service.SaveDeck(Enumerable.Repeat(view.Deck[0], 30).ToList()).Error != null
                    && service.SaveDeck(view.Deck.Skip(1).Append("FORGED").ToList()).Error != null
                    && File.ReadAllBytes(path).SequenceEqual(before), "invalid edits changed the save");
                var revised = view.Deck.Skip(1).Append(picks.Last()).ToList();
                Ok(service.SaveDeck(revised));
                Check(service.View().Deck.SequenceEqual(revised) && service.View().Phase == ArenaPhase.Ready, "edited deck ready");
                var won = Play(profile, service, "Won");
                Check(won.AchievementGrants.Count == (loss == 1 ? 1 : 0), "Second Wind paid once");
            }
            Play(profile, service, "Lost");
            Check(service.View().Phase == ArenaPhase.RewardPending && service.BeginRedraft().Error != null
                && profile.RegularArenaLifetimeWins == 7 && profile.ArenaRun.Wins == 3, "no third redraft or Regular change");
            Ok(service.AcknowledgeReward(id));
            Draft(service, "underground-sweep");
            profile.CommitChange(next => { next.UndergroundArenaRun.Wins = 11; return true; });
            var sweep = Play(profile, service, "Won");
            Check(sweep.AchievementGrants.Count == 2 && profile.OwnedHeroSkins.Contains("HERO_10cb")
                && service.View().Reward.PackTypes.Count > 1, "perfect run rewards");
        }
        using (var profile = new LocalProfile(path)) {
            Check(profile.OwnedHeroSkins.Contains("HERO_10cb") && profile.GetArenaRun(ArenaMode.Underground).Wins == 12
                && profile.ArenaRun.Wins == 3 && profile.RegularArenaLifetimeWins == 7, "independent records and rewards after restart");
        }
        using (var profile = new LocalProfile(Path.Combine(root, "unlock.xml"), new ProfileOptions { UnlockUnderground = true, InfiniteGold = true })) {
            Check(profile.UndergroundUnlocked && profile.RegularArenaLifetimeWins == 0, "cheat grants access without fake wins");
            var early = new ArenaService(profile, () => true, ArenaMode.Underground);
            NativeArena.DraftUnderground(profile, early);
            Play(profile, early, "Lost");
            NativeArena.CheckUndergroundTransport(profile, early);
        }
        Console.WriteLine("PASS Underground: unlock, mode switching, restart, redrafts, edits, terminal losses and feats");
    }
}
