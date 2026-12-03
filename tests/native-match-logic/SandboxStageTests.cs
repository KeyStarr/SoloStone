using System;
using System.IO;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineZone = SabberStoneCore.Enums.Zone;

// The in-match card sandbox (test-control `sandbox-stage`, NativeMatch.SandboxStage): the client-free half. The staged
// game is exactly what SandboxStage builds (SkipMulligan game, scenario applied at the pause point, MainBegin, the
// after-main-begin overrides), and SandboxStageBlock pins the RESET_GAME snapshot to the rewind-reset shape the client
// transport already converts (AppendRewindReset). The live half (client actors, options, FX) is the lab runner's job.
internal static class SandboxStageTests
{
    internal static void Run()
    {
        StagedGameAppliesAtThePausePoint();
        RestageIsIndependent();
        ResetBlockMatchesTheRewindShape();
        MarkingALiveMatchSurvivesRestart();
        Console.WriteLine("PASS sandbox stage: staged game, independent re-stages, rewind-shaped reset, durable progression guard");
    }

    // The SandboxStage sequence on a fresh engine game: StartGame with the mulligan skipped, the scenario applied where the
    // game pauses, MainBegin, then the after-main-begin overrides. What the scenario stages must be exactly what the game holds.
    private static SabberStoneCore.Model.Game StagedGame(string scenario, out string applied)
    {
        var game = new SabberStoneCore.Model.Game(new SabberStoneCore.Config.GameConfig { RandomSeed = 17, StartPlayer = 1,
            Shuffle = false, SkipMulligan = true, SkipCoin = false, History = true, Logging = false,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
        game.StartGame();
        var staged = DebugScenario.Parse(scenario);
        applied = staged.Apply(game);
        game.MainBegin();
        string raw = staged.ApplyAfterMainBegin(game);
        if (raw != null) applied += "; " + raw;
        return game;
    }

    private static void StagedGameAppliesAtThePausePoint()
    {
        var game = StagedGame("humanSeat=first\nhumanMana=6\nhumanHand=EX1_166\nhumanBoard=CS2_182,CS2_182\nnpcBoard=EX1_595",
            out string applied);
        Check(game.Player1.HandZone.Any(card => card.Card.Id == "EX1_166"), "the staged card is in the human hand");
        Check(game.Player1.BoardZone.Count(body => body.Card.Id == "CS2_182") == 2, "both staged bodies are on the human board");
        Check(game.Player2.BoardZone.Any(body => body.Card.Id == "EX1_595"), "the staged body is on the NPC board");
        Check(game.Player1.BaseMana == 6, "main begin brought the human to the staged mana: " + game.Player1.BaseMana);
        Check(game.Player1.MulliganState != Mulligan.INPUT && game.Player2.Choice == null && game.Player1.Choice == null,
            "no mulligan choice exists on the staged game");
        Check(applied.Contains("humanHand=EX1_166") && applied.Contains("npcBoard=EX1_595"), "outcome names what applied: " + applied);
        // A staged turn is playable through the ordinary option path: the human can play the staged card for its cost.
        var play = game.Player1.Options().FirstOrDefault(task =>
            task.PlayerTaskType == SabberStoneCore.Tasks.PlayerTasks.PlayerTaskType.PLAY_CARD && task.Source?.Card.Id == "EX1_166");
        Check(play != null, "the staged card is playable through the normal options");
        if (play != null) { game.Process(play); Check(!game.Player1.HandZone.Any(card => card.Card.Id == "EX1_166"), "the play went through"); }
    }

    // Two stages in a row on two fresh games (what SandboxStage does to one match): each parse is independent, nothing of the
    // first scenario leaks into the second game, and the same scenario text reproduces the same state.
    private static void RestageIsIndependent()
    {
        var first = StagedGame("humanSeat=first\nhumanMana=4\nhumanHand=CS2_029", out _);
        Check(first.Player1.HandZone.Any(card => card.Card.Id == "CS2_029") && first.Player1.BaseMana == 4, "first stage applied");
        var second = StagedGame("humanSeat=first\nhumanMana=9\nnpcHand=EX1_595,EX1_595", out string secondApplied);
        Check(!second.Player1.HandZone.Any(card => card.Card.Id == "CS2_029"), "the first stage's hand card is gone");
        Check(second.Player1.BaseMana == 9, "the second stage's mana is what it asked: " + second.Player1.BaseMana);
        Check(second.Player2.HandZone.Count(card => card.Card.Id == "EX1_595") == 2, "the NPC hand staged two cards");
        Check(secondApplied.Contains("npcHand=EX1_595,EX1_595"), "second outcome names the NPC hand");
        var repeat = StagedGame("humanSeat=first\nhumanMana=9\nnpcHand=EX1_595,EX1_595", out _);
        Check(repeat.Player1.BaseMana == second.Player1.BaseMana
            && repeat.Player2.HandZone.Count(card => card.Card.Id == "EX1_595") == second.Player2.HandZone.Count(card => card.Card.Id == "EX1_595"),
            "the same scenario text reproduces the same state");
    }

    // SandboxStageBlock.Build: one GAME_RESET block, the shape a rewind restore emits (RewindRules). The transport's
    // AppendRewindReset demands exactly this structure: block start, a SourceIsRewind reset payload, nothing but
    // FULL_ENTITY entries until the block end, and one complete snapshot of the game's registry.
    private static void ResetBlockMatchesTheRewindShape()
    {
        var game = StagedGame("humanSeat=first\nhumanMana=5\nhumanHand=EX1_166\nnpcBoard=EX1_595", out _);
        var block = SandboxStageBlock.Build(game);
        Check(block.Count >= 4, "the block has a start, payload, entities and an end");
        Check(block[0] is PowerHistoryBlockStart start && start.BlockType == BlockType.GAME_RESET, "opens with a GAME_RESET block start");
        var reset = block[1] as PowerHistoryResetGame;
        Check(reset != null && reset.SourceIsRewind, "the reset payload is a rewind-sourced reset (what AppendRewindReset requires)");
        Check(reset.CreateGame.Players.Length == 2 && reset.CreateGame.Game != null, "the reset carries the game and both players");
        Check(block[block.Count - 1] is PowerHistoryBlockEnd, "closes with a block end");
        var fulls = block.Skip(2).Take(block.Count - 3).Cast<PowerHistoryFullEntity>().ToList();
        Check(fulls.Count == block.Count - 3, "nothing but FULL_ENTITY entries between payload and end");
        Check(fulls.Select(full => full.Entity.Id).SequenceEqual(game.IdEntityDic.Values.Select(entity => entity.Id).OrderBy(id => id)),
            "one FULL_ENTITY per registry entity, ascending: " + fulls.Count + " of " + game.IdEntityDic.Count);
        foreach (var full in fulls)
        {
            var tags = full.Entity.Tags;
            Check(tags.TryGetValue(GameTag.ZONE, out int zone) && zone != (int)EngineZone.INVALID, "entity " + full.Entity.Id + " carries a zone");
        }
        Check(fulls.Any(full => full.Entity.Name == "EX1_166"), "the staged hand card is named in the snapshot");
        Check(fulls.Any(full => full.Entity.Name == "EX1_595"), "the staged NPC body is named in the snapshot");
        Check(fulls.All(full => game.IdEntityDic.ContainsKey(full.Entity.Id)), "no entity outside the registry");
    }

    private static void MarkingALiveMatchSurvivesRestart()
    {
        string directory = Path.Combine(Path.GetTempPath(), "solostone-sandbox-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "profile.xml");
            using (var profile = new LocalProfile(path))
            {
                var match = profile.BeginLaunch("mage", "warrior", 11, _ => { });
                profile.MarkStarted(match.Id);
                Check(!profile.Pending.DebugScenario, "ordinary match starts without the debug guard");
                profile.MarkSandboxStage(match.Id);
                Check(profile.Pending.DebugScenario, "staging marks the actual pending record");
            }
            using (var profile = new LocalProfile(path))
            {
                Check(profile.Pending?.DebugScenario == true, "staging flag survives reloading");
                profile.RecoverInterrupted();
                Check(profile.Pending == null && profile.History.Count == 0, "an interrupted sandbox match books no loss");
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("TEST: " + message);
    }
}
