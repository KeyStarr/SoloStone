using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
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
        NativeSession session = null;
        var match = new NativeMatch((id, packet) => session.Receive(id, packet));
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
        Console.WriteLine("PASS hero-power damage UI: Wildfire publishes CURRENT_HEROPOWER_DAMAGE_BONUS on the player entity and increments it");
    }
}
