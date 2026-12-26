using System.Text;
using SoloStone.Mercenaries;
using SoloStone.Mercenaries.Content;
using SoloStone.Mercenaries.Bounty;

internal static class MercenariesModeChecks
{
    private static int checks;
    private static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); checks++; }
    private static void Reject(Action action)
    {
        try { action(); } catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
        { checks++; return; }
        throw new Exception("Expected mode rejection.");
    }
    private static MercenariesContentCatalog Catalog()
    {
        const string header = " origin=\"Synthetic\" fidelity=\"Implemented\" review=\"mode-test\"";
        var xml = new StringBuilder("<mercenaries schema=\"1\">");
        for (int id = 1; id <= 8; id++)
        {
            string owned = id <= 6 ? "true" : "false";
            xml.Append($"<unit id=\"{id}\"{header} role=\"Fighter\" collectible=\"{owned}\" starter=\"{owned}\" attack=\"1\" health=\"{(id <= 6 ? 50 : 5)}\" craftCost=\"0\"><ability ref=\"{id}\"/></unit>");
            xml.Append($"<ability id=\"{id}\"{header} owner=\"{id}\" effect=\"damage\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"1\" cooldown=\"0\" amount=\"{(id <= 6 ? 10 : 1)}\" secondary=\"0\"/></ability>");
        }
        xml.Append($"<passive id=\"1\"{header} effect=\"start-shield\"/>");
        xml.Append($"<treasure id=\"1\"{header} effect=\"start-taunt\"/>");
        xml.Append($"<encounter id=\"1\"{header} boss=\"false\"><unit ref=\"7\"/></encounter>");
        xml.Append($"<encounter id=\"2\"{header} boss=\"false\"><unit ref=\"8\"/></encounter>");
        xml.Append($"<encounter id=\"3\"{header} boss=\"true\"><unit ref=\"8\"/><passive ref=\"1\"/></encounter>");
        xml.Append($"<bounty id=\"1\"{header} heroic=\"false\"><encounter ref=\"1\"/><encounter ref=\"2\"/><encounter ref=\"3\"/><treasure ref=\"1\"/></bounty>");
        xml.Append($"<task id=\"1\"{header} owner=\"1\" effect=\"count-win\"/>");
        xml.Append($"<team id=\"1\"{header}>");
        for (int id = 1; id <= 6; id++) xml.Append($"<member unit=\"{id}\" equipment=\"0\"/>");
        xml.Append("</team></mercenaries>");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml.ToString()));
        return MercenariesContentCatalog.Read(stream);
    }
    private static void Play(MercenariesBattle battle)
    {
        var engine = battle.Combat;
        int loops = 0;
        while (engine.Result == CombatResult.Ongoing && loops++ < 1000)
        {
            if (engine.Phase == CombatPhase.Nomination) engine.ConfirmNomination();
            if (engine.Phase == CombatPhase.Preparation)
            {
                engine.ChooseAiActions(CombatSide.Player); engine.ChooseAiActions(CombatSide.Opponent);
                engine.ResolveTurn();
            }
        }
        Check(engine.Result != CombatResult.Ongoing, "headless battle must finish");
        battle.Settle();
    }
    internal static void Run(string root)
    {
        checks = 0;
        string path = Path.Combine(root, "mercenaries-mode.xml");
        var catalog = Catalog();
        var levels = new long[] { 0, 50, 100, 150, 500 };
        var admitted = MercenariesContentAdmission.EvaluateSyntheticForTests(catalog, _ => true, MercenariesMode.Supports);
        Check(admitted.BountyIds.Count == 1 && admitted.TeamIds.Count == 1, "test catalog admitted");
        using var profile = new LocalProfile(path);
        Reject(() => new MercenariesMode(profile, catalog, _ => true, levels));
        var task = new MercenaryPersonalTaskDefinition(1, new CampfireTask(1, CampfireObjective.CombatWin, 3, requiredPartyMember: 1), 10);
        var mode = new MercenariesMode(profile, admitted, levels, new[] { task });
        mode.Bootstrap();
        profile.AcceptMercenaryTask(mode.Tasks, 1, 1);
        int[] party = { 1, 2, 3, 4, 5, 6 };
        Check(profile.MercenariesSnapshot().Collection.Count == 6, "admitted starter bootstrap");
        string map = mode.StartBounty(1, party, 101, 2);
        Check(profile.MercenariesSnapshot().Run.Nodes.All(n => n.EncounterId > 0), "persisted encounter IDs");
        var first = mode.BeginBounty(map, 1, 5);
        Reject(first.Settle);
        Play(first);
        Check(first.Combat.Result == CombatResult.PlayerWin, "first actual engine win");
        Reject(first.Settle);
        var offer = profile.MercenariesSnapshot().Run.PendingTreasure;
        Check(offer != null && offer.Choices.Count == 1, "atomic treasure offer");
        Reject(() => mode.BeginBounty(map, 2, 5));
        profile.SelectMercenariesTreasure(map, offer.OfferId, offer.MercenaryId, 1, 1);
        var second = mode.BeginBounty(map, 2, 5);
        Check(second.Combat.Units.Any(u => u.Definition.PermanentTaunt), "selected run treasure becomes actual combat effect");
        Play(second);
        var nextOffer = profile.MercenariesSnapshot().Run.PendingTreasure;
        if (nextOffer != null) profile.SkipMercenariesTreasure(map, nextOffer.OfferId);
        var boss = mode.BeginBounty(map, 3, 7);
        Check(boss.Combat.Units.Any(u => u.Side == CombatSide.Opponent && u.Definition.StartsShielded), "enemy passive becomes engine effect");
        Play(boss);
        Check(boss.Combat.Result == CombatResult.PlayerWin && profile.MercenariesSnapshot().Clears.Single().Count == 1,
            "boss combat settled into native profile");
        Check(profile.MercenariesSnapshot().Collection.All(m => m.Experience == 150 && m.Coins == 35), "bounty reward flow");
        Check(profile.MercenariesSnapshot().Collection.Single(m => m.Id == 1).Tasks.Single().Progress == 3, "actual combat events advance task");
        Check(profile.ClaimMercenaryTask(mode.Tasks, 1, 1) == 45, "task reward claim");
        var pit = mode.BeginPit(party, 123);
        Check(pit.Combat.Units.All(u => !u.Definition.PermanentTaunt), "treasure isolated from Fighting Pit");
        Play(pit);
        Check(profile.MercenariesSnapshot().FightingPit.History.Count == 1, "actual local AI result rated");
        Reject(pit.Settle);
        var conceded = mode.BeginPit(party, 124);
        conceded.Combat.Concede(CombatSide.Player); conceded.Settle();
        Check(profile.MercenariesSnapshot().FightingPit.Concedes == 1, "explicit engine concession recorded");
        Console.WriteLine($"PASS Mercenaries integrated mode ({checks} checks)");
    }
}
