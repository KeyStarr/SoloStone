// Synthetic catalog, actual LocalProfile commits. No commercial IDs or client fixtures.
internal static class MercenariesProgressionChecks
{
    private static int checks;
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
    private static LocalMercenaryProgress Row(LocalProfile p, int id) => p.MercenariesSnapshot().Collection.Single(m => m.Id == id);
    private static LocalMercenariesNode[] Boss() => new[] {
        new LocalMercenariesNode { Id = 1, Row = 0, Kind = MercenariesNodeKind.Boss } };
    private static MercenariesRewardDelta Reward(int id, long xp, long coins) =>
        new MercenariesRewardDelta { MercenaryId = id, Experience = xp, Coins = coins };
    private static void Reject(Action action, string message, string path = null)
    {
        var before = path == null ? null : File.ReadAllBytes(path);
        try { action(); }
        catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is IOException || e is OverflowException)
        {
            Check(path == null || before.SequenceEqual(File.ReadAllBytes(path)), message + ": refused with no write");
            return;
        }
        throw new Exception(message);
    }
    private static MercenariesProgressionCatalog Catalog()
    {
        var thresholds = new long[] { 0, 50, 100, 200 };
        var abilityPrices = new long[] { 10, 20, 30, 40 };
        var rows = new[] {
            new MercenaryProgressionDefinition(1, 100,
                new[] { new MercenaryAbilityProgression(10, 1, abilityPrices), new MercenaryAbilityProgression(11, 3, 20) },
                new[] { new MercenaryEquipmentProgression(20, 1, MercenariesEquipmentUnlockKind.Level, 2, 5, 10, 15),
                    new MercenaryEquipmentProgression(21, 2, MercenariesEquipmentUnlockKind.BountyWithMercenary, 99, 6, 12),
                    new MercenaryEquipmentProgression(22, 4, MercenariesEquipmentUnlockKind.Unavailable, 0) }),
            new MercenaryProgressionDefinition(2, 30, new[] { new MercenaryAbilityProgression(12, 1) },
                new[] { new MercenaryEquipmentProgression(23, 1, MercenariesEquipmentUnlockKind.BountyWithMercenary, 99, 5) }),
            new MercenaryProgressionDefinition(3, 0, new[] { new MercenaryAbilityProgression(13, 1) },
                Array.Empty<MercenaryEquipmentProgression>())
        };
        var result = new MercenariesProgressionCatalog(thresholds, rows);
        thresholds[1] = 5; abilityPrices[0] = 0; rows[0] = rows[1];
        return result;
    }
    internal static void Run(string root)
    {
        checks = 0;
        var c = Catalog();
        Check(c.Level(0) == 1 && c.Level(49) == 1 && c.Level(50) == 2 && c.Level(200) == 4 && c.Level(long.MaxValue) == 4,
            "Level table copies input and respects thresholds");
        Reject(() => new MercenariesProgressionCatalog(new long[] { 0, 0 }, new[] { c.Require(1) }), "Duplicated XP threshold");
        Reject(() => new MercenariesProgressionCatalog(new long[] { 0, 50, 100 }, new[] { c.Require(1), c.Require(1) }), "Duplicate catalog identities");
        Reject(() => new MercenaryAbilityProgression(10, 1, -1), "Negative cost");
        Reject(() => new MercenaryEquipmentProgression(20, 4, MercenariesEquipmentUnlockKind.Level, 1, 5), "Rank cap");
        var path = Path.Combine(root, "mercenaries-progression.xml");
        string teamId;
        using (var p = new LocalProfile(path))
        {
            p.InitializeMercenaries(new[] { 1 });
            Check(!File.ReadAllText(path).Contains("<AbilityRanks>") && !File.ReadAllText(path).Contains("<Teams>"), "Empty optional fields omitted");
            Check(LocalProfile.MercenaryAbilityRank(c, Row(p, 1), 10) == 1 && LocalProfile.MercenaryAbilityRank(c, Row(p, 1), 11) == 0,
                "Rank one available by level, later ability locked");
            Reject(() => p.UpgradeMercenaryAbility(c, 1, 11, 1), "Locked ability cannot spend", path);
            Reject(() => p.CraftMercenary(c, 2), "Insufficient coins", path);
            Reject(() => p.CraftMercenary(c, 999), "Unknown catalog identity", path);
            Check(p.CraftMercenary(c, 3) == 0 && Row(p, 3).Owned, "Admitted free craft creates owned record");
            var gold = p.Gold; var dust = p.DustBalance;
            string map = p.StartMercenariesBounty(99, new[] { 1 }, Boss(), true);
            var debug = p.BeginMercenariesFight(map, 1);
            p.ResolveMercenariesFight(debug, MercenariesFightOutcome.Won, 2, new[] { Reward(1, 999, 999) });
            Check(Row(p, 1).Experience == 0 && Row(p, 1).ClearedBountyIds.Count == 0 &&
                LocalProfile.MercenaryEquipmentRank(c, Row(p, 1), 21) == 0, "Debug clear cannot unlock equipment");
            map = p.StartMercenariesBounty(99, new[] { 1 }, Boss());
            var token = p.BeginMercenariesFight(map, 1);
            Reject(() => p.CraftMercenary(c, 3), "Pending fights exclude collection operations", path);
            Reject(() => p.SaveMercenariesTeam(null, "Pending", new[] { 1 }), "Pending fights exclude team edits", path);
            p.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 2, new[] { Reward(1, 100, 200), Reward(2, 0, 40) });
            var member = Row(p, 1);
            Check(member.Experience == 100 && member.Coins == 200 && member.ClearedBountyIds.SequenceEqual(new[] { 99 }),
                "Boss member evidence and XP/coins persist together");
            Check(LocalProfile.MercenaryEquipmentRank(c, member, 20) == 1 && LocalProfile.MercenaryEquipmentRank(c, member, 21) == 2
                && LocalProfile.MercenaryEquipmentRank(c, member, 22) == 0, "Level and personal bounty unlock default ranks");
            Check(!Row(p, 2).Owned && Row(p, 2).Coins == 40 && Row(p, 2).ClearedBountyIds.Count == 0,
                "Unowned currency recipient did not gain party completion");
            Reject(() => p.CraftMercenary(c, 1), "Cannot double craft", path);
            p.CommitFailure = stage => { if (stage == "replace") throw new IOException("injected"); };
            try { Reject(() => p.CraftMercenary(c, 2), "Craft rollback", path); }
            finally { p.CommitFailure = null; }
            Check(!Row(p, 2).Owned && Row(p, 2).Coins == 40, "Craft rollback leaves memory unchanged");
            Check(p.CraftMercenary(c, 2) == 10 && Row(p, 2).Owned &&
                LocalProfile.MercenaryEquipmentRank(c, Row(p, 2), 23) == 0, "Craft debits only target coins and retains nonparticipant lock");
            Reject(() => p.UpgradeMercenaryAbility(c, 1, 10, 2), "Rank skip fails", path);
            Reject(() => p.UpgradeMercenaryAbility(c, 1, 12, 1), "Cross-mercenary ability fails", path);
            Check(p.UpgradeMercenaryAbility(c, 1, 10, 1) == 190 && LocalProfile.MercenaryAbilityRank(c, Row(p, 1), 10) == 2,
                "One exact rank, immutable cost table");
            Reject(() => p.UpgradeMercenaryAbility(c, 1, 10, 1), "Stale duplicate cannot charge twice", path);
            p.CommitFailure = step => { if (step == "replace") throw new IOException("injected"); };
            try { Reject(() => p.UpgradeMercenaryAbility(c, 1, 10, 2), "Upgrade rollback", path); }
            finally { p.CommitFailure = null; }
            Check(Row(p, 1).Coins == 190 && LocalProfile.MercenaryAbilityRank(c, Row(p, 1), 10) == 2, "Upgrade rollback leaves same coins/rank");
            Check(p.UpgradeMercenaryAbility(c, 1, 10, 2) == 170 &&
                p.UpgradeMercenaryAbility(c, 1, 10, 3) == 140 &&
                p.UpgradeMercenaryAbility(c, 1, 10, 4) == 100, "Remaining ranks use catalog prices");
            Reject(() => p.UpgradeMercenaryAbility(c, 1, 10, 5), "Max ability rank", path);
            Check(LocalProfile.MercenaryAbilityRank(c, Row(p, 1), 11) == 1, "Second ability now level-unlocked");
            Reject(() => p.UpgradeMercenaryEquipment(c, 2, 23, 1), "Nonparticipant equipment stays locked", path);
            Reject(() => p.EquipMercenary(c, 1, 23), "Cross-mercenary equip refused", path);
            Reject(() => p.EquipMercenary(c, 1, 22), "Unavailable equipment refused", path);
            p.EquipMercenary(c, 1, 21);
            Check(Row(p, 1).EquippedEquipmentId == 21 && Row(p, 1).EquipmentRanks.Single().Rank == 2,
                "Equipment initial rank and selected item survive independent of prices");
            Check(p.UpgradeMercenaryEquipment(c, 1, 21, 2) == 94 && p.UpgradeMercenaryEquipment(c, 1, 21, 3) == 82,
                "Equipment tiers spend one at a time");
            Reject(() => p.UpgradeMercenaryEquipment(c, 1, 21, 4), "Max equipment rank", path);
            p.EquipMercenary(c, 1, 0);
            Check(Row(p, 1).EquippedEquipmentId == 0 && LocalProfile.MercenaryEquipmentRank(c, Row(p, 1), 21) == 4,
                "Unequip retains rank");
            var order = new List<int> { 2, 1 };
            var team = p.SaveMercenariesTeam(null, "First", order);
            teamId = team.Id; order.Clear(); team.Party.Clear();
            Check(p.MercenariesSnapshot().Teams.Single().Party.SequenceEqual(new[] { 2, 1 }), "Team preserves order, copies across boundary");
            Reject(() => p.SaveMercenariesTeam(teamId, "Bad", new[] { 1, 1 }), "Duplicate team member", path);
            Reject(() => p.SaveMercenariesTeam(teamId, "Bad", new[] { 999 }), "Unowned team member", path);
            Reject(() => p.SaveMercenariesTeam("unknown", "Bad", new[] { 1 }), "Stale team update", path);
            p.SaveMercenariesTeam(teamId, "Renamed", new[] { 1, 3, 2 });
            Check(p.MercenariesSnapshot().Teams.Single().Name == "Renamed" && p.MercenariesSnapshot().Teams.Single().Id == teamId,
                "Rename/update keeps identity");
            Check(p.Gold == gold && p.DustBalance == dust, "No normal-mode economy changes");
            p.SetNpcDifficulty(NpcDifficultyIds.Medium);
        }
        using (var p = new LocalProfile(path))
        {
            Check(Row(p, 1).Coins == 82 && LocalProfile.MercenaryAbilityRank(c, Row(p, 1), 10) == 5
                && LocalProfile.MercenaryEquipmentRank(c, Row(p, 1), 21) == 4 && Row(p, 1).EquippedEquipmentId == 0,
                "Ranks and coin balance survive ordinary commit/reopen");
            Check(p.MercenariesSnapshot().Teams.Single().Party.SequenceEqual(new[] { 1, 3, 2 }), "Team survives reopen");
            var snapshot = p.MercenariesSnapshot();
            snapshot.Collection[0].AbilityRanks.Clear();
            snapshot.Collection[0].EquipmentRanks.Clear();
            snapshot.Teams[0].Party.Clear();
            Check(Row(p, 1).AbilityRanks.Count == 1 && Row(p, 1).EquipmentRanks.Count == 1 && p.MercenariesSnapshot().Teams.Single().Party.Count == 3,
                "Nested progression snapshots cannot modify live state");
            p.DeleteMercenariesTeam(teamId);
            Reject(() => p.DeleteMercenariesTeam(teamId), "Stale team deletion", path);
            p.CommitChange(next => { next.Mercenaries.Collection.Single(m => m.Id == 1).Coins += 1000; return 0; });
            Check(Row(p, 1).Coins == 1082, "Player may edit local currency");
        }
        using (var p = new LocalProfile(path))
            Check(p.MercenariesSnapshot().Teams.Count == 0 && Row(p, 1).Coins == 1082, "Deletion/local edit retained");
        Activities(root);
        Console.WriteLine("PASS Mercenaries collection, parties, activities, abilities and equipment: " + checks + " checks");
    }
    private static void Activities(string root)
    {
        string path = Path.Combine(root, "mercenaries-activities.xml");
        var c = new MercenariesProgressionCatalog(new long[] { 0, 10, 50, 250 },
            new[] {
                new MercenaryProgressionDefinition(31, 10, new[] { new MercenaryAbilityProgression(310, 1, 5) },
                    new[] { new MercenaryEquipmentProgression(320, 1, MercenariesEquipmentUnlockKind.TaskClaimed, 500, 10) }),
                new MercenaryProgressionDefinition(32, 10, new[] { new MercenaryAbilityProgression(311, 1) }, Array.Empty<MercenaryEquipmentProgression>()),
                new MercenaryProgressionDefinition(33, 10, new[] { new MercenaryAbilityProgression(312, 1) }, Array.Empty<MercenaryEquipmentProgression>())
            });
        var tasks = new MercenariesTaskCatalog(new[] {
            new MercenaryPersonalTaskDefinition(31, new SoloStone.Mercenaries.Bounty.CampfireTask(500,
                SoloStone.Mercenaries.Bounty.CampfireObjective.BountyClear, 1, 100, requiredPartyMember: 31), 15),
            new MercenaryPersonalTaskDefinition(31, new SoloStone.Mercenaries.Bounty.CampfireTask(501,
                SoloStone.Mercenaries.Bounty.CampfireObjective.AbilityUse, 2, requiredPartyMember: 31, actorId: 31, abilityId: 310), 5)
        });
        var rules = new MercenariesTrainingRules(2, 24, 48);
        long now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc).Ticks;
        long hour = TimeSpan.TicksPerHour;
        string session1, session2;
        using (var p = new LocalProfile(path))
        {
            p.InitializeMercenaries(new[] { 31, 32, 33 });
            session1 = p.StartMercenaryTraining(c, rules, 31, now);
            session2 = p.StartMercenaryTraining(c, rules, 32, now);
            Reject(() => p.StartMercenaryTraining(c, rules, 31, now), "Duplicate training", path);
            Reject(() => p.StartMercenaryTraining(c, rules, 33, now), "Training capacity full", path);
            Reject(() => p.StartMercenaryTraining(c, rules, 34, now), "Unknown catalog trainee", path);
            Reject(() => p.StartMercenaryTraining(c, new MercenariesTrainingRules(0, 24, 48), 32, now), "Locked training facility", path);
            Reject(() => p.CollectMercenaryTraining(c, rules, 31, session1, now - 1), "Clock reversal", path);
            Reject(() => p.CollectMercenaryTraining(c, rules, 31, session1, now), "No earned XP cannot reset clock", path);
            Reject(() => p.CollectMercenaryTraining(c, rules, 32, session1, now + hour), "Wrong training session", path);
            p.AcceptMercenaryTask(tasks, 31, 500);
            p.AcceptMercenaryTask(tasks, 31, 501);
            Reject(() => p.AcceptMercenaryTask(tasks, 32, 500), "Other Mercenary task", path);
            Reject(() => p.ClaimMercenaryTask(tasks, 31, 500), "Cannot claim incomplete task", path);
            Check(LocalProfile.MercenaryEquipmentRank(c, Row(p, 31), 320) == 0, "Task equipment locked before claim");
            string map = p.StartMercenariesBounty(100, new[] { 31 }, Boss(), true);
            var token = p.BeginMercenariesFight(map, 1);
            p.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, progression:
                new MercenariesSettlementProgression(tasks, now + hour, hour));
            Check(Row(p, 31).Tasks.All(t => t.Progress == 0) && Row(p, 31).Training.StartedUtcTicks == now &&
                Row(p, 32).Training.StartedUtcTicks == now, "Debug bounty cannot advance tasks or training");
            map = p.StartMercenariesBounty(100, new[] { 31 }, Boss());
            token = p.BeginMercenariesFight(map, 1);
            var bad = new SoloStone.Mercenaries.Bounty.CampfireEvent("wrong:action:1", SoloStone.Mercenaries.Bounty.CampfireObjective.AbilityUse,
                1, 100, new[] { 31 }, 31, 310);
            Reject(() => p.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, progression:
                new MercenariesSettlementProgression(tasks, now + hour, hour, new[] { bad })), "Wrong combat event identity", path);
            var events = new[] {
                new SoloStone.Mercenaries.Bounty.CampfireEvent(token.FightId + ":action:1", SoloStone.Mercenaries.Bounty.CampfireObjective.AbilityUse,
                    1, 100, new[] { 31 }, 31, 310),
                new SoloStone.Mercenaries.Bounty.CampfireEvent(token.FightId + ":action:2", SoloStone.Mercenaries.Bounty.CampfireObjective.AbilityUse,
                    1, 100, new[] { 31 }, 31, 310)
            };
            var progression = new MercenariesSettlementProgression(tasks, now + hour, hour, events);
            p.CommitFailure = step => { if (step == "replace") throw new IOException("injected"); };
            try { Reject(() => p.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, progression: progression), "Task and training bonus rollback", path); }
            finally { p.CommitFailure = null; }
            Check(Row(p, 31).Tasks.All(t => t.Progress == 0) && Row(p, 31).Training.StartedUtcTicks == now, "Rollback preserves task/clock");
            p.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, progression: progression);
            Check(Row(p, 31).Tasks.Single(t => t.TaskId == 500).Progress == 1 &&
                Row(p, 31).Tasks.Single(t => t.TaskId == 501).Progress == 2, "Settlement advances real clear and observed action");
            Check(Row(p, 31).Training.StartedUtcTicks == now - hour && Row(p, 32).Training.StartedUtcTicks == now - hour,
                "Non-debug bounty accelerates all training once, no XP yet");
            Reject(() => p.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, progression: progression), "Repeated settlement no duplicate bonus", path);
            Check(LocalProfile.MercenaryEquipmentRank(c, Row(p, 31), 320) == 0, "Completed unclaimed task cannot equip");
            p.CommitFailure = step => { if (step == "replace") throw new IOException("injected"); };
            try { Reject(() => p.ClaimMercenaryTask(tasks, 31, 500), "Task claim rollback", path); }
            finally { p.CommitFailure = null; }
            Check(Row(p, 31).Coins == 0 && !Row(p, 31).Tasks.Single(t => t.TaskId == 500).Claimed, "Task reward/evidence rollback");
            Check(p.ClaimMercenaryTask(tasks, 31, 500) == 15 && LocalProfile.MercenaryEquipmentRank(c, Row(p, 31), 320) == 1,
                "Claim atomically pays coins and unlocks task equipment");
            Check(p.ClaimMercenaryTask(tasks, 31, 501) == 20, "Action task paid once");
            Reject(() => p.ClaimMercenaryTask(tasks, 31, 500), "Repeated task claim", path);
        }
        using (var p = new LocalProfile(path))
        {
            Check(Row(p, 31).Training.SessionId == session1 && Row(p, 32).Training.SessionId == session2 &&
                Row(p, 31).Tasks.All(t => t.Claimed), "Activities persist on native reload");
            var newRules = new MercenariesTrainingRules(2, 100, 500);
            p.CommitFailure = step => { if (step == "replace") throw new IOException("injected"); };
            try { Reject(() => p.CollectMercenaryTraining(c, newRules, 31, session1, now + hour), "Training collection rollback", path); }
            finally { p.CommitFailure = null; }
            Check(Row(p, 31).Experience == 0 && Row(p, 31).Training.SessionId == session1, "Training rollback preserves XP and session");
            var result = p.CollectMercenaryTraining(c, newRules, 31, session1, now + hour);
            Check(result.XpGranted == 48 && result.TotalExperience == 48 && result.NextSessionId != session1 &&
                Row(p, 31).Training.XpPerHour == 100, "Historical XP rate/pool; renewed session uses new rules");
            Reject(() => p.CollectMercenaryTraining(c, newRules, 31, session1, now + 2 * hour), "Stale training claim", path);
            var final = p.CollectMercenaryTraining(c, newRules, 31, result.NextSessionId, now + 20 * hour);
            Check(final.XpGranted == 202 && final.TotalExperience == 250 && final.NextSessionId == null && Row(p, 31).Training == null,
                "Training caps at maximum XP and frees slot");
            p.StopMercenaryTraining(32, session2);
            Check(Row(p, 32).Training == null && Row(p, 32).Experience == 0, "Stopping explicitly gives no XP");
            Reject(() => p.StopMercenaryTraining(32, session2), "Stale training cancellation", path);
        }
    }

}
