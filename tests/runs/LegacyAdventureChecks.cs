using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineCard = SabberStoneCore.Model.Card;
using EngineCards = SabberStoneCore.Model.Cards;
using EngineGame = SabberStoneCore.Model.Game;

// The classic adventures (data/legacy, plugin/LegacyAdventure.cs): every file parses, every card in it exists and is implemented,
// and every fight plays to its end with random legal moves, whatever the two sides do.
internal static class LegacyAdventureChecks
{
    private const int Seeds = 4, TurnLimit = 90, StepLimit = 6000;

    internal static void Run(Action<bool, string> check)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "data", "legacy");
        var files = Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        // SOLOSTONE_LEGACY_ONLY=<adventure id> keeps to one adventure while its cards are being written.
        string only = Environment.GetEnvironmentVariable("SOLOSTONE_LEGACY_ONLY");
        if (!string.IsNullOrEmpty(only)) files = files.Where(f => Path.GetFileName(f).StartsWith(only + "-", StringComparison.Ordinal)).ToArray();
        check(files.Length > 0, "legacy: adventure files are present");
        var scenarios = new HashSet<int>();
        int fights = 0, ended = 0;
        foreach (string file in files)
        {
            var adventure = LegacyAdventure.Parse(File.ReadAllText(file));
            check("SoloStone.Legacy." + Path.GetFileName(file) == adventure.ResourceName, "legacy: " + Path.GetFileName(file) + " is named after its id and version");
            foreach (var fight in adventure.Fights)
            {
                string label = adventure.Id + " " + fight.Boss + " " + fight.Mode;
                check(scenarios.Add(fight.Scenario), "legacy: " + label + " has a mission of its own");
                check(EngineCards.FromId(fight.Hero).Type == CardType.HERO, "legacy: " + label + " boss is a hero");
                foreach (string id in fight.Deck.Concat(fight.PlayerDeck ?? new string[0]).Concat(fight.NpcBoard ?? new string[0]).Concat(fight.PlayerBoard ?? new string[0])
                    .Concat(fight.PlayerHand ?? new string[0]).Concat(new[] { fight.NpcWeapon, fight.NpcHeroPower }.Where(id => id != null)).Distinct())
                    check(EngineCards.FromId(id)?.Implemented == true, "legacy: " + label + " card " + id + " is implemented");
                // A boss shares its name with a minion (Silverware Golem), and its hero card must not slip into a deck.
                foreach (string id in fight.Deck.Concat(fight.PlayerDeck ?? new string[0]).Concat(fight.PlayerHand ?? new string[0]).Distinct())
                    check(new[] { CardType.MINION, CardType.SPELL, CardType.WEAPON }.Contains(EngineCards.FromId(id).Type), "legacy: " + label + " card " + id + " can be in a deck");
                foreach (string id in (fight.NpcBoard ?? new string[0]).Concat(fight.PlayerBoard ?? new string[0]).Distinct())
                    check(EngineCards.FromId(id).Type == CardType.MINION, "legacy: " + label + " card " + id + " can be on a board");
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    fights++;
                    try { if (PlayOut(fight, seed * 7919 + fight.Scenario)) ended++; }
                    catch (Exception error) { throw new InvalidOperationException("FAIL: legacy: " + label + " seed " + seed + ": " + error, error); }
                }
            }
        }
        check(ended == fights, "legacy: every random match reaches an end (" + ended + "/" + fights + ")");
        Console.WriteLine("legacy adventures: " + files.Length + " files, " + scenarios.Count + " fights, " + ended + "/" + fights + " random matches played out");
    }

    private static CardClass ClassOf(EngineCard hero) => hero.Class == CardClass.INVALID ? CardClass.NEUTRAL : hero.Class;

    private static bool PlayOut(LegacyFight fight, int seed)
    {
        EngineCard hero = EngineCards.FromId(fight.PlayerHero ?? "HERO_08"), boss = EngineCards.FromId(fight.Hero);
        var deck = fight.PlayerDeck ?? Enumerable.Repeat(new[] { "CS2_182", "CS2_029", "EX1_096", "CS2_189", "CS2_168", "CS2_025" }, 5).SelectMany(x => x).ToArray();
        var game = new EngineGame(new GameConfig {
            Player1HeroCard = hero, Player1HeroClass = ClassOf(hero), Player1Deck = deck.Select(EngineCards.FromId).ToList(),
            Player2HeroCard = boss, Player2HeroClass = ClassOf(boss), Player2Deck = fight.Deck.Select(EngineCards.FromId).ToList(),
            Player1StartingBoard = fight.PlayerBoard, Player2StartingBoard = fight.NpcBoard,
            Player2StartingWeapon = fight.NpcWeapon, Player2StartingMana = Math.Max(0, fight.NpcMana - 1), Player2HeroPower = fight.NpcHeroPower == null ? null : EngineCards.FromId(fight.NpcHeroPower),
            FormatType = FormatType.FT_WILD, StartPlayer = fight.FirstPlayer != 0 ? fight.FirstPlayer : 1 + seed % 2, ForceFirstPlayer = fight.FirstPlayer != 0, Shuffle = true, RandomSeed = seed, FillDecks = false,
            SkipMulligan = true, History = true, Logging = false });
        game.StartGame();
        var random = new Random(seed);
        int refused = 0;
        for (int step = 0; step < StepLimit && game.State != State.COMPLETE && game.Turn < TurnLimit; step++)
        {
            var decision = game.GetPendingDecisions().FirstOrDefault(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
            if (decision != null)
            {
                var pick = decision.Options.OrderBy(o => random.Next()).Take(Math.Max(1, decision.MinSelections)).Select(o => o.OptionId).ToArray();
                if (!game.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(decision.Id, decision.ControllerId, pick), out string why))
                    throw new InvalidOperationException("choice refused: " + why);
                continue;
            }
            var options = game.CurrentPlayer.Options();
            if (options.Count == 0) throw new InvalidOperationException("nobody can move on turn " + game.Turn);
            // End the turn a little less often than chance would, so boards and hands fill up.
            var moves = options.Where(o => o.PlayerTaskType != PlayerTaskType.END_TURN).ToList();
            var move = moves.Count > 0 && random.NextDouble() < .9 ? moves[random.Next(moves.Count)] : options[random.Next(options.Count)];
            if (!game.Process(move) && ++refused > 50) throw new InvalidOperationException("the engine keeps refusing its own options: " + move);
        }
        return game.State == State.COMPLETE;
    }
}
