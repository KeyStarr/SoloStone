using SoloStone.Mercenaries.Bounty;

internal static class MercenariesTreasureChecks
{
    private static int checks;
    private static void Check(bool value, string description)
    { checks++; if (!value) throw new Exception(description); }
    private static void Reject(Action callback, string description)
    {
        try { callback(); }
        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is IOException)
        { checks++; return; }
        throw new Exception(description);
    }
    private static LocalMercenariesNode Node(int id, int row, MercenariesNodeKind kind, params int[] children)
        => new LocalMercenariesNode { Id = id, Row = row, Kind = kind, Children = children.ToList() };
    private static LocalMercenariesNode[] Map() => new[] {
        Node(1, 0, MercenariesNodeKind.Combat, 2), Node(2, 1, MercenariesNodeKind.Elite, 3),
        Node(3, 2, MercenariesNodeKind.Combat, 4), Node(4, 3, MercenariesNodeKind.Boss) };
    private static MercenariesTreasureOfferSpec Spec(int merc = 1) => new MercenariesTreasureOfferSpec {
        MercenaryId = merc, BountyLevel = 1, Seed = 2,
        Admitted = new[]{ new TreasureDefinition(10, 5, new int[0]), new TreasureDefinition(11, 2, new[] { 1 }) }
    };
    internal static void Run(string root)
    {
        checks = 0;
        string path = Path.Combine(root, "mercenaries-treasure.xml"), map, first;
        using (var profile = new LocalProfile(path))
        {
            profile.InitializeMercenaries(new[] { 1, 2 });
            map = profile.StartMercenariesBounty(1, new[] { 1, 2 }, Map());
            var token = profile.BeginMercenariesFight(map, 1);
            byte[] pending = File.ReadAllBytes(path);
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected"); };
            try { Reject(() => profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 1, treasure:Spec()), "failed offer commit must throw"); }
            finally { profile.CommitFailure = null; }
            Check(pending.SequenceEqual(File.ReadAllBytes(path)) && profile.MercenariesSnapshot().Run.PendingTreasure == null
                && profile.MercenariesSnapshot().Run.FightId != null, "offer + combat win rolled back together");
            Reject(() => profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 1, treasure:Spec(99)), "foreign recipient rejected");
            profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 1, treasure:Spec());
            first = profile.MercenariesSnapshot().Run.PendingTreasure.OfferId;
            Check(profile.MercenariesSnapshot().Run.PendingTreasure.Choices.Count == 2, "two saved options");
            Reject(() => profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 1, treasure:Spec()), "duplicate settlement cannot reroll");
            Reject(() => profile.BeginMercenariesFight(map, 2), "pending treasure blocks next encounter");
            Reject(() => profile.SelectMercenariesTreasure(map, first, 2, 10, 1), "wrong recipient blocked");
            Reject(() => profile.SelectMercenariesTreasure(map, first, 1, 10, 5), "wrong rank blocked");
        }
        using (var profile = new LocalProfile(path))
        {
            Check(profile.MercenariesSnapshot().Run.PendingTreasure.OfferId == first, "reopen restores same offer identity");
            var copy = profile.MercenariesSnapshot(); copy.Run.PendingTreasure.Choices.Clear();
            Check(profile.MercenariesSnapshot().Run.PendingTreasure.Choices.Count == 2, "snapshot cannot mutate saved offer");
            byte[] savedOffer = File.ReadAllBytes(path);
            profile.CommitFailure = step => { if (step == "replace") throw new IOException("injected"); };
            try { Reject(() => profile.SelectMercenariesTreasure(map, first, 1, 10, 1), "failed selection commit must throw"); }
            finally { profile.CommitFailure = null; }
            Check(savedOffer.SequenceEqual(File.ReadAllBytes(path)) && profile.MercenariesSnapshot().Run.PendingTreasure.OfferId == first
                && profile.MercenariesSnapshot().Run.HeldTreasures.Count == 0, "failed selection rolled back");
            profile.SelectMercenariesTreasure(map, first, 1, 10, 1);
            Check(profile.MercenariesSnapshot().Run.HeldTreasures.Single().Treasure.Rank == 1, "chosen treasure stored");
            Reject(() => profile.SelectMercenariesTreasure(map, first, 1, 10, 1), "selection exactly once");
            var token = profile.BeginMercenariesFight(map, 2);
            profile.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 1, treasure:Spec());
            var offer = profile.MercenariesSnapshot().Run.PendingTreasure;
            Check(offer.OfferId != first && offer.Choices[0].TreasureId == 10 && offer.Choices[0].Rank == 3, "elite held treasure upgrade");
            Reject(() => profile.SkipMercenariesTreasure(map, first), "stale offer cannot skip newer offer");
            profile.SelectMercenariesTreasure(map, offer.OfferId, 1, 10, 3);
            Check(profile.MercenariesSnapshot().Run.HeldTreasures.Single().Treasure.Rank == 3, "upgrade persists");
            var third = profile.BeginMercenariesFight(map, 3);
            profile.ResolveMercenariesFight(third, MercenariesFightOutcome.Won, 1, treasure:Spec());
            string skip = profile.MercenariesSnapshot().Run.PendingTreasure.OfferId;
            profile.SkipMercenariesTreasure(map, skip);
            Check(profile.MercenariesSnapshot().Run.HeldTreasures.Single().Treasure.Rank == 3, "skip keeps held");
            Reject(() => profile.SkipMercenariesTreasure(map, skip), "skip exactly once");
            var boss = profile.BeginMercenariesFight(map, 4);
            Reject(() => profile.ResolveMercenariesFight(boss, MercenariesFightOutcome.Won, 1, treasure:Spec()), "boss must not create run treasure");
            profile.ResolveMercenariesFight(boss, MercenariesFightOutcome.Won, 1);
            string newMap = profile.StartMercenariesBounty(1, new[] { 1, 2 }, Map());
            Check(newMap != map && profile.MercenariesSnapshot().Run.HeldTreasures.Count == 0, "new bounty clears run-scoped treasures");
            var next = profile.BeginMercenariesFight(newMap, 1);
            profile.ResolveMercenariesFight(next, MercenariesFightOutcome.Won, 1, treasure:Spec());
            profile.RetireMercenariesBounty(newMap);
            Check(profile.MercenariesSnapshot().Run.PendingTreasure == null, "retirement clears pending treasure");
        }
        Console.WriteLine("PASS Mercenaries native treasure persistence: " + checks + " checks");
    }
}
