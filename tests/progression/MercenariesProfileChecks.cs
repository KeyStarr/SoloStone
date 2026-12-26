// Synthetic IDs only. Tests exercise the real LocalProfile snapshot and commit,
// not a standalone plugin, client DBF, or the player's save.
internal static class MercenariesProfileChecks
{
    private static int checks;
    private static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
    private static void Reject(Action run, string what)
    {
        try { run(); } catch (Exception e) when (e is InvalidOperationException || e is ArgumentException || e is IOException || e is OverflowException) { checks++; return; }
        throw new Exception(what);
    }
    private static LocalMercenariesNode Node(int id, int row, MercenariesNodeKind kind, params int[] children) =>
        new LocalMercenariesNode { Id = id, Row = row, Kind = kind, Children = children.ToList() };
    private static LocalMercenariesNode[] Map() => new[] {
        Node(1, 0, MercenariesNodeKind.Combat, 2, 3), Node(2, 1, MercenariesNodeKind.Elite, 4),
        Node(3, 1, MercenariesNodeKind.Combat, 4), Node(4, 2, MercenariesNodeKind.Boss) };
    private static MercenariesRewardDelta Reward(int id, long xp, long coins = 0) =>
        new MercenariesRewardDelta { MercenaryId = id, Experience = xp, Coins = coins };
    private static LocalMercenaryProgress Row(LocalProfile profile, int id) => profile.MercenariesSnapshot().Collection.Single(m => m.Id == id);
    private static MercenariesNodeState State(LocalProfile profile, int id) => profile.MercenariesSnapshot().Run.Nodes.Single(n => n.Id == id).State;
    private static byte[] Bytes(string path) => File.ReadAllBytes(path);

