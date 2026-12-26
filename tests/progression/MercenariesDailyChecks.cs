using System.Xml.Linq;

internal static class MercenariesDailyChecks
{
    private static int checks;
    private static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
    private static void Reject(Action action)
    {
        try { action(); } catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is IOException)
        { checks++; return; }
        throw new Exception("Expected Mercenaries daily rejection.");
    }
    private static string Start(LocalProfile profile, int bounty, int member, bool debug = false) =>
        profile.StartMercenariesBounty(bounty, new[] { member },
            new[] { new LocalMercenariesNode { Id = 1, Row = 0, Kind = MercenariesNodeKind.Boss } }, debug);
    private static LocalMercenariesDailyQuest Quest(LocalProfile profile, string id) =>
        profile.MercenariesSnapshot().Daily.Quests.Single(q => q.QuestId == id);
    private static void Win(LocalProfile profile, int bounty, int member, bool debug = false)
    {
        string id = Start(profile, bounty, member, debug);
        profile.ResolveMercenariesFight(profile.BeginMercenariesFight(id, 1), MercenariesFightOutcome.Won, 1);
    }
    internal static void Run(string root)
    {
        checks = 0;
        string path = Path.Combine(root, "mercenaries-daily-v30.xml");
        var day = new DateTime(2026, 1, 2);
        var rules = new MercenariesDailyRules(3, 35, 8);
        string accepted, claimed, declined;
        int visitor, required, target;
        byte[] v29;
        using (var profile = new LocalProfile(path))
        {
            profile.InitializeMercenaries(new[] { 1, 2, 3, 4 });
            var state = profile.RefreshMercenariesDaily(day, 1, rules, new[] { 101, 102 });
            Check(state.Quests.Count == 3 && state.Quests.Select(q => q.VisitorId).Distinct().Count() == 3, "daily visitors unique");
            Check(state.Quests.All(q => q.RequiredMercenaryId != q.VisitorId && q.RewardCoins == 35), "daily offers store rules");
            byte[] first = File.ReadAllBytes(path);
            var same = profile.RefreshMercenariesDaily(day, 999, new MercenariesDailyRules(1, 999, 8), new[] { 123 });
            Check(same.Quests.Select(q => q.QuestId).SequenceEqual(state.Quests.Select(q => q.QuestId)) && first.SequenceEqual(File.ReadAllBytes(path)), "same day no reroll/write");
            var a = state.Quests[0]; accepted = a.QuestId; visitor = a.VisitorId; required = a.RequiredMercenaryId; target = a.BountyId;
            claimed = state.Quests[1].QuestId; declined = state.Quests[2].QuestId;
            Reject(() => profile.ClaimMercenariesDaily(accepted));
            profile.AcceptMercenariesDaily(accepted);
            Reject(() => profile.AcceptMercenariesDaily(accepted));
            profile.AcceptMercenariesDaily(claimed);
            profile.DeclineMercenariesDaily(declined);
            Reject(() => profile.AcceptMercenariesDaily(declined));
            Win(profile, target, required, true);
            Check(Quest(profile, accepted).Status == MercenariesDailyQuestStatus.Accepted, "debug boss no completion");
            Win(profile, target, visitor);
            Check(Quest(profile, accepted).Status == MercenariesDailyQuestStatus.Accepted, "wrong required mercenary no completion");
            Win(profile, target == 101 ? 102 : 101, required);
            Check(Quest(profile, accepted).Status == MercenariesDailyQuestStatus.Accepted, "wrong bounty no completion");
            var second = Quest(profile, claimed);
            Win(profile, second.BountyId, second.RequiredMercenaryId);
            Check(Quest(profile, claimed).Status == MercenariesDailyQuestStatus.Complete, "normal boss sets completion");
            long before = profile.MercenariesSnapshot().Collection.Single(m => m.Id == second.VisitorId).Coins;
            var complete = File.ReadAllBytes(path);
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected"); };
            try { Reject(() => profile.ClaimMercenariesDaily(claimed)); } finally { profile.CommitFailure = null; }
            Check(complete.SequenceEqual(File.ReadAllBytes(path)) && Quest(profile, claimed).Status == MercenariesDailyQuestStatus.Complete, "claim rollback");
            Check(profile.ClaimMercenariesDaily(claimed) == 35 &&
                profile.MercenariesSnapshot().Collection.Single(m => m.Id == second.VisitorId).Coins == before + 35, "one-time stored reward");
            Reject(() => profile.ClaimMercenariesDaily(claimed));
            // Make the first accepted quest persist across the day change.
            // If the second happened to share the first target and party, select a fresh offer.
            if (Quest(profile, accepted).Status == MercenariesDailyQuestStatus.Complete)
            {
                profile.ClaimMercenariesDaily(accepted);
                var refresh = profile.RefreshMercenariesDaily(day.AddDays(1), 2, rules, new[] { 101, 102 });
                day = day.AddDays(1);
                a = refresh.Quests.First(q => q.Status == MercenariesDailyQuestStatus.Offered);
                accepted = a.QuestId; visitor = a.VisitorId; required = a.RequiredMercenaryId; target = a.BountyId;
                profile.AcceptMercenariesDaily(accepted);
            }
            var next = profile.RefreshMercenariesDaily(day.AddDays(1), 2, rules, new[] { 101, 102 });
            day = day.AddDays(1);
            Check(next.Quests.Any(q => q.QuestId == accepted && q.Status == MercenariesDailyQuestStatus.Accepted), "accepted quest survives day rollover");
            Check(next.Quests.All(q => q.QuestId != declined && q.QuestId != claimed), "old resolved visits pruned");
            Reject(() => profile.RefreshMercenariesDaily(day.AddDays(-1), 1, rules, new[] { 101, 102 }));
            var map = Start(profile, target, required);
            var fight = profile.BeginMercenariesFight(map, 1);
            var pending = File.ReadAllBytes(path);
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected"); };
            try { Reject(() => profile.ResolveMercenariesFight(fight, MercenariesFightOutcome.Won, 1)); } finally { profile.CommitFailure = null; }
            Check(pending.SequenceEqual(File.ReadAllBytes(path)) && Quest(profile, accepted).Status == MercenariesDailyQuestStatus.Accepted,
                "daily completion rolls back with the boss");
            profile.ResolveMercenariesFight(fight, MercenariesFightOutcome.Won, 1);
            Check(Quest(profile, accepted).CompletionFightId == fight.FightId, "normal clear binds actual fight ID");
        }
        // V29 already appeared in an earlier private draft. Preserve optional
        // Mercenaries state and backup exact bytes during the V30 migration.
        var xml = XDocument.Load(path);
        xml.Root.Element("Version").Value = "29";
        xml.Save(path);
        v29 = File.ReadAllBytes(path);
        using (var profile = new LocalProfile(path))
        {
            Check(LocalProfile.SaveVersion == 30 && !LocalProfile.IsSupportedVersion(31), "V30 schema guarded");
            Check(XDocument.Load(path).Root.Element("Version").Value == "30" && File.ReadAllBytes(path + ".v29.bak").SequenceEqual(v29),
                "exact V29 backup and migration");
            Check(Quest(profile, accepted).Status == MercenariesDailyQuestStatus.Complete, "daily task persisted across migration");
            profile.ClaimMercenariesDaily(accepted);
            Check(Quest(profile, accepted).Status == MercenariesDailyQuestStatus.Claimed, "claim after reopen");
        }
        Console.WriteLine($"PASS Mercenaries daily visits and V30 migration ({checks} checks)");
    }
}
