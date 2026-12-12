using System.Text.Json;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

// Diagnostic only. Hold the inexpensive fallback pilot fixed on both sides.
internal static class ArenaPairs
{
    private record Entry(string Id, CardClass Hero, Card[] Cards);

    private static Entry[] Read(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("decks").EnumerateArray().Select(d => new Entry(
            d.GetProperty("id").GetString(), Enum.Parse<CardClass>(d.GetProperty("class").GetString()),
            d.GetProperty("cards").EnumerateArray().SelectMany(c => Enumerable.Repeat(
                Cards.FromId(c.GetProperty("id").GetString()), c.GetProperty("count").GetInt32())).ToArray())).ToArray();
    }

    internal static void Run(string candidate, string reference, string file, int pairs)
    {
        var a = Read(candidate);
        var b = Read(reference);
        using var output = new StreamWriter(file) { AutoFlush = true };
        output.WriteLine("pair,deck,reference,first,result,turn");
        int failed = 0;
        for (int i = 0; i < pairs; i++)
        {
            var left = a[i % a.Length];
            var right = b[(i * 73 + 31 + i / a.Length) % b.Length];
            foreach (bool first in new[] { true, false })
            {
                var one = first ? left : right;
                var two = first ? right : left;
                int turn = 0;
                string result;
                try
                {
                    var game = new Game(new GameConfig {
                        Player1HeroClass = one.Hero, Player2HeroClass = two.Hero,
                        Player1Deck = one.Cards.ToList(), Player2Deck = two.Cards.ToList(),
                        StartPlayer = 1, Shuffle = true, SkipMulligan = true, RandomSeed = 7139 + i,
                        History = true, Logging = false });
                    game.StartGame();
                    for (int step = 0; step < 1000 && game.State != State.COMPLETE; step++)
                    {
                        turn = game.Turn;
                        if (game.Player1.Choice != null || game.Player2.Choice != null || game.Resolution.HasSuspendedEffect)
                        {
                            var pending = game.GetPendingDecisions().First();
                            var ids = pending.Options.Take(pending.MinSelections).Select(o => o.OptionId);
                            if (!game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, ids), out var error))
                                throw new InvalidOperationException("Rejected choice " + error);
                            continue;
                        }
                        var action = LocalBot.Choose(game.CurrentPlayer.Options());
                        if (!game.Process(action))
                            throw new InvalidOperationException("Rejected " + action.PlayerTaskType);
                    }
                    result = game.State == State.COMPLETE ? (first ? game.Player1 : game.Player2).PlayState.ToString() : "LIMIT";
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"pair {i} first={first} {ex}");
                    result = "ERROR";
                }
                if (result == "LIMIT" || result == "ERROR") failed++;
                output.WriteLine($"{i},{left.Id},{right.Id},{first},{result},{turn}");
            }
        }
        if (failed > 0) throw new InvalidOperationException($"{failed} incomplete games");
    }
}