    internal static void Run(string root)
    {
        checks = 0;
        string path = Path.Combine(root, "mercenaries-native.xml"), otherPath = Path.Combine(root, "mercenaries-other.xml");
        string mapId;
        MercenariesFightToken stale;
        using (var profile = new LocalProfile(path))
        using (var other = new LocalProfile(otherPath))
        {
            Check(profile.MercenariesSnapshot() == null, "An ordinary profile has no Mercenaries state");
            profile.SetNpcDifficulty(NpcDifficultyIds.Medium);
            Check(!File.ReadAllText(path).Contains("<Mercenaries>"), "Ordinary save does not write an empty slot");
            profile.InitializeMercenaries(new[] { 11, 12, 13 });
            other.InitializeMercenaries(new[] { 11, 12, 13 });
            Reject(() => profile.InitializeMercenaries(new[] { 21 }), "Initialize only once");
            int gold = profile.Gold, matches = profile.History.Count; long dust = profile.DustBalance;
            var collection = profile.Acquired.OrderBy(e => e.Key).ToArray();
            Reject(() => profile.StartMercenariesBounty(100, new[] { 11, 11 }, Map()), "Duplicate party refused");
            Reject(() => profile.StartMercenariesBounty(100, new[] { 55 }, Map()), "Unowned party member refused");
            var badMap = Map(); badMap[0].Children.Add(1);
            Reject(() => profile.StartMercenariesBounty(100, new[] { 11 }, badMap), "Broken map edge refused");
            var proposed = Map(); mapId = profile.StartMercenariesBounty(100, new[] { 11, 12, 13 }, proposed);
            proposed[0].Children.Clear();
            Check(profile.MercenariesSnapshot().Run.Nodes[0].Children.Count == 2, "Map is copied from caller");
            string otherMap = other.StartMercenariesBounty(100, new[] { 11 }, Map());
            Reject(() => profile.BeginMercenariesFight(mapId, 4), "Cannot start locked boss");
            var token = profile.BeginMercenariesFight(mapId, 1);
            Reject(() => profile.BeginMercenariesFight(mapId, 1), "Cannot start two encounters");
            Reject(() => profile.Begin("deck", "npc", 1), "Mercenaries pending fight blocks ordinary ladder start");
            Reject(() => other.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, new[] { Reward(11, 5) }), "Wrong slot refused");
            Check(other.MercenariesSnapshot().Run.MapId == otherMap && Row(other, 11).Experience == 0, "Other slot unchanged");
            byte[] pending = Bytes(path);
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected replace failure"); };
            try { Reject(() => profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, new[] { Reward(11, 45) }), "Failed commit must throw"); }
            finally { profile.CommitFailure = null; }
            Check(Bytes(path).SequenceEqual(pending) && Row(profile, 11).Experience == 0 && profile.MercenariesSnapshot().Run.FightId == token.FightId,
                "Failed replace leaves original XML and live state unchanged");
            profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, new[] { Reward(11, 45), Reward(12, 40) });
            Check(Row(profile, 11).Experience == 45 && Row(profile, 12).Experience == 40 && State(profile, 2) == MercenariesNodeState.Unlocked
                && State(profile, 3) == MercenariesNodeState.Unlocked, "Correct XP and branching map advanced together");
            byte[] settled = Bytes(path);
            Reject(() => profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 3, new[] { Reward(11, 45) }), "Duplicate normal result rejected");
            Check(Bytes(path).SequenceEqual(settled), "Duplicate result no write");
            var firstChoice = profile.BeginMercenariesFight(mapId, 2);
            profile.ResolveMercenariesFight(firstChoice, MercenariesFightOutcome.Tied, 4, new[] { Reward(11, 99, 99) });
            Check(Row(profile, 11).Experience == 45 && State(profile, 2) == MercenariesNodeState.Unlocked && profile.MercenariesSnapshot().Run.FightId == null,
                "Tie clears attempt without progression");
            var secondChoice = profile.BeginMercenariesFight(mapId, 3);
            Reject(() => profile.ResolveMercenariesFight(secondChoice, MercenariesFightOutcome.Won, 3, new[] { Reward(55, 50) }), "XP for unowned nonparty target refused");
            Check(profile.MercenariesSnapshot().Run.FightId == secondChoice.FightId, "Rejected reward leaves pending fight");
            profile.ResolveMercenariesFight(secondChoice, MercenariesFightOutcome.Won, 3);
            Check(State(profile, 2) == MercenariesNodeState.Blocked && State(profile, 4) == MercenariesNodeState.Unlocked, "Chosen branch blocks sibling");
            stale = profile.BeginMercenariesFight(mapId, 4);
            Check(profile.Gold == gold && profile.DustBalance == dust && profile.History.Count == matches && profile.Acquired.OrderBy(e => e.Key).SequenceEqual(collection), "Native non-Mercenaries economy untouched");
        }
        using (var reopen = new LocalProfile(path))
        {
            Check(reopen.MercenariesSnapshot().Run.FightId == stale.FightId, "Pending fight persisted on real native XML");
            Reject(() => reopen.ResolveMercenariesFight(stale, MercenariesFightOutcome.Won, 3), "Token never transfers between profile instances");
            reopen.RecoverInterrupted();
            Check(reopen.MercenariesSnapshot().Run.FightId == null && State(reopen, 4) == MercenariesNodeState.Unlocked, "Interrupted recovery clears only marker");
            var boss = reopen.BeginMercenariesFight(mapId, 4);
            byte[] reopenedBytes = Bytes(path);
            Reject(() => stale.Owner.ResolveMercenariesFight(stale, MercenariesFightOutcome.Won, 99, new[] { Reward(11, 999) }),
                "A delayed result on the disposed token owner must fail");
            stale.Owner.Dispose(); // Repeated disposal after a new owner opens the same path is harmless.
            Check(Bytes(path).SequenceEqual(reopenedBytes) && reopen.MercenariesSnapshot().Run.FightId == boss.FightId
                && Row(reopen, 11).Experience == 45, "Disposed profile callback cannot overwrite the new owner's pending save");
            var receipt = reopen.ResolveMercenariesFight(boss, MercenariesFightOutcome.Won, 2, new[] { Reward(11, 55, 10), Reward(14, 0, 30) });
            Check(receipt.BountyCleared && receipt.RewardsGranted && Row(reopen, 11).Experience == 100 && Row(reopen, 14).Coins == 30 && !Row(reopen, 14).Owned,
                "Boss clear, owned-party XP and unowned-target coins committed together");
            byte[] clear = Bytes(path);
            Reject(() => reopen.ResolveMercenariesFight(boss, MercenariesFightOutcome.Won, 2, new[] { Reward(11, 55, 10) }), "Repeated boss refused");
            Check(Bytes(path).SequenceEqual(clear) && reopen.MercenariesSnapshot().Clears.Single().Count == 1, "Clear and rewards exactly once");
            string debugMap = reopen.StartMercenariesBounty(100, new[] { 11 }, new[] { Node(1, 0, MercenariesNodeKind.Boss) });
            var debugToken = reopen.BeginMercenariesFight(debugMap, 1);
            reopen.MarkMercenariesDebugFight(debugToken);
            Check(reopen.MercenariesSnapshot().Run.DebugTainted, "Debug taint durable before edit");
        }
        using (var reopen = new LocalProfile(path))
        {
            reopen.RecoverInterrupted();
            var run = reopen.MercenariesSnapshot().Run;
            Check(run.DebugTainted && run.FightId == null, "Debug taint survives interrupted reload");
            var token = reopen.BeginMercenariesFight(run.MapId, 1);
            var receipt = reopen.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 1, new[] { Reward(11, 999, 999), Reward(99, 0, 999) });
            Check(receipt.BountyCleared && receipt.DebugRun && !receipt.RewardsGranted && Row(reopen, 11).Experience == 100 && Row(reopen, 11).Coins == 10
                && reopen.MercenariesSnapshot().Clears.Single().Count == 1 && !reopen.MercenariesSnapshot().Collection.Any(r => r.Id == 99),
                "Tainted boss advances debug run only, no XP, coins, ownership or clear");
            string defeatMap = reopen.StartMercenariesBounty(101, new[] { 11 }, new[] { Node(1, 0, MercenariesNodeKind.Boss) });
            var lost = reopen.BeginMercenariesFight(defeatMap, 1);
            reopen.ResolveMercenariesFight(lost, MercenariesFightOutcome.Lost, 2, new[] { Reward(11, 99, 99) });
            Check(!reopen.MercenariesSnapshot().Run.Active && Row(reopen, 11).Experience == 100 && reopen.MercenariesSnapshot().Clears.Count == 1, "Defeat no win rewards");
            // An unrelated native save must deep-copy and retain the current Mercenaries state.
            reopen.SetNpcDifficulty(NpcDifficultyIds.Medium);
        }
        using (var reopen = new LocalProfile(path))
        {
            Check(Row(reopen, 11).Experience == 100 && Row(reopen, 14).Coins == 30 && reopen.MercenariesSnapshot().Clears.Single().Count == 1, "Ordinary commits and reload retain the separate slot");
            var copied = reopen.MercenariesSnapshot(); copied.Collection.Clear();
            Check(reopen.MercenariesSnapshot().Collection.Count > 0, "Snapshot cannot mutate real collection");
        }
        CrossMode(root);
        Console.WriteLine("PASS Mercenaries native profile and combat settlement: " + checks + " checks");
    }

    private static void CrossMode(string root)
    {
        string path = Path.Combine(root, "mercenaries-cross-mode.xml");
        var definition = ShippedRuns.Enabled(RunCatalog.ForScenario(2663));
        bool Playable(string id) { try { return SabberStoneCore.Model.Cards.FromId(id).Implemented; } catch (KeyNotFoundException) { return false; } }
        bool Labelled(string id) { try { return SabberStoneCore.Model.Cards.FromId(id) != null; } catch (KeyNotFoundException) { return false; } }
        var engine = new RunEngine(RunAdmission.Evaluate(definition, Playable, Labelled));
        using (var profile = new LocalProfile(path))
        {
            profile.InitializeMercenaries(new[] { 91, 92, 93 });
            string map = profile.StartMercenariesBounty(201, new[] { 91 }, new[] { Node(1, 0, MercenariesNodeKind.Boss) });
            var token = profile.BeginMercenariesFight(map, 1);
            Reject(() => profile.StartRun(engine, "MAGE", "HERO_08", 11), "Mercenaries pending blocks native adventure start");
            profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Interrupted, 0);
            profile.StartRun(engine, "MAGE", "HERO_08", 11);
            var fight = profile.BeginRunFight(engine);
            Reject(() => profile.BeginMercenariesFight(map, 1), "Native adventure fight blocks Mercenaries start");
            profile.CancelRunFight(definition, fight.Id, engine.Difficulty);
            token = profile.BeginMercenariesFight(map, 1);
            Reject(() => profile.BeginRunFight(engine), "Mercenaries pending blocks native adventure fight");
            profile.RecoverInterrupted();
            Check(profile.MercenariesSnapshot().Run.FightId == null && profile.RunOf(definition) != null, "Recovering Mercenaries preserves native adventure run");
            var saved = profile.MercenariesSnapshot();
            profile.CommitChange(next => { next.Mercenaries.Collection[0].Owned = false; return 0; });
            Reject(() => profile.BeginMercenariesFight(map, 1), "Player-edited unavailable party refuses launch, not profile load");
            profile.CommitChange(next => { next.Mercenaries = saved; return 0; });
            Check(profile.BeginMercenariesFight(map, 1).MapId == map, "Playable party restored without anti-tamper restriction");
        }
    }
}
