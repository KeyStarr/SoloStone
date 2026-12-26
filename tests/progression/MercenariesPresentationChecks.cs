using System;
using System.IO;
using System.Linq;
using System.Text;
using SoloStone.Mercenaries;
using SoloStone.Mercenaries.Content;
using SoloStone.Mercenaries.Presentation;

internal static class MercenariesPresentationChecks
{
    private static int checks;
    private static void Check(bool result, string message)
    { if (!result) throw new Exception(message); checks++; }
    private static void Reject(Action action)
    {
        try { action(); } catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is FormatException)
        { checks++; return; }
        throw new Exception("Expected presentation rejection.");
    }

    // These are invented fixture identities only. No historical catalog or
    // externally trusted digest is included in the release.
    private static string Fixture(string origin)
    {
        string h = " origin=\"" + origin + "\" fidelity=\"Implemented\" review=\"test-only\"";
        var xml = new StringBuilder("<mercenaries schema=\"1\">");
        for (int i = 1; i <= 8; ++i)
        {
            string owned = i <= 6 ? "true" : "false";
            xml.Append($"<unit id=\"{i}\"{h} role=\"Fighter\" collectible=\"{owned}\" starter=\"{owned}\" attack=\"1\" health=\"{(i <= 6 ? 40 : 3)}\" craftCost=\"0\"><ability ref=\"{i}\"/></unit>");
            xml.Append($"<ability id=\"{i}\"{h} owner=\"{i}\" effect=\"damage\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"1\" cooldown=\"0\" amount=\"{(i <= 6 ? 8 : 1)}\" secondary=\"0\"/></ability>");
        }
        xml.Append($"<treasure id=\"1\"{h} effect=\"start-taunt\"/>");
        xml.Append($"<encounter id=\"1\"{h} boss=\"false\"><unit ref=\"7\"/></encounter>");
        xml.Append($"<encounter id=\"2\"{h} boss=\"false\"><unit ref=\"8\"/></encounter>");
        xml.Append($"<encounter id=\"3\"{h} boss=\"true\"><unit ref=\"8\"/></encounter>");
        xml.Append($"<bounty id=\"1\"{h} heroic=\"false\"><encounter ref=\"1\"/><encounter ref=\"2\"/><encounter ref=\"3\"/><treasure ref=\"1\"/></bounty>");
        xml.Append($"<task id=\"1\"{h} owner=\"1\" effect=\"count-win\"/>");
        xml.Append($"<team id=\"1\"{h}>");
        for (int i = 1; i <= 6; ++i) xml.Append($"<member unit=\"{i}\" equipment=\"0\"/>");
        return xml.Append("</team></mercenaries>").ToString();
    }

    private static byte[] TestOnlyReviewLedger(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var catalog = MercenariesContentCatalog.Read(stream);
        var ledger = new StringBuilder("<mercenariesReview schema=\"1\">");
        foreach (var row in catalog.Rows)
            ledger.Append($"<row kind=\"{row.Kind}\" id=\"{row.Id}\" digest=\"{MercenariesProvenanceLedger.Fingerprint(row)}\" evidence=\"test-fixture-only\"/>");
        return Encoding.UTF8.GetBytes(ledger.Append("</mercenariesReview>").ToString());
    }

    private static MercenariesRuntimeContent Load(string xml, byte[] ledger, string pin)
    {
        using var manifest = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using var reviewed = new MemoryStream(ledger);
        return MercenariesRuntimeContent.Load(true, manifest, reviewed, pin,
            "0,50,100,150,500", 2, 50, 100, "1,1,0,0,0,10,count-win", 2, 5, 4);
    }

    private static void QueueAttack(MercenariesPresentation presentation)
    {
        var actor = presentation.Units.First(u => u.Side == CombatSide.Player && u.Zone == CombatZone.Active);
        var enemy = presentation.Targets(actor.RuntimeId, 0).First();
        Check(!presentation.QueueAbility(enemy, 0, actor.RuntimeId), "Opponent cannot be manually controlled");
        Check(presentation.QueueAbility(actor.RuntimeId, 0, enemy), "Manual player target accepted");
        Check(presentation.Queued(actor.RuntimeId).Length > 0, "UI reflects queued choice");
        Check(presentation.ResolveTurn(), "Actual engine resolves manual choice");
    }

    internal static void Run(string root)
    {
        checks = 0;
        string xml = Fixture("Original");
        byte[] ledger = TestOnlyReviewLedger(xml);
        string pin = MercenariesProvenanceLedger.Hash(ledger);
        Check(MercenariesRuntimeContent.Load(false, null, null, null, "", 0, 0, 0, "") == null, "Disabled mode requires no input");
        Reject(() => Load(xml, ledger, new string('0', 64)));
        string synthetic = Fixture("Synthetic");
        var syntheticLedger = TestOnlyReviewLedger(synthetic);
        Reject(() => Load(synthetic, syntheticLedger, MercenariesProvenanceLedger.Hash(syntheticLedger)));
        // Mutating all starter flags changes reviewed row semantics; pin alone
        // does not make those modified rows eligible.
        Reject(() => Load(xml.Replace("starter=\"true\"", "starter=\"false\""), ledger, pin));
        var content = Load(xml, ledger, pin);
        string path = Path.Combine(root, "mercenaries-presentation-profile.xml");
        string nextPath = Path.Combine(root, "mercenaries-presentation-other.xml");
        using var profile = new LocalProfile(path);
        using var other = new LocalProfile(nextPath);
        LocalProfile selected = profile;
        Check(content.IsReady(profile), "Only reviewed fixture exposes mode");
        Check(profile.MercenariesSnapshot() == null, "Readiness does not mutate save");
        var ui = content.Open(profile, () => selected);
        Check(ui.State.Collection.Count == 6 && ui.Party.Count == 6, "Explicit open creates starter profile");
        Reject(() => ui.AddPartyMember(8));
        ui.RemovePartyMember(6);
        Reject(() => ui.AddPartyMember(8));
        ui.AddPartyMember(6);
        ui.MovePartyMember(6, -1);
        Check(Array.IndexOf(ui.Party.ToArray(), 6) == 4, "Party order editable");
        var team = ui.SaveTeam(null, "Fixture party");
        ui.RemovePartyMember(6);
        ui.LoadTeam(team.Id);
        Check(ui.Party.SequenceEqual(team.Party), "Save and reload party");
        ui.AcceptTask(1, 1);
        string training = ui.StartTraining(1, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks);
        Check(ui.CollectTraining(1, training, new DateTime(2025, 1, 1, 1, 0, 0, DateTimeKind.Utc).Ticks) == 50,
            "Training session collects through transaction");
        ui.RefreshDaily(new DateTime(2025, 1, 1));
        Check(ui.State.Daily != null, "Daily visitors persisted");
        var daily = ui.State.Daily.Quests.First();
        ui.AcceptDaily(daily.QuestId);
        Check(ui.State.Daily.Quests.First(q => q.QuestId == daily.QuestId).Status == MercenariesDailyQuestStatus.Accepted, "Daily accepted");
        string map = ui.StartBounty(1, 100, 2);
        ui.StartEncounter(map, 1, 10);
        Reject(() => ui.FinishBattle());
        Reject(() => ui.Craft(1));
        Check(!ui.Deploy(ui.Units.First(u => u.Side == CombatSide.Opponent).RuntimeId), "Cannot deploy opponent");
        int player = ui.Units.First(u => u.Side == CombatSide.Player).RuntimeId;
        Check(ui.Deploy(player), "Manual deploy works");
        Check(ui.ConfirmDeployment(), "Deployment confirmed");
        QueueAttack(ui);
        Check(ui.Result == CombatResult.PlayerWin, "Result from engine, not UI");
        Check(ui.FinishBattle() == CombatResult.PlayerWin, "Completed battle settles");
        Reject(() => ui.FinishBattle());
        Check(ui.State.Run.Nodes.First(n => n.Id == 1).State == MercenariesNodeState.Completed, "Bounty progresses only after committed result");
        Check(ui.State.Collection.Single(m => m.Id == 1).Tasks.Single(t => t.TaskId == 1).Progress > 0, "Task observes real battle");
        ui.ClaimTask(1, 1);
        var offer = ui.State.Run.PendingTreasure;
        var choice = offer.Choices.First();
        ui.ChooseTreasure(map, offer.OfferId, offer.MercenaryId, choice.TreasureId, choice.Rank);
        Reject(() => ui.ChooseTreasure(map, offer.OfferId, offer.MercenaryId, choice.TreasureId, choice.Rank));
        ui.StartEncounter(map, 2, 11);
        var before = ui.State.Collection.Sum(m => m.Coins);
        ui.Close(); // exact ongoing battle interrupted, not a loss or a reward
        Check(profile.MercenariesSnapshot().Run.FightId == null && profile.MercenariesSnapshot().Run.Active, "Close clears only ongoing encounter token");
        Check(profile.MercenariesSnapshot().Collection.Sum(m => m.Coins) == before, "Interrupted encounter does not grant rewards");
        Reject(() => ui.StartEncounter(map, 2, 12));
        ui = content.Open(profile, () => selected);
        ui.StartEncounter(map, 2, 12);
        ui.ConfirmDeployment();
        QueueAttack(ui);
        ui.FinishBattle();
        var secondOffer = ui.State.Run.PendingTreasure;
        if (secondOffer != null) ui.SkipTreasure(map, secondOffer.OfferId);
        ui.StartEncounter(map, 3, 13);
        ui.ConfirmDeployment();
        QueueAttack(ui);
        ui.FinishBattle();
        Check(ui.State.Clears.Single(c => c.BountyId == 1).Count == 1, "Full bounty from presentation");
        ui.StartFightingPit(38);
        ui.Concede();
        Check(ui.FinishBattle() == CombatResult.OpponentWin && ui.State.FightingPit.Concedes == 1, "Explicit concede recorded");
        ui.StartFightingPit(39);
        ui.Close();
        Check(profile.MercenariesSnapshot().FightingPit.Pending == null && profile.MercenariesSnapshot().FightingPit.History.Count == 1,
            "Interrupted pit battle is not rated");
        ui = content.Open(profile, () => selected);
        ui.StartFightingPit(40);
        selected = other;
        Reject(() => ui.Concede());
        ui.Close();
        Check(other.MercenariesSnapshot() == null, "Stale UI cannot mutate newly selected profile");
        profile.RecoverInterrupted();
        Check(profile.MercenariesSnapshot().FightingPit.Pending == null, "Existing startup recovery handles an abandoned former profile");
        Console.WriteLine("PASS Mercenaries presentation (" + checks + " checks)");
    }
}
