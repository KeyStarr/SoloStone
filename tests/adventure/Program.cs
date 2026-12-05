using SabberStoneCore.Adventure;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

static class Program
{
    const string Yeti = "CS2_182", Wisp = "CS2_231", Kings = "CS2_092e", Passive = "DALA_736";
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static Game Create(MatchSetup setup, bool shuffle, bool skip = false)
    {
        return new Game(new GameConfig { RandomSeed = 113, StartPlayer = 1, Shuffle = shuffle,
            SkipMulligan = skip, History = true, Logging = false,
            Player1Deck = setup.PlayerDeck.Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId(Wisp), 12).ToList() });
    }

    static string[] Edits(Game game) => AdventureScenario.CollectDeckEdits(game)
        .Select(e => $"{e.Kind}/{e.Slot}/{e.CardId}/{e.Amount}").ToArray();

    static void Battle(bool shuffle)
    {
        var saved = new Dictionary<long, long[]> { [14] = new long[] { Dbf(Yeti), Dbf(Wisp), Dbf(Yeti), Dbf(Wisp),
            Dbf(Yeti), Dbf(Wisp), Dbf(Yeti), Dbf(Passive), 0 }, [368] = new long[] { 1 },
            [369] = new long[] { Dbf(Kings) }, [130] = new long[] { 24 } };
        var setup = new MatchSetup { BossHeroCardId = "DALA_BOSS_02h", BossHeroPowerCardId = "DALA_BOSS_02p",
            PlayerHeroCardId = "HERO_08", PlayerHeroPowerCardId = "DALA_BOSS_15p", BossHealth = 55,
            PlotTwistCardId = "DALA_829" };
        HeistDeckSave.Read(saved, setup);
        var g = Create(setup, shuffle);
        Check(!AdventureRunDeck.HasRunDeck(g.Player1), "ordinary game has no run");
        AdventureScenario.Apply(g, setup);
        AdventureScenario.Apply(g, setup);
        Check(g.Player1.Hero.HeroPower.OngoingEffect != null && g.Player2.Hero.HeroPower.ActivatedTrigger != null,
            "both starting powers activated");
        Check(g.Player1.Hero.Health == 24 && g.Player2.Hero.Health == 55, "starting health");
        Check(g.Player2.BoardZone.Count(p => p.Card.Id == "DALA_829t") == 1, "opening twist cast once");
        Check(Edits(g).Length == 0 && !AdventureRunDeck.HasRunDeck(g.Player2), "only player edits recorded");
        var first = g.Player1.DeckZone.Single(p => AdventureRunDeck.Slot(p) == 1);
        Check(first.Id == (shuffle ? g.Player1.DeckZone.Min(p => p.Id) : g.Player1.DeckZone.Max(p => p.Id)), "palindrome slot identity");
        Check(((Minion)first).AttackDamage == 8, "saved enchantment applied to its exact copy");

        g.StartGame();
        AdventureScenario.AfterMulligan(g);
        Check(AdventureRunDeck.Slot(g.Player1.SetasideZone.Single(p => p.Card.Id == Passive)) == 8 &&
            !g.Player1.GraveyardZone.Any(p => p.Card.Id == Passive),
            "passive pending through mulligan");
        Check(!g.Player2.HandZone.Any(p => p.Card.Id == "GAME_005"), "boss did not receive the opening Coin");
        var pending = Game.LoadSnapshot(g.SaveSnapshot());
        foreach (var c in new[] { pending.Player1, pending.Player2 })
            Check(pending.Process(ChooseTask.Mulligan(c, c.Choice.Choices.ToList())), "kept restored mulligan");
        pending.MainBegin();
        // Run passives resolve as Start of Game effects of their set-aside card (no cast copy reaches the graveyard).
        Check(pending.Player1.AppliedEnchantments.Count(e => e.Card.Id == "DALA_736e") == 1 &&
            !(g.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "DALA_736e") ?? false),
            "restored pending passive fires independently");
        foreach (var controller in new[] { g.Player1, g.Player2 })
            Check(g.Process(ChooseTask.Mulligan(controller, controller.Choice.Choices.ToList())), "kept opening");
        g.MainBegin();
        AdventureScenario.AfterMulligan(g);
        Check(!g.Player1.GraveyardZone.Any(p => p.Card.Id == Passive) &&
            g.Player1.AppliedEnchantments.Count(e => e.Card.Id == "DALA_736e") == 1, "one real effect after both choices");
        var recruit = g.Player2.HandZone.First();
        Check(AdventureRunDeck.Add(g.Player2, recruit) == 0 && AdventureRunDeck.Add(g.Player1, recruit) == 10, "recruit before control changes");
        var temporaryCopy = Generic.Copy(g.Player2, g.Player2.Hero, recruit, Zone.SETASIDE, preserveCapturedState: true);
        Check(AdventureRunDeck.Slot(temporaryCopy) == 0, "copy with retained stats has its own identity");
        recruit.Reset();
        Check(AdventureRunDeck.Slot(recruit) == 10, "recruit survives the backward-move reset");
        Check(!AdventureRunDeck.AddEnchantment(g.Player1, recruit, "missing") &&
            AdventureRunDeck.AddEnchantment(g.Player1, first, Kings) && AdventureRunDeck.AddEnchantment(g.Player1, recruit, Kings), "add enchantments");
        Check(AdventureRunDeck.EnchantmentsOf(g.Player1, first).SequenceEqual(new[] { Kings, Kings }), "initial and added stacked enchantments");
        Check(!AdventureRunDeck.Remove(g.Player2, first) && AdventureRunDeck.Remove(g.Player1, first) &&
            AdventureRunDeck.Slot(first) == 0 && !AdventureRunDeck.Remove(g.Player1, first), "dismissal");
        AdventureRunDeck.AddStartingHealth(g.Player1, 8);
        AdventureRunDeck.AddStartingHealth(g.Player1, -3);
        AdventureRunDeck.AddStartingHealth(g.Player2, 7);
        var expected = new[] { $"AddCard/10/{Wisp}/0", $"AddEnchantment/1/{Kings}/0", $"AddEnchantment/10/{Kings}/0",
            $"RemoveCard/1/{Yeti}/0", "AddStartingHealth/0//8", "AddStartingHealth/0//-3" };
        foreach (var restored in new[] { g.CloneExact(), Game.LoadSnapshot(g.SaveSnapshot()) })
        {
            Check(Edits(restored).SequenceEqual(expected), "clone/snapshot edit order and signed amounts");
            var copy = restored.IdEntityDic[recruit.Id];
            Check(AdventureRunDeck.EnchantmentsOf(restored.Player1, copy).SequenceEqual(new[] { Kings }), "restored enchantments");
            AdventureRunDeck.AddStartingHealth(restored.Player1, 1);
            AdventureScenario.AfterMulligan(restored);
            Check(restored.Player1.AppliedEnchantments.Count(e => e.Card.Id == "DALA_736e") == 1 && Edits(g).SequenceEqual(expected), "clone isolation and once-only passive");
        }
        var result = new MatchResult { Outcome = MatchOutcomeKind.Won, DeckEdits = AdventureScenario.CollectDeckEdits(g) };
        foreach (var change in HeistDeckSave.Settle(saved, result)) saved[change.Key] = change.Value;
        Check(saved[14][0] == 0 && saved[14][9] == Dbf(Wisp) && saved[368].SequenceEqual(new long[] { 10 }) &&
            saved[130].Single() == 29 && saved[370].Single() == 1, "save subkeys");
        var next = new MatchSetup();
        HeistDeckSave.Read(saved, next);
        var second = Create(next, shuffle, skip: true);
        AdventureScenario.Apply(second, next);
        var acquired = second.Player1.DeckZone.Single(p => AdventureRunDeck.Slot(p) == 10);
        Check(acquired.Card.Id == Wisp && acquired is Minion m && m.AttackDamage == 5 && second.Player1.Hero.Health == 29, "next match restores recruited card, enchantment, health");
        second.StartGame();
        Check(second.Player1.AppliedEnchantments.Count(e => e.Card.Id == "DALA_736e") == 1, "skip-mulligan follows same start");
    }

    static int Dbf(string id) => Cards.FromId(id).AssetId;
    static void Pools()
    {
        var pools = new HeistPools(AppContext.BaseDirectory);
        foreach (bool heroic in new[] { false, true })
        for (int seed = 0; seed < 30; seed++)
        {
            var bosses = pools.BossSequence(1, heroic, new Random(seed));
            Check(bosses.Count == 8 && bosses.Distinct().Count() == 8 && bosses.All(id => HeistPools.BossPower(id, heroic).Implemented), "filtered boss sequence");
            Check(bosses.SequenceEqual(pools.BossSequence(1, heroic, new Random(seed))), "seed replays");
            for (int win = 1; win <= 8; win++)
            {
                var owned = new[] { Passive, "DALA_701" };
                var offer = pools.TreasureOffer(win, owned, new Random(seed));
                Check(offer.Count == (win % 2 == 1 ? 3 : 0) && offer.Distinct().Count() == offer.Count &&
                    offer.All(id => !owned.Contains(id) && Cards.FromId(id).Implemented &&
                    (Cards.FromId(id)[GameTag.DUNGEON_PASSIVE_BUFF] != 0) == (win == 1 || win == 5)), "filtered reward offer");
            }
        }
        var ordinary = Create(new MatchSetup { PlayerDeck = Enumerable.Repeat(Yeti, 10).ToArray() }, false);
        ordinary.StartGame();
        Check(ordinary.Player2.HandZone.Any(p => p.Card.Id == "GAME_005"), "ordinary game retains its Coin");
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllLines(Path.Combine(directory.FullName, "heist-pools.txt"), new[] {
                "treasure missing DALA_718 DALA_701", "passive DALA_736", "boss 1 1 DALA_BOSS_02h" });
            var tiny = new HeistPools(directory.FullName);
            var normal = HeistPools.BossPower("DALA_BOSS_02h", false);
            var heroic = HeistPools.BossPower("DALA_BOSS_02h", true);
            var treasure = Cards.FromId("DALA_718");
            bool wasImplemented = treasure.Implemented, wasHeroic = heroic.Implemented;
            try
            {
                treasure.Implemented = false;
                heroic.Implemented = false;
                Check(tiny.TreasureOffer(3, new[] { "DALA_701" }, new Random(1)).Count == 0, "exhausted reward pool");
                Check(normal.Id == "DALA_BOSS_02p" && heroic.Id == "DALA_BOSS_02px" &&
                    tiny.BossSequence(1, true, new Random(1)).Count == 0 && tiny.BossSequence(1, false, new Random(1)).Count == 1,
                    "missing heroic power excludes only that difficulty");
                treasure.Implemented = true;
                Check(tiny.TreasureOffer(3, new[] { "DALA_701" }, new Random(1)).Single() == treasure.Id, "new implementation automatically eligible");
            }
            finally { treasure.Implemented = wasImplemented; heroic.Implemented = wasHeroic; }
        }
        finally { directory.Delete(true); }
    }

    static void Twists()
    {
        foreach (var id in new[] { "DALA_830", "DALA_831", "DALA_832", "DALA_833" })
        {
            if (!Cards.FromId(id).Implemented) continue;
            var setup = new MatchSetup { PlotTwistCardId = id, PlayerDeck = Enumerable.Repeat(Yeti, 10).ToArray() };
            var g = Create(setup, true);
            AdventureScenario.Apply(g, setup);
            Check(g.Player1.GraveyardZone.Count(p => p.Card.Id == id) == 1, "cast selected opening twist " + id);
            if (id == "DALA_832") Check(g.Player1.BoardZone.Single().Card.Id == "DALA_832t" &&
                g.Player2.BoardZone.Single().Card.Id == "DALA_832t", "prisons on both sides");
            if (id == "DALA_833") Check(g.Player1.BoardZone.Count == 3 && g.Player2.BoardZone.Count == 3, "carts on both sides");
        }
    }

    // The game's Unity Mono has no System.ServiceModel.Internals, so DataContractJsonSerializer.ReadObject throws there and the
    // adventure service never started in game (live 2026-11-24). The adventure code reads and writes JSON with AdventureJson.
    static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
    static void NoDataContractJson()
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(SourceFile()));
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "engine", "SabberStoneCore", "src", "Adventure"))) dir = dir.Parent;
        Check(dir != null, "repository root found");
        var offenders = Directory.GetFiles(Path.Combine(dir.FullName, "engine", "SabberStoneCore", "src", "Adventure"), "*.cs")
            .Where(file => File.ReadAllLines(file).Any(line => !line.TrimStart().StartsWith("//")
                && (line.Contains("DataContractJsonSerializer") || line.Contains("Serialization.Json"))))
            .Select(Path.GetFileName).ToArray();
        Check(offenders.Length == 0, "adventure code uses DataContractJsonSerializer, which the game cannot run: " + string.Join(",", offenders));
    }

    static void Main()
    {
        NoDataContractJson();
        Battle(false);
        Battle(true);
        Twists();
        RunServiceTests.Run();
        TombsRunTests.Run();
        Pools();
        Console.WriteLine("PASS adventure: ordered run edits, clones and snapshots, two battles, opening powers and spells, seeded pools");
    }
}
