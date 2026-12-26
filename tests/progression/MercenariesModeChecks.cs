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
            xml.Append($"<unit id=\"{id}\"{header} role=\"Fighter\" tribe=\"Human\" collectible=\"{owned}\" starter=\"{owned}\" attack=\"1\" health=\"{(id <= 6 ? 50 : 5)}\" craftCost=\"0\"><ability ref=\"{id}\"/>");
            if (id == 1) xml.Append("<ability ref=\"100\"/>");
            if (id == 7) for (int lv = 1; lv <= 30; lv++) xml.Append($"<stats level=\"{lv}\" attack=\"1\" health=\"{lv+4}\"/>");
            xml.Append("</unit>");
            xml.Append($"<ability id=\"{id}\"{header} owner=\"{id}\" effect=\"{(id == 1 ? "multi-hit" : "damage")}\" school=\"Fire\" hits=\"{(id == 1 ? 2 : 1)}\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"1\" cooldown=\"0\" amount=\"{(id == 1 ? 5 : id <= 6 ? 10 : 1)}\" secondary=\"0\"/>");
            if (id == 7) xml.Append("<rank level=\"2\" cost=\"10\" speed=\"1\" cooldown=\"0\" amount=\"2\" secondary=\"0\"/>");
            xml.Append("</ability>");
        }
        xml.Append($"<unit id=\"9\"{header} role=\"Neutral\" tribe=\"Beast\" collectible=\"false\" starter=\"false\" attack=\"2\" health=\"3\" craftCost=\"0\"><ability ref=\"9\"/>");
        for (int lv = 1; lv <= 30; lv++) xml.Append($"<stats level=\"{lv}\" attack=\"2\" health=\"{lv+2}\"/>");
        xml.Append("</unit>");
        xml.Append($"<ability id=\"9\"{header} owner=\"9\" effect=\"damage\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"1\" cooldown=\"0\" amount=\"1\" secondary=\"0\"/></ability>");
        xml.Append($"<ability id=\"100\"{header} owner=\"1\" effect=\"summon\" summonUnit=\"9\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"0\" cooldown=\"0\" amount=\"0\" secondary=\"0\"/></ability>");
        xml.Append($"<passive id=\"1\"{header} effect=\"start-shield\" owner=\"8\"/>");
        xml.Append($"<passive id=\"2\"{header} effect=\"end-turn-heal-self\" owner=\"7\" amount=\"1\"/>");
        xml.Append($"<treasure id=\"1\"{header} effect=\"start-taunt\"/>");
        xml.Append($"<encounter id=\"1\"{header} boss=\"false\"><unit ref=\"7\"/></encounter>");
        xml.Append($"<encounter id=\"2\"{header} boss=\"false\"><unit ref=\"8\"/></encounter>");
        xml.Append($"<encounter id=\"3\"{header} boss=\"true\" level=\"4\" abilityRank=\"2\"><unit ref=\"8\"/><unit ref=\"7\"/><passive ref=\"1\"/><passive ref=\"2\"/></encounter>");
        xml.Append($"<bounty id=\"1\"{header} heroic=\"false\" combatRows=\"2\"><encounter ref=\"1\"/><encounter ref=\"2\"/><encounter ref=\"3\"/><treasure ref=\"1\"/></bounty>");
        xml.Append($"<encounter id=\"4\"{header} boss=\"false\" elite=\"true\"><unit ref=\"7\"/></encounter>");
        xml.Append($"<bounty id=\"2\"{header} heroic=\"true\" prerequisiteBounty=\"1\" level=\"5\" combatRows=\"3\"><encounter ref=\"1\"/><encounter ref=\"2\"/><encounter ref=\"3\"/><encounter ref=\"4\"/></bounty>");
        xml.Append($"<task id=\"1\"{header} owner=\"1\" effect=\"count-win\" quota=\"3\" coinReward=\"10\"/>");
        xml.Append($"<task id=\"2\"{header} owner=\"1\" effect=\"count-clear\" quota=\"1\" coinReward=\"15\" prerequisiteTask=\"1\" bounty=\"1\"/>");
        xml.Append($"<team id=\"1\"{header} rating=\"300\" tier=\"1\" preferredLevel=\"5\" archetype=\"test-squad\">");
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
        Check(admitted.BountyIds.Count == 2 && admitted.TeamIds.Count == 1, "test catalog admitted");
        using var profile = new LocalProfile(path);
        Reject(() => new MercenariesMode(profile, catalog, _ => true, levels));
        var mode = new MercenariesMode(profile, admitted, levels);
        mode.Bootstrap();
        profile.AcceptMercenaryTask(mode.Tasks, 1, 1);
        Reject(() => profile.AcceptMercenaryTask(mode.Tasks, 1, 2));
        int[] party = { 1, 2, 3, 4, 5, 6 };
        Check(profile.MercenariesSnapshot().Collection.Count == 6, "admitted starter bootstrap");
        Check(mode.BountyIds.SequenceEqual(new[] { 1 }), "prerequisite bounty not available yet");
        Reject(() => mode.StartBounty(2, party, 100, 3));
        string map = mode.StartBounty(1, party, 101, 99);
        Check(profile.MercenariesSnapshot().Run.Nodes.Count == 3, "manifest route length overrides caller");
        Check(profile.MercenariesSnapshot().Run.Nodes.All(n => n.EncounterId > 0), "persisted encounter IDs");
        var first = mode.BeginBounty(map, 1, 5);
        Check(first.Combat.Units.Any(u => u.Definition.Id == "1" && u.Definition.Tribe == CombatTribe.Human && u.Definition.Abilities[0].School == CombatSchool.Fire && u.Definition.Abilities[0].Effects[0].Hits == 2), "admitted tribe and school multi-hit reach combat");
        Reject(first.Settle);
        Play(first);
        Check(first.Combat.Result == CombatResult.PlayerWin, "first actual engine win");
        Reject(first.Settle);
        var offer = profile.MercenariesSnapshot().Run.PendingTreasure;
        Check(offer != null && offer.Choices.Count == 1, "atomic treasure offer");
        Reject(() => mode.BeginBounty(map, 2, 5));
        profile.SelectMercenariesTreasure(map, offer.OfferId, offer.MercenaryId, 1, 1);
        var second = mode.BeginBounty(map, 2, 5);
        var summoner = second.Combat.Units.First(u => u.Side == CombatSide.Player && u.Definition.Id == "1");
        var summonDef = summoner.Definition.Abilities[1].Effects.Single().Summon;
        Check(summonDef.IsSummon && summonDef.EffectiveLevel == 2 && summonDef.Health == 4 && summonDef.Attack == 2,
            "summon inherits level but resolves own reviewed stat curve");
        second.Combat.ConfirmNomination();
        Check(second.Combat.TryChooseAction(CombatSide.Player, summoner.RuntimeId, 1), "summon ability queues through native engine");
        Check(second.Combat.Units.Any(u => u.Definition.PermanentTaunt), "selected run treasure becomes actual combat effect");
        Play(second);
        Check(second.Combat.Units.Any(u => u.Definition.IsSummon && u.Definition.EffectiveLevel == 2), "summon appears in actual battle");
        var nextOffer = profile.MercenariesSnapshot().Run.PendingTreasure;
        if (nextOffer != null) profile.SkipMercenariesTreasure(map, nextOffer.OfferId);
        var boss = mode.BeginBounty(map, 3, 7);
        Check(boss.Combat.Units.Any(u => u.Side == CombatSide.Opponent && u.Definition.Id == "8" && u.Definition.StartsShielded), "owner-specific enemy passive becomes engine effect");
        Check(boss.Combat.Units.Any(u => u.Side == CombatSide.Opponent && u.Definition.Id == "7" && !u.Definition.StartsShielded && u.Definition.Passives.Count == 1), "second enemy receives only its own end-turn passive");
        Check(boss.Combat.Units.Any(u => u.Side == CombatSide.Opponent && u.Definition.Id == "7" && u.Definition.EffectiveLevel == 4 && u.Definition.Health == 8 && u.Definition.Abilities[0].Effects[0].Amount == 2), "reviewed encounter level and rank override reach actual stats");
        Play(boss);
        Check(boss.Combat.Result == CombatResult.PlayerWin && profile.MercenariesSnapshot().Clears.Single().Count == 1,
            "boss combat settled into native profile");
        Check(profile.MercenariesSnapshot().Collection.All(m => m.Experience == 150 && m.Coins == 35), "bounty reward flow");
        Check(mode.BountyIds.Contains(2), "prerequisite clear unlocks heroic bounty");
        Check(profile.MercenariesSnapshot().Collection.Single(m => m.Id == 1).Tasks.Single().Progress == 3, "actual combat events advance task");
        Check(profile.ClaimMercenaryTask(mode.Tasks, 1, 1) == 45, "task reward claim");
        profile.AcceptMercenaryTask(mode.Tasks, 1, 2);
        Check(profile.MercenariesSnapshot().Collection.Single(m => m.Id == 1).Tasks.Any(t => t.TaskId == 2 && t.Progress == 0), "claimed prerequisite unlocks next personal task");
        var pit = mode.BeginPit(party, 123);
        Check(profile.MercenariesSnapshot().FightingPit.Pending.OpponentRating == 300 && profile.MercenariesSnapshot().FightingPit.Pending.OpponentArchetype == "test-squad", "admitted Pit metadata drives opponent");
        Check(pit.Combat.Units.All(u => !u.Definition.PermanentTaunt), "treasure isolated from Fighting Pit");
        Play(pit);
        Check(profile.MercenariesSnapshot().FightingPit.History.Count == 1, "actual local AI result rated");
        Reject(pit.Settle);
        var conceded = mode.BeginPit(party, 124);
        conceded.Combat.Concede(CombatSide.Player); conceded.Settle();
        Check(profile.MercenariesSnapshot().FightingPit.Concedes == 1, "explicit engine concession recorded");
        var heroic = mode.StartBounty(2, party, 71, 2);
        Check(profile.MercenariesSnapshot().Run.Nodes.Any(n => n.Kind == MercenariesNodeKind.Elite), "reviewed elite layout reaches native route");
        profile.RetireMercenariesBounty(heroic);
        Check(MercenariesPveProgression.Rank(1) == 1 && MercenariesPveProgression.Rank(10) == 2 && MercenariesPveProgression.Rank(16) == 3 && MercenariesPveProgression.Rank(22) == 4 && MercenariesPveProgression.Rank(26) == 5, "original local enemy rank brackets");
        Console.WriteLine($"PASS Mercenaries integrated mode ({checks} checks)");
    }
}
