using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using SoloStoneMods.Duels.Core;
using UnityEngine;

// Compile separately against the built plugin. Run outside the Unity client with tests/RunMono.cs.
internal static class BlackEmpireLobbyTests
{
    private static readonly Assembly Plugin = typeof(DuelsRunState).Assembly;
    private static readonly Type Lobby = Plugin.GetType("SoloStoneMods.Duels.Plugin.BlackEmpireLobby", true);
    private static readonly MethodInfo ActionFor = Lobby.GetMethod("ActionFor", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly MethodInfo CreateModel = Lobby.GetMethod("CreateModel", BindingFlags.NonPublic | BindingFlags.Static);

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void ActionIs(DuelsRunState run, string expected)
    {
        var actual = ActionFor.Invoke(null, new object[] { run }).ToString();
        Require(actual == expected, "Phase " + (run == null ? "(empty)" : run.Phase) + " selected " + actual);
    }

    private static void CheckActions()
    {
        ActionIs(null, "Start");
        foreach (var phase in new[] { RunPhase.HeroSelect, RunPhase.PowerSelect, RunPhase.TreasureSelect,
            RunPhase.DeckBuild, RunPhase.Ready, RunPhase.Reward })
            ActionIs(new DuelsRunState { Phase = phase }, "Continue");

        ActionIs(new DuelsRunState { Phase = RunPhase.Complete, Wins = 12, EndKind = RunEndKind.MaxWins }, "Results");
        ActionIs(new DuelsRunState { Phase = RunPhase.Complete, Losses = 3, EndKind = RunEndKind.MaxLosses }, "Results");
        ActionIs(new DuelsRunState { Phase = RunPhase.Abandoned, EndKind = RunEndKind.Retired }, "Results");
        ActionIs(new DuelsRunState { Phase = RunPhase.InMatch }, "Unavailable");
        ActionIs(new DuelsRunState { Phase = "Unknown" }, "Unavailable");
    }

    private static void CheckSave(string path)
    {
        var store = new SaveStore(path);
        var run = new DuelsRunState { RunId = "existing", Phase = RunPhase.HeroSelect, Seed = 12345 };
        store.Save(run);
        ActionIs(store.Load(null), "Continue");
        run.Phase = RunPhase.Reward;
        run.Wins = 6;
        run.Losses = 2;
        run.Deck.AddRange(new[] { "CARD_1", "CARD_2" });
        run.PassiveTreasures.Add("PASSIVE_1");
        run.ActiveTreasures.Add("ACTIVE_1");
        run.NextOpponent = new OpponentSetup { VirtualPlayerId = "opponent-7" };
        run.PendingOffers.Add(new RewardOffer { Kind = "Passive", Seed = 42 });
        store.Save(run);
        var before = File.ReadAllBytes(store.CurrentPath);
        for (int i = 0; i < 5; i++)
        {
            var saved = store.Load(null);
            ActionIs(saved, "Continue");
            Require(saved.RunId == run.RunId && saved.Seed == run.Seed && saved.Wins == 6 && saved.Losses == 2,
                "Run identity or record changed on reopen");
            Require(saved.Deck.SequenceEqual(run.Deck) && saved.PassiveTreasures.SequenceEqual(run.PassiveTreasures)
                && saved.ActiveTreasures.SequenceEqual(run.ActiveTreasures) && saved.NextOpponent.VirtualPlayerId == "opponent-7"
                && saved.PendingOffers.Single().Seed == 42, "Saved decks, treasures, opponents or rewards changed");
        }
        Require(before.SequenceEqual(File.ReadAllBytes(store.CurrentPath)), "Lobby routing rewrote the save");
    }

    private static T Get<T>(object model, string name)
    {
        return (T)model.GetType().GetProperty(name).GetValue(model, null);
    }

    private static void CheckModel()
    {
        var empty = CreateModel.Invoke(null, new object[] { null, 3 });
        Require(!Get<bool>(empty, "HasSession") && !Get<bool>(empty, "IsSessionActive") && Get<int>(empty, "HighWatermark") == 3,
            "A new run should show its local best without creating a session");
        var run = new DuelsRunState { Phase = RunPhase.Reward, Wins = 5, Losses = 2 };
        var active = CreateModel.Invoke(null, new object[] { run, 3 });
        Require(Get<bool>(active, "HasSession") && Get<bool>(active, "IsSessionActive")
            && Get<bool>(active, "IsFreeUnlocked") && !Get<bool>(active, "IsPaidEntry") && !Get<bool>(active, "IsPaidUnlocked"),
            "The offline lobby must expose the Casual session only");
        Require(Get<int>(active, "Wins") == 5 && Get<int>(active, "Losses") == 2 && Get<int>(active, "HighWatermark") == 5,
            "The active record must reflect the saved run");
        run.Phase = RunPhase.Complete;
        run.Wins = 12;
        var finished = CreateModel.Invoke(null, new object[] { run, 7 });
        Require(!Get<bool>(finished, "IsSessionActive") && Get<int>(finished, "HighWatermark") == 12,
            "A finished run should show its record without reporting an active session");
    }

    private static void CheckScene()
    {
        var host = Plugin.GetType("SoloStoneMods.Duels.Plugin.BlackEmpireLobbyScene", true);
        Require(host.IsSubclassOf(typeof(PegasusScene)), "Lobby must be registered as a Hearthstone scene");
        Require(host.GetMethod("OnGUI", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) == null,
            "The native Duels scene must not depend on an IMGUI render method");
        var mode = (SceneMgr.Mode)Lobby.GetField("Mode", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var manager = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(SceneMgr));
        var getName = typeof(SceneMgr).GetMethod("GetSceneNameFromMode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        Require(mode == SceneMgr.Mode.PVP_DUNGEON_RUN && getName != null && (string)getName.Invoke(manager, new object[] { mode }) == "PvPDungeonRun",
            "The entry must target the original Unity scene");
    }

    private static void CheckArtwork()
    {
        var artwork = Plugin.GetType("SoloStoneMods.Duels.Plugin.BlackEmpireArtwork", true);
        var print = artwork.GetMethod("Print", BindingFlags.NonPublic | BindingFlags.Static);
        var slice = (RectInt)artwork.GetField("EmpireSlice", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        Require(slice.width > 354 && Math.Abs(slice.height / (float)slice.width - 1.43f) < 0.02f,
            "The new crop must show more of the scene and retain its aspect ratio");
        const int size = 512, sourceWidth = 16, sourceHeight = 56;
        var stock = new Color32(21, 76, 114, 195);
        var paper = Enumerable.Repeat(stock, size * size).ToArray();
        var art = new Color32[sourceWidth * sourceHeight];
        for (int y = 0; y < sourceHeight; y++)
            for (int x = 0; x < sourceWidth; x++)
                art[y * sourceWidth + x] = new Color32((byte)(x * 16), 200, (byte)(y * 4),
                    (byte)(x < 2 || x >= sourceWidth - 2 ? 0 : 255));

        print.Invoke(null, new object[] { paper, size, size, art, sourceWidth, sourceHeight });
        Func<int, int, Color32> point = (x, y) => paper[(size - 1 - y) * size + x];
        Require(point(21, 60).Equals(stock) && point(400, 410).Equals(stock) && point(468, 180).Equals(stock),
            "The frame and lower paper must remain intact");
        var center = point(250, 178);
        Require(center.g >= 185 && paper.All(pixel => pixel.a == stock.a),
            "The opening must contain the new artwork and preserve the entire paper's alpha");
        Require(point(245, 120).r < point(245, 260).r && point(115, 190).b < point(370, 190).b,
            "The atlas crop must be sampled clockwise with the correct horizontal direction");
        foreach (var edge in new[] { point(250, 67), point(250, 326), point(55, 192), point(446, 218) })
            Require(edge.g > stock.g && edge.g < center.g, "Each edge must blend into the paper without a hard transition");
        Require(point(250, 78).g > stock.g + 25 && point(250, 317).g > stock.g + 25,
            "Transparent atlas margins must not expose the previous illustration");
    }

    public static int Main(string[] args)
    {
        Console.WriteLine("Testing " + Plugin.Location);
        CheckActions();
        Console.WriteLine("PASS: Start, Continue, Results, and unavailable match states");
        CheckSave(args[args.Length - 1]);
        Console.WriteLine("PASS: repeated opens and reloaded runs preserve progress and pending rewards");
        CheckModel();
        Console.WriteLine("PASS: the native widget receives Casual-only run and history data");
        CheckScene();
        Console.WriteLine("PASS: scene registration targets the client's PvPDungeonRun mode");
        CheckArtwork();
        Console.WriteLine("PASS: wider Black Empire crop follows the native paper contour, preserves alpha and covers atlas margins");
        return 0;
    }
}
