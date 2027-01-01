using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace TransportInvariants;
using Game = SabberStoneCore.Model.Game;

internal static class HeroPowerDamageUiProof
{
    private static void Check(bool value, string message) =>
        SelfChecks.Check(value, "hero-power damage UI " + message);

    internal static void Run()
    {
        var game = new Game(new GameConfig {
            RandomSeed = 37, StartPlayer = 1, SkipMulligan = true, History = true, Logging = false,
            FormatType = FormatType.FT_WILD, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
        });
        game.StartGame();
        var player = game.Player1;
        player.BaseMana = 10;
        player.UsedMana = 0;
        var captured = new List<PegasusGame.PowerHistory>();
        NativeSession session = null;
        var match = new NativeMatch((id, packet) =>
        {
            if (packet is PegasusGame.PowerHistory historyPacket) captured.Add(historyPacket);
            session.Receive(id, packet);
        });
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        session = new NativeSession(match);
        session.Flush();
        game.PowerHistory.Last.Clear();
        Check(session.Client.Entities[player.Id].Get(GameTag.CURRENT_HEROPOWER_DAMAGE_BONUS) == 0,
            "starts at zero on the player entity");

        var first = Generic.DrawCard(player, Cards.FromId("BAR_546"));
        var second = Generic.DrawCard(player, Cards.FromId("BAR_546"));
        session.Flush();
        game.PowerHistory.Last.Clear();
        session.PublishDecision(player);
        session.Process(PlayCardTask.Any(player, first));
        Check(player.Hero.HeroPowerDamage == 1, "Wildfire raises the engine HeroPowerDamage");
        Check(session.Client.Entities[player.Id].Get(GameTag.CURRENT_HEROPOWER_DAMAGE_BONUS) == 1,
            "Wildfire publishes the UI damage bonus on the player entity");
        Check(session.Client.Entities[player.Hero.Id].Get(GameTag.HEROPOWER_DAMAGE) == 1,
            "Wildfire still publishes the hero hint tag");
        game.PowerHistory.Last.Clear();
        session.PublishDecision(player);
        session.Process(PlayCardTask.Any(player, second));
        Check(session.Client.Entities[player.Id].Get(GameTag.CURRENT_HEROPOWER_DAMAGE_BONUS) == 2,
            "a second Wildfire increments the published UI damage bonus");
        Check(!Invariants.Compare(game, session.Client).Any(), "client state parity after Wildfire");

        // Rewind reset snapshots must stamp the frozen reset-boundary bonus onto ResetGame rather than live hero state,
        // and still emit a batch-end update if live hero-power damage changed later in the same batch.
        var resetAtTwo = PowerHistoryBuilder.ResetGame(game);
        var fullsAtTwo = game.IdEntityDic.Values.Select(entity => PowerHistoryBuilder.FullEntity(entity)).ToArray();
        player.Hero.HeroPowerDamage = 5;
        game.PowerHistory.Last.Clear();
        var resetBatch = new List<IPowerHistoryEntry> {
            PowerHistoryBuilder.BlockStart(BlockType.GAME_RESET, player.Id, "", -1, 0),
            resetAtTwo
        };
        resetBatch.AddRange(fullsAtTwo);
        resetBatch.Add(PowerHistoryBuilder.BlockEnd());
        int beforeReset = captured.Count;
        session.Invoke("SendHistory", resetBatch);
        var resetRows = captured.Skip(beforeReset).SelectMany(p => p.List).ToArray();
        var resetPlayer = resetRows.First(r => r.HasResetGame).ResetGame.CreateGame.Players
            .Single(p => p.Id == player.PlayerId).Entity;
        int resetBonus = resetPlayer.Tags.Single(t => t.Name == (int)GameTag.CURRENT_HEROPOWER_DAMAGE_BONUS).Value;
        Check(resetBonus == 2, $"ResetGame keeps the frozen bonus (2), not live post-batch state (got {resetBonus})");
        Check(session.Client.Entities[player.Id].Get(GameTag.CURRENT_HEROPOWER_DAMAGE_BONUS) == 5,
            "batch-end summary updates the player entity after ResetGame to the post-batch bonus");
        Check(!Invariants.Compare(game, session.Client, reset: true).Any(), "client state parity after ResetGame");
        Console.WriteLine("PASS hero-power damage UI: Wildfire publishes CURRENT_HEROPOWER_DAMAGE_BONUS, increments it, and preserves Rewind snapshot boundary");
    }
}
