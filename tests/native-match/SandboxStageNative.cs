using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

internal static partial class Program
{
    private static void SandboxStageNative()
    {
        using var fixture = new LikeMatchFixture(begin: true, PetFamilyWithNative(4));
        var packets = new Capture();
        var recorder = new DecisionKinds();
        var match = new NativeMatch(packets.Send, "mage", "showcase-demon-hunter-outcast", 7) {
            StartingPlayer = 1, SynchronousNpc = true, OpponentPetCard = PetFamilyWithNative(4), Recorder = recorder
        };
        match.Start();
        match.SendChoices(packets.Last<EntityChoices>(17).Id, new List<int>());
        var original = match.Game;
        int originalOptions = match.HumanOptionsId;
        int originalPackets = packets.Packets.Count;
        string pendingId = fixture.Profile.Pending.Id;
        byte[] pendingBytes = File.ReadAllBytes(fixture.Path);
        void Persist() => fixture.Profile.MarkSandboxStage(pendingId);

        foreach (var test in new[] {
            (Scenario: "humanCorpses=1", Message: "needs a Death Knight"),
            (Scenario: "humanSeat=second", Message: "Launch-only"),
            (Scenario: "npcPet=PET_4_3", Message: "Launch-only"),
            (Scenario: "missionId=2663", Message: "Launch-only"),
            (Scenario: "npcDeck=CS2_182", Message: "Launch-only"),
            (Scenario: "npcSkin=HERO_06", Message: "Launch-only"),
            (Scenario: "humanStartOfGame=JAIL_509", Message: "Launch-only") })
        {
            try
            {
                match.SandboxStage(DebugScenario.Parse(test.Scenario), Persist);
                throw new Exception("Sandbox accepted " + test.Scenario);
            }
            catch (InvalidOperationException failure) when (failure.Message.Contains(test.Message)) { }
            Check(ReferenceEquals(original, match.Game) && match.HumanOptionsId == originalOptions
                && packets.Packets.Count == originalPackets && match.DebugScenario == null
                && fixture.Profile.Pending.Id == pendingId && !fixture.Profile.Pending.DebugScenario
                && pendingBytes.SequenceEqual(File.ReadAllBytes(fixture.Path)),
                "rejection preserves live game, options, packets and save for " + test.Scenario);
        }

        const string stage = "humanMana=6\nhumanDeckTop=CS2_182\nhumanBoard=EX1_341\nhumanHeroDamage=7\nhumanHand=CS2_029";
        try
        {
            match.SandboxStage(DebugScenario.Parse(stage), () => throw new IOException("save failed"));
            throw new Exception("Sandbox ignored guard write failure");
        }
        catch (IOException failure) when (failure.Message == "save failed") { }
        Check(ReferenceEquals(original, match.Game) && match.HumanOptionsId == originalOptions
            && packets.Packets.Count == originalPackets && !fixture.Profile.Pending.DebugScenario,
            "failed guard write leaves the live game and pending match untouched");

        int[] Pets() => packets.HistorySnapshots().SelectMany(history => history.List)
            .Where(entry => entry.HasFullEntity && entry.FullEntity.Name?.StartsWith("PET_") == true)
            .Select(entry => entry.FullEntity.Entity).Distinct().OrderBy(id => id).ToArray();
        var pets = Pets();
        Check(pets.Length == 2, "both pet actors created");
        Check(match.ReceiveNativePetTreat(67) && !match.ReceiveNativePetTreat(67), "one starting treat before staging");
        int originalDeckCount = original.Player1.DeckZone.Count;

        (int Index, int Seed, string Action) StageAndTakeNpcDecision()
        {
            int cursor = packets.WirePackets.Count;
            string applied = match.SandboxStage(DebugScenario.Parse(stage), Persist);
            var game = match.Game;
            Check(applied.Contains("humanHand=CS2_029") && fixture.Profile.Pending.DebugScenario,
                "the persisted guard precedes installed staging");
            Check(game.Step == Step.MAIN_ACTION && game.Player1.DeckZone.Count == originalDeckCount + 1
                && game.Player1.HandZone.Count == 5 && game.Player1.HandZone.Any(card => card.Card.Id == "CS2_182"),
                "stage runs one first draw from the staged deck top");
            Check(game.HistoryFacts.Query.Events<TurnStartedFact>().Count() == 1 && game.Player1.BaseMana == 6
                && game.Player1.Hero.Damage == 4, "stage starts the first turn and triggers Lightwell once");
            var tags = packets.HistorySnapshots(cursor).SelectMany(history => history.List)
                .Where(entry => entry.HasFullEntity && pets.Contains(entry.FullEntity.Entity))
                .SelectMany(entry => entry.FullEntity.Tags).ToArray();
            Check(Pets().SequenceEqual(pets) && tags.Any(tag => tag.Name == NativeMatch.PetTreatsGeneratedTag && tag.Value == 1)
                && tags.Any(tag => tag.Name == NativeMatch.PetTreatsFedTag && tag.Value == 0), "restage preserves both pet IDs and resets both treat tags");
            Check(match.ReceiveNativePetTreat(67) && !match.ReceiveNativePetTreat(67), "a fresh treat can be fed after restaging");
            int index = recorder.Decisions.Count;
            SendEndTurn(match, packets);
            Check(recorder.Decisions.Count > index, "NPC produced a decision after staging");
            return recorder.Decisions[index];
        }
        var first = StageAndTakeNpcDecision();
        Check(first.Index == 1 && StageAndTakeNpcDecision() == first, "identical stages repeat the first NPC decision, index and seed");
        Console.WriteLine("PASS native sandbox stage: first turn, rejected stages, failed guard, repeated NPC decisions and stable pet actors");
    }
}
