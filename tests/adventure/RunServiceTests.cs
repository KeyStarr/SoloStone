using SabberStoneCore.Adventure;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class RunServiceTests
{
    private const int Key = 55, Bank = 3005, Tavern = 3236;
    private sealed class Store : IRunStore
    {
        internal string Text;
        internal bool Fail;
        public string Load() => Text;
        public void Save(string state)
        {
            if (Fail) throw new IOException("test storage failure");
            Text = state;
        }
    }

    private sealed class Client : IAdventureClientData
    {
        public IReadOnlyList<long> DeckCards(int id) => id == 1966 ? Enumerable.Repeat(Dbf("CS2_182"), 10).ToArray()
            : id == 1979 ? new[] { Dbf("DALA_800") } : null;
    }

    private static long Dbf(string id) => Cards.FromId(id).AssetId;
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static IDungeonRunService Service(Store store) =>
        new DungeonRunService(store, new Client(), Path.Combine(AppContext.BaseDirectory, "absent-external-catalog"));
    private static void Select(IDungeonRunService svc, int deck = 1966, int scenario = Bank, int key = Key)
    {
        foreach (var pair in new[] { (238, scenario), (239, 4), (236, 807), (237, deck), (246, 0) })
            svc.ClientWrote(key, pair.Item1, new long[] { pair.Item2 });
    }
    private static MatchResult Win(params DeckEdit[] edits) => new MatchResult { Outcome = MatchOutcomeKind.Won, DeckEdits = edits };

    private static Game Play(MatchSetup setup)
    {
        // Same construction order, configured heroes, shuffle and mulligan flags as NativeMatch.
        var game = new Game(new GameConfig { History = true, Logging = false, StartPlayer = setup.IsTavern ? 2 : 1,
            RandomSeed = 1234, Shuffle = true, SkipMulligan = false, Player1HeroCard = Cards.FromId(setup.PlayerHeroCardId),
            Player2HeroCard = Cards.FromId(setup.BossHeroCardId), Player1Deck = setup.PlayerDeck.Select(Cards.FromId).ToList(),
            Player2Deck = setup.BossDeck.Select(Cards.FromId).ToList() });
        AdventureScenario.Apply(game, setup);
        game.StartGame();
        return game;
    }

    private static void ClassSelections()
    {
        string[] names = { "Squeamlish", "Barkeye", "Rakanishu", "George", "Kriziki", "Eudora", "Vessina", "Tekahn", "Chu" };
        foreach (string name in names)
        {
            var hero = Cards.FromId("DALA_" + name);
            var store = new Store();
            var service = Service(store);
            Select(service);
            service.ClientWrote(Key, 239, new[] { (long)hero.Class });
            var alternative = Cards.All.Single(c => c.Class == hero.Class && c.Type == CardType.HERO_POWER &&
                c.Id.StartsWith("DALA_") && c.Id.EndsWith("_HP1"));
            service.ClientWrote(Key, 236, new[] { (long)alternative.AssetId });
            var first = service.PrepareMatch(Key, Bank)?.Setup;
            Check(first?.PlayerHeroCardId == hero.Id && first.PlayerHeroPowerCardId == alternative.Id, "hero and power for " + name);
            Parallel.Invoke(() => service.Settle(Key, "first", Win()), () => service.Settle(Key, "first", Win()));
            var keys = service.ServerSubkeys(Key);
            foreach (int key in new[] { 23, 24, 25 })
            {
                var title = Cards.FromAssetId((int)keys[key][0]);
                Check(title.Id.StartsWith("DALA_" + hero.Class + "_", StringComparison.OrdinalIgnoreCase) &&
                    keys[key].Skip(1).All(id => Cards.FromAssetId((int)id).Implemented), "eligible class loot for " + name);
            }
            var next = service.PrepareMatch(Key, Bank).Setup;
            service.Settle(Key, "loss", new MatchResult { Outcome = MatchOutcomeKind.Lost });
            var ended = Service(store).ServerSubkeys(Key);
            Check(ended[81].Single() == 0 && ended[100].Single() == Dbf(next.BossHeroCardId) && ended[13].Length == 1,
                "loss retains previous win for " + name);
        }
    }

    internal static void Run()
    {
        ChapterRuns();
        var store = new Store();
        var svc = Service(store);
        var previews = svc.ServerSubkeys(Key)[19];
        Check(previews.Length == 5 && previews.All(i => i > 0), "five real chapter previews");
        Check(svc.PrepareMatch(Key, Bank) == null && svc.PrepareMatch(Key, Tavern) == null, "invalid queues");
        svc.ClientWrote(Key, 98765, new long[] { 3, 7 });
        svc.ClientWrote(344, 98765, new long[] { 9 });
        Select(svc);
        for (int level = 1; level <= 8; level++)
        {
            var start = svc.PrepareMatch(Key, Bank);
            var s = start.Setup;
            var reloaded = Service(store);
            var repeated = reloaded.PrepareMatch(Key, Bank);
            Check(repeated.Changes.Changed.Count == 0 && repeated.Setup.BossDeck.SequenceEqual(s.BossDeck) &&
                s.BossHeroCardId == repeated.Setup.BossHeroCardId, "reload resumes same encounter");
            Check(s.BossDeck.Count > 0 && s.PlayerGoesFirst && !s.BossGetsCoin &&
                s.BossHealth == new[] { 10, 15, 20, 30, 40, 50, 60, 70 }[level - 1] &&
                s.BossBonusMana == Math.Max(0, level - 5), "boss setup at level " + level);
            if (level == 1) Check(Dbf(s.BossHeroCardId) == previews[0] && s.PlayerHeroCardId == "DALA_Rakanishu" &&
                s.PlayerHeroPowerCardId == "CS2_034" && s.PlayerDeck.Count == 10 && s.PlayerStartHealth == 15, "actual Mage selections");
            if (level == 4)
            {
                var bossGame = Play(s);
                Check(bossGame.Step == Step.BEGIN_MULLIGAN && bossGame.Player1.HandZone.Any(c => AdventureRunDeck.Slot(c) == 1),
                    "the exact Right Hand Man slot is dealt before the mulligan");
                Check(s.PlayerStartHealth == 38, "tavern food survives restart and reaches next battle");
            }
            if (level == 1)
            {
                var deck = s.PlayerDeck.ToArray();
                deck[deck.Length - 1] = "JAIL_504"; // Aya normally makes her owner go second.
                s.PlayerDeck = deck;
                var opening = Play(s);
                Check(opening.FirstPlayer == opening.Player1 && opening.Player2.HandZone.All(c => c.Card.Id != "GAME_005"),
                    "adventure starts first without a boss coin even with Aya");
            }
            var id = "boss-" + level;
            if (level == 1)
            {
                store.Fail = true;
                try { reloaded.Settle(Key, id, Win()); throw new Exception("save should fail"); } catch (IOException) { }
                Check(reloaded.ServerSubkeys(Key)[13].Length == 0, "failed save leaves in-memory run intact");
                store.Fail = false;
            }
            reloaded.Settle(Key, id, Win());
            svc = Service(store);
            Check(svc.Settle(Key, id, Win()).Changed.Count == 0, "duplicate settlement after restart");
            var values = svc.ServerSubkeys(Key);
            Check(values[13].Length == level && values[248].Single() == level && values[98].Single() == level, "boss statistics");
            if (level == 8) break;
            Check(new[] { 23, 24, 25 }.All(k => values[k].Length == 4) && new[] { 23, 24, 25 }.Select(k => values[k][0]).Distinct().Count() == 3,
                "three different loot bundles");
            Check(values[26].Length == (level % 2 == 1 ? 3 : 0), "treasure schedule");
            int size = values[14].Length;
            svc.ClientWrote(Key, 101, new long[] { 2 });
            Check(svc.ClientWrote(Key, 101, new long[] { 2 }).Changed.Count == 0 && svc.ServerSubkeys(Key)[14].Length == size + 3, "loot applied once");
            if (values[26].Length > 0)
            {
                svc.ClientWrote(Key, 102, new long[] { 1 });
                Check(Service(store).ClientWrote(Key, 102, new long[] { 1 }).Changed.Count == 0, "treasure applied once");
            }
            if (level == 3 || level == 5)
            {
                Check(svc.PrepareMatch(Key, Bank) == null, "pending tavern takes priority");
                var friendly = svc.PrepareMatch(Key, Tavern).Setup;
                var tavern = Play(friendly);
                Check(tavern.Step == Step.MAIN_ACTION && tavern.CurrentPlayer == tavern.Player1 &&
                    tavern.Player1.Choice == null && tavern.Player2.Choice == null, "no mulligan, player goes first");
                Check(tavern.Player1.HeroPowerDisabled && tavern.Player2.HeroPowerDisabled &&
                    tavern.Player1.HandZone.Count == 5 && tavern.Player1.HandZone.All(c => c.Card.Id.StartsWith("DALA_9")) &&
                    tavern.Player2.HandZone.Count == 0 && tavern.Player1.BoardZone.Count == 4 && tavern.Player2.BoardZone.Count == 4 &&
                    tavern.Player1.BaseMana == 2, "Bob sets the whole board and hand");
                if (level == 3)
                {
                    friendly.BossHeroCardId = "DALA_BOSS_98h";
                    var robot = Play(friendly);
                    Check(robot.Step == Step.MAIN_ACTION && robot.Player1.HeroPowerDisabled && robot.Player2.HeroPowerDisabled &&
                        robot.Player1.HandZone.Count == 5 && robot.Player2.HandZone.Count == 0, "Bartendotron starts without a hero power or opening hands");
                    var card = tavern.Player1.BoardZone.Cast<IPlayable>().Concat(tavern.Player1.DeckZone).Single(c => AdventureRunDeck.Slot(c) == 1);
                    AdventureRunDeck.AddEnchantment(tavern.Player1, card, "DALA_905e");
                    AdventureRunDeck.AddStartingHealth(tavern.Player1, 8);
                }
                Check(tavern.Process(EndTurnTask.Any(tavern.Player1)) && tavern.Player1.PlayState == PlayState.WON, "real tavern win");
                svc.Settle(Key, "tavern-" + level, new MatchResult { Outcome = MatchOutcomeKind.Won, DeckEdits = AdventureScenario.CollectDeckEdits(tavern) });
                svc = Service(store);
                Check(svc.ServerSubkeys(Key)[13].Length == level && svc.ServerSubkeys(Key)[266].Single() == 0, "tavern does not increment boss count");
            }
        }
        var won = svc.ServerSubkeys(Key);
        Check(won[81].Single() == 0 && won[249].Single() == 1 && won[99].Single() == 1 && won[304].Single() == 1966 &&
            won[19].Length == 5 && won[13].Distinct().Count() == 8, "eight-boss win and results screen");
        Check(won[98765].SequenceEqual(new long[] { 3, 7 }) && svc.ServerSubkeys(344)[98765].Single() == 9, "unknown subkeys and mode isolation");

        Select(svc, 1979);
        var random = svc.PrepareMatch(Key, Bank).Setup;
        Check(random.PlayerDeck.Count == 10 && random.PlayerDeck.Count(id => Cards.FromId(id).Class == CardClass.MAGE) == 6 &&
            random.PlayerDeck.Count(id => Cards.FromId(id).Class == CardClass.NEUTRAL) == 4, "random starting deck marker");
        Check(svc.Settle(Key, "boss-1", Win()).Changed.Count == 0, "old match id is ignored in a newer run");
        svc.Settle(Key, "tie", new MatchResult { Outcome = MatchOutcomeKind.Tied });
        var retry = Service(store).PrepareMatch(Key, Bank).Setup;
        Check(retry.BossHeroCardId == random.BossHeroCardId && retry.BossDeck.SequenceEqual(random.BossDeck) &&
            svc.ServerSubkeys(Key)[81].Single() == 1 && svc.ServerSubkeys(Key)[13].Length == 0, "a tied boss can be fought again");
        svc.ClientWrote(Key, 662, new long[] { 1 });
        Select(svc); svc.PrepareMatch(Key, Bank);
        var corrupt = new Store { Text = store.Text.Replace("\"Key\":155,", "\"Key\":55555,") };
        Check(corrupt.Text != store.Text && !Service(corrupt).ServerSubkeys(Key).ContainsKey(81), "invalid active hero resets a well-formed save");
        svc.ClientWrote(Key, 662, new long[] { 1 });
        Check(svc.ServerSubkeys(Key)[662].Single() == 1 && svc.ServerSubkeys(Key)[81].Single() == 0 &&
            svc.Settle(Key, "late", Win()).Changed.Count == 0, "retirement, late settlement ignored");
        store.Text = "{broken";
        Check(Service(store).ServerSubkeys(Key)[19].Length == 5, "bad save restarts at previews");
        ClassSelections();
        Console.WriteLine("PASS adventure service: nine classes, eight bosses, both hosts, rewards, persistence, retry and retirement");
    }

    private static void ChapterRuns()
    {
        var scenarios = new[] { 3005, 3188, 3189, 3190, 3191 };
        var twists = new[] { "DALA_829", "DALA_832", "DALA_833", "DALA_831", "DALA_830" };
        var citadelFinalists = new[] { "DALA_BOSS_43h", "DALA_BOSS_67h", "DALA_BOSS_69h", "DALA_BOSS_60h" };
        var finalistHealth = new[] { 75, 80, 90, 100 };
        var finalistDeckSize = new[] { 35, 35, 40, 40 };
        var finalistCards = new[] { "CFM_066", "CS2_027", "DAL_577", "KARA_00_08" };
        var store = new Store();
        var service = Service(store);
        for (int wing = 0; wing < scenarios.Length; wing++)
        {
            int scenario = scenarios[wing], count = wing == 4 ? 12 : 8;
            long preview = service.ServerSubkeys(Key)[19][wing];
            Select(service, scenario: 3328 + wing, key: 344);
            Check(service.PrepareMatch(344, 3328 + wing) == null, "each Heroic chapter awaits its own Normal victory");
            Select(service, scenario: scenario);
            var seen = new HashSet<string>();
            for (int level = 1; level <= count; level++)
            {
                var setup = service.PrepareMatch(Key, scenario)?.Setup;
                Check(setup != null && setup.ScenarioId == scenario && setup.PlotTwistCardId == twists[wing] && setup.Chapter == wing + 1 &&
                    seen.Add(setup.BossHeroCardId), $"chapter {wing + 1}, encounter {level}: distinct boss and correct twist");
                if (level == 1) Check(Dbf(setup.BossHeroCardId) == preview, "chapter preview matches the actual first boss");
                if (level > 8)
                {
                    int finalist = level - 9;
                    Check(setup.BossHeroCardId == citadelFinalists[finalist] && setup.BossHealth == finalistHealth[finalist] &&
                        setup.BossDeck.Count == finalistDeckSize[finalist] && setup.BossDeck.Contains(finalistCards[finalist]),
                        "Kirin Tor finalist, Health and encounter deck at level " + level);
                }
                service = Service(store);
                var resumed = service.PrepareMatch(Key, scenario)?.Setup;
                Check(resumed?.BossHeroCardId == setup.BossHeroCardId && resumed.BossDeck.SequenceEqual(setup.BossDeck), "resume chapter " + scenario);
                service.Settle(Key, $"wing-{wing}-boss-{level}", Win());
                if (level == 3 || level == 5)
                {
                    var tavern = service.PrepareMatch(Key, Tavern)?.Setup;
                    Check(tavern?.IsTavern == true && tavern.PlotTwistCardId == null, "no chapter rules in Bob's tavern");
                    service.Settle(Key, $"wing-{wing}-tavern-{level}", Win());
                }
            }
            var keys = service.ServerSubkeys(Key);
            Check(keys[81].Single() == 0 && keys[13].Length == count && keys[249].Single() == wing + 1, "chapter clear " + scenario);
            Check(keys[299 + wing].Single() == 807 && keys[304 + wing].Single() == 1966 && keys[309 + wing].Single() == Dbf("DALA_Rakanishu"),
                "chapter-specific records " + scenario);
            service = HeroicChapterRun(store, service, wing, twists[wing]);
        }
        Console.WriteLine("PASS Dalaran: 44 encounters, five chapter twists, ten taverns, per-chapter records and reloads");
    }
}
