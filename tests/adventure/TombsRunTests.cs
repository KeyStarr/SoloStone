using SabberStoneCore.Adventure;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

/// <summary>Tombs of Terror through the run service: a chapter from the hero picker to its Plague Lord.</summary>
internal static class TombsRunTests
{
    private const int Key = 318, Heroic = 380, Chapter1 = 3428, Tavern = 3438, DeckId = 4242, RandomDeckId = 4243;
    // Save subkeys (the client's GameSaveKeySubkeyId numbers the service answers).
    private const int Defeated = 13, DeckKey = 14, Next = 19, LootA = 23, Treasure = 26, Active = 81, LostTo = 100, PickLoot = 101, PickTreasure = 102,
        BossHealth = 123, Health = 130, SelectPower = 236, SelectDeck = 237, SelectScenario = 238, SelectClass = 239, SelectAnomaly = 246,
        RunWins = 249, Override = 266, FinalBossHealth = 439, SelectTreasure = 443, RenoPlagueLords = 491;

    private sealed class Store : IRunStore
    {
        internal string Text;
        public string Load() => Text;
        public void Save(string state) => Text = state;
    }

    private sealed class Client : IAdventureClientData
    {
        public IReadOnlyList<long> DeckCards(int id) => id == DeckId ? Enumerable.Repeat(Dbf("CS2_182"), 10).ToArray()
            : id == RandomDeckId ? new[] { Dbf("ULDA_901") } : null;
    }

    private static long Dbf(string id) => Cards.FromId(id).AssetId;
    private static Card CardAt(long dbf) => Cards.FromAssetId((int)dbf);
    private static void Check(bool ok, string why) { if (!ok) throw new Exception("Tombs run: " + why); }
    private static IDungeonRunService Service(Store store) =>
        new DungeonRunService(store, new Client(), Path.Combine(AppContext.BaseDirectory, "absent-external-catalog"));

    private static void Select(IDungeonRunService svc, int deck = DeckId, string treasure = "ULDA_203", int scenario = Chapter1, long key = Key)
    {
        foreach (var pair in new[] { (SelectScenario, (long)scenario), (SelectClass, (long)CardClass.MAGE), (SelectPower, Dbf("ULDA_Reno_HP1")),
            (SelectDeck, (long)deck), (SelectAnomaly, 0L), (SelectTreasure, treasure == null ? 0L : Dbf(treasure)) })
            svc.ClientWrote(key, pair.Item1, new[] { pair.Item2 });
    }

    private static MatchResult Result(MatchOutcomeKind outcome, int bossHealth, params DeckEdit[] edits) => new MatchResult
    {
        Outcome = outcome, DeckEdits = edits,
        Stats = new MatchStats { BossHealth = bossHealth, BossDamageTaken = 0, Counters = new Dictionary<int, int>() },
    };
    private static MatchResult Win(params DeckEdit[] edits) => Result(MatchOutcomeKind.Won, 0, edits);

    private static Game Play(MatchSetup setup)
    {
        // The construction NativeMatch uses: the configured heroes, a shuffled deck, the mulligan unless it is a tavern.
        var game = new Game(new GameConfig { History = true, Logging = false, StartPlayer = setup.IsTavern ? 2 : 1,
            RandomSeed = 4321, Shuffle = true, SkipMulligan = setup.ScenarioId is 3432 or 3437, Player1HeroCard = Cards.FromId(setup.PlayerHeroCardId),
            Player2HeroCard = Cards.FromId(setup.BossHeroCardId), Player1Deck = setup.PlayerDeck.Select(Cards.FromId).ToList(),
            Player2Deck = setup.BossDeck.Select(Cards.FromId).ToList() });
        AdventureScenario.Apply(game, setup);
        game.StartGame();
        return game;
    }

    /// <summary>Takes the rewards on offer and visits the tavern when one is next.</summary>
    private static void BetweenBosses(IDungeonRunService svc, string step, long key = Key, int scenario = Chapter1)
    {
        var values = svc.ServerSubkeys(key);
        if (values[LootA].Length == 4)
        {
            int size = values[DeckKey].Length;
            svc.ClientWrote(key, PickLoot, new long[] { 1 });
            Check(svc.ServerSubkeys(key)[DeckKey].Length == size + 3, "a loot bucket adds three cards " + step);
        }
        if (svc.ServerSubkeys(key)[Treasure].Length > 0) svc.ClientWrote(key, PickTreasure, new long[] { 1 });
        int tavern = key == Heroic ? 3439 : Tavern;
        if (svc.ServerSubkeys(key)[Override].Single() != tavern) return;
        Check(svc.PrepareMatch(key, scenario) == null, "a pending tavern comes before the next boss " + step);
        var friendly = svc.PrepareMatch(key, tavern).Setup;
        Check(friendly.IsTavern && friendly.BossHeroCardId == "ULDA_BOSS_99h", "Bazaar Bob hosts the tavern " + step);
        svc.Settle(key, "tavern-" + step, Win());
        Check(svc.ServerSubkeys(key)[Override].Single() == 0, "the tavern is over " + step);
    }

    /// <summary>Starts a run of chapter one and beats its seven ordinary bosses; the next fight is the Plague Lord.</summary>
    private static void ReachTheLord(IDungeonRunService svc, string run)
    {
        Select(svc);
        for (int level = 1; level <= 7; level++)
        {
            Check(svc.PrepareMatch(Key, Chapter1)?.Setup != null, "boss " + level + " of " + run);
            svc.Settle(Key, run + "-boss-" + level, Win());
            BetweenBosses(svc, run + "-" + level);
        }
    }

    private static void CheckFinale()
    {
        var store = new Store();
        var service = Service(store);
        Check(service.PrepareMatch(Key, 3432) == null, "the Sanctum opens after the four plague lords");
        for (int wing = 0; wing < 4; wing++) service.ClientWrote(Key, 309 + wing, new[] { Dbf("ULDA_Reno") });
        service.ClientWrote(Key, 318, new long[] { 30 }); // Reno's second power
        service.ClientWrote(Key, 487, new long[] { 50 }); // Reno's Magical Torch
        var encounter = service.PrepareMatch(Key, 3432).Setup;
        Check(encounter.BossHealth == 300 && encounter.BossPhases.Select(p => p.HealthAtOrBelow).SequenceEqual(new[] { 200, 100 }), "three Sanctum phases");
        var reno = encounter.TombsFinaleParty.Single(p => p.Hero == "ULDA_Reno");
        Check(reno.Deck.Contains("ULDA_203") && reno.Deck.Contains("ULDA_204") && !reno.Deck.Contains("ULDA_207"), "the finale uses unlocked treasures");
        var game = Play(encounter);
        var player = game.Player1;
        void Pick(string id) => game.Process(ChooseTask.Pick(player, player.Choice.Choices.Single(e => game.IdEntityDic[e].Card.Id == id)));
        Check(player.Choice?.Choices.Count == 4, "all four explorers are offered inside the battle");
        Pick("ULDA_Reno");
        Check(player.Choice?.Choices.Count == 2, "only Reno's two unlocked powers are offered");
        Pick("ULDA_Reno_HP2");
        Check(player.Hero.Health == 50 && player.Hero.HeroPower.Card.Id == "ULDA_Reno_HP2" && player.HandZone.Count == 4, "the opening explorer takes the first turn");
        var hand = player.HandZone.Select(card => card.Id).ToArray();
        foreach (string hero in new[] { "ULDA_Finley", "ULDA_Elise", "ULDA_Brann" })
        {
            game.Process(EndTurnTask.Any(game.CurrentPlayer));
            SabberStoneCore.Actions.Generic.DamageCharFunc(game.Player2.Hero, player.Hero, 60, false);
            game.DeathProcessingAndAuraUpdate();
            Check(player.Hero.IsImmune && game.State != State.COMPLETE, "the defeated explorer waits for the next player turn");
            game.Process(EndTurnTask.Any(game.CurrentPlayer));
            Pick(hero);
            Check(player.Hero.Card.Id == hero && player.Hero.Health == 50 && !player.Hero.IsImmune, "a new explorer enters at 50 Health");
            Check(hand.All(id => player.HandZone.Any(c => c.Id == id)), "the new explorer keeps the existing hand");
        }
        SabberStoneCore.Actions.Generic.DamageCharFunc(game.Player2.Hero, player.Hero, 60, false);
        game.DeathProcessingAndAuraUpdate();
        Check(player.Hero.ToBeDestroyed || game.State == State.COMPLETE, "the fourth defeat ends the relay");
        service.Settle(Key, "finale-loss", Result(MatchOutcomeKind.Lost, 42));
        service = Service(store);
        Check(service.PrepareMatch(Key, 3432).Setup.BossHealth == 300, "a new Sanctum attempt resets Tekahn");
        service.Settle(Key, "finale-win", Win());
        Check(service.ServerSubkeys(Key)[313].Contains(Dbf("ULDA_Explorers")), "the Sanctum victory survives settlement");
    }

    private static void CheckFourChapters()
    {
        // Fixed RNG and empty saves give the four successive campaigns a reproducible mix of ordinary bosses.
        var store = new Store { Text = "{\"Version\":1,\"Seed\":12345,\"Modes\":[],\"Tombs\":\"{\\\"Version\\\":1,\\\"Seed\\\":12345,\\\"Modes\\\":[]}\"}" };
        var service = Service(store);
        string[] lords = { "ULDA_BOSS_39h", "ULDA_BOSS_38h", "ULDA_BOSS_37h", "ULDA_BOSS_40h" };
        string[] twists = { "ULDA_801", "ULDA_802", "ULDA_804", "ULDA_803" };
        var chapterOneBosses = new HashSet<string> { "ULDA_BOSS_15h", "ULDA_BOSS_56h", "ULDA_BOSS_68h", "ULDA_BOSS_30h", "ULDA_BOSS_53h", "ULDA_BOSS_65h", "ULDA_BOSS_18h", "ULDA_BOSS_57h", "ULDA_BOSS_76h", "ULDA_BOSS_74h", "ULDA_BOSS_78h", "ULDA_BOSS_50h", "ULDA_BOSS_08h", "ULDA_BOSS_27h", "ULDA_BOSS_75h", "ULDA_BOSS_73h", "ULDA_BOSS_28h", "ULDA_BOSS_66h" };
        bool shared = false;
        Select(service, key: Heroic, scenario: 3433);
        Check(service.PrepareMatch(Heroic, 3433) == null && service.PrepareMatch(Key, 3433) == null, "heroic missions require their normal wing and the heroic save key");
        for (int wing = 0; wing < lords.Length; wing++)
        {
            int scenario = Chapter1 + wing;
            string lord = lords[wing];
            var seen = new HashSet<string>();
            Select(service, scenario: scenario);
            for (int level = 1; level <= 7; level++)
            {
                var setup = service.PrepareMatch(Key, scenario).Setup;
                Check(seen.Add(setup.BossHeroCardId) && setup.PlotTwistCardId == twists[wing], "an ordinary boss keeps the active chapter's twist");
                if (wing == 0) Check(chapterOneBosses.Contains(setup.BossHeroCardId), "initial run only meets Lost City bosses");
                else if (chapterOneBosses.Contains(setup.BossHeroCardId)) shared = true;
                string matchId = "wing-" + wing + "-" + level;
                service.Settle(Key, matchId, Win());
                BetweenBosses(service, matchId);
            }
            Check(service.PrepareMatch(Key, scenario).Setup.BossHeroCardId == lord, "the eighth boss is the chapter's own Plague Lord");
            for (int phase = 2; phase <= 3; phase++)
            {
                int health = phase == 2 ? 200 : 100;
                service.Settle(Key, "tie-" + wing + "-" + phase, Result(MatchOutcomeKind.Tied, health));
                service = Service(store);
                var retry = service.PrepareMatch(Key, scenario).Setup;
                Check(retry.BossHealth == health && retry.BossHeroCardId == lord + phase && retry.BossHeroPowerCardId == HeistPools.BossPower(lord + phase, false).Id &&
                    retry.BossPhases.Count == 3 - phase, "a tie exactly on the boundary retries in the saved phase of " + lord);
            }
            service.Settle(Key, "won-" + wing, Win());
            service = Service(store);
        }
        Check(shared, "after the Lost City is cleared, its ordinary bosses roam the other chapters");
        var normalFinale = service.PrepareMatch(Key, 3432).Setup;
        Check(Play(normalFinale).Player2.Hero.HeroPower.Cost == 2, "normal Tekahn's opening Hero Power costs two mana");
        service.Settle(Key, "normal-sanctum", Win());
        Check(service.PrepareMatch(Heroic, 3437) == null, "normal campaign victories do not unlock the heroic Sanctum by themselves");
        for (int wing = 0; wing < 4; wing++)
        {
            int scenario = 3433 + wing;
            Select(service, scenario: scenario, key: Heroic);
            for (int level = 1; level <= 7; level++)
            {
                var setup = service.PrepareMatch(Heroic, scenario).Setup;
                Check(setup.BossHealth == new[] { 20, 25, 30, 40, 50, 60, 70 }[level - 1] && setup.PlotTwistCardId == twists[wing] &&
                    setup.BossHeroPowerCardId == HeistPools.BossPower(setup.BossHeroCardId, true).Id, "heroic boss health, skill and wing twist");
                string match = "heroic-wing-" + wing + "-" + level;
                service.Settle(Heroic, match, Win());
                BetweenBosses(service, match, Heroic, scenario);
            }
            var lord = service.PrepareMatch(Heroic, scenario).Setup;
            Check(lord.BossHealth == 300 && lord.BossHeroCardId == lords[wing], "heroic wing has its own Plague Lord");
            foreach (int phase in new[] { 2, 3 })
            {
                int health = phase == 2 ? 200 : 100;
                service.Settle(Heroic, "heroic-tie-" + wing + "-" + phase, Result(MatchOutcomeKind.Tied, health));
                service = Service(store);
                var retry = service.PrepareMatch(Heroic, scenario).Setup;
                Check(retry.BossHealth == health && retry.BossHeroCardId == lords[wing] + phase && retry.BossHeroPowerCardId == HeistPools.BossPower(retry.BossHeroCardId, true).Id &&
                    service.ServerSubkeys(Key)[FinalBossHealth][wing] == 300, "saved heroic phase and normal boss health remain independent");
            }
            service.Settle(Heroic, "heroic-victory-" + wing, Win());
        }
        var heroicFinale = service.PrepareMatch(Heroic, 3437).Setup;
        Check(!heroicFinale.BossDeck.SequenceEqual(normalFinale.BossDeck) && heroicFinale.BossDeck.Contains("ULDA_033"), "the heroic Sanctum uses Tekahn's heroic deck");
        var finaleGame = Play(heroicFinale);
        var boss = finaleGame.Player2.Hero;
        Check(finaleGame.Player1.Choice?.Choices.Count == 4 && boss.Health == 300 && boss.HeroPower.Cost == 0, "heroic Sanctum opens with four explorers and a free Hero Power");
        foreach (int phase in new[] { 2, 3 })
        {
            boss.Damage += 100;
            AdventureScenario.AdvanceBossPhase(finaleGame);
            Check(boss.HeroPower.Card.Id == "ULDA_BOSS_67p" + phase && boss.HeroPower.Cost == 0, "heroic Tekahn keeps a free Hero Power after each transition");
        }
        service.Settle(Heroic, "heroic-sanctum-loss", Result(MatchOutcomeKind.Lost, 40));
        Check(Service(store).PrepareMatch(Heroic, 3437).Setup.BossHealth == 300, "heroic Sanctum resets after a loss");
        service = Service(store);
        service.Settle(Heroic, "heroic-sanctum-win", Win());
        Check(service.ServerSubkeys(Heroic)[313].Contains(Dbf("ULDA_Explorers")), "heroic finale victory persists in the heroic slot");
    }

    internal static void Run()
    {
        var store = new Store();
        var svc = Service(store);
        var fresh = svc.ServerSubkeys(Key);
        Check(fresh[Next].Length == 5 && fresh[Next].All(id => id > 0 && CardAt(id).Type == CardType.HERO), "a preview boss for each chapter");
        Check(fresh[FinalBossHealth].SequenceEqual(new long[] { 300, 300, 300, 300, 300 }), "the Plague Lords start at 300 Health");
        Check(svc.PrepareMatch(Key, Chapter1) == null && svc.PrepareMatch(Key, Tavern) == null, "nothing to play before a hero is chosen");
        Check(svc.PrepareMatch(Heroic, Chapter1) == null && svc.ServerSubkeys(Heroic)[Next].Length == 5, "heroic previews reject a normal scenario id");

        // ---- a whole run: seven bosses, two taverns, the Plague Lord
        Select(svc);
        int[] bossHealth = { 10, 15, 20, 30, 40, 50, 60 };
        var met = new HashSet<string>();
        for (int level = 1; level <= 7; level++)
        {
            var start = svc.PrepareMatch(Key, Chapter1);
            var s = start.Setup;
            var again = Service(store).PrepareMatch(Key, Chapter1);
            Check(again.Changes.Changed.Count == 0 && again.Setup.BossHeroCardId == s.BossHeroCardId && again.Setup.BossDeck.SequenceEqual(s.BossDeck),
                "a restart resumes the same fight at level " + level);
            Check(s.PlayerHeroCardId == "ULDA_Reno" && s.PlayerHeroPowerCardId == "ULDA_Reno_HP1" && s.PlayerGoesFirst && !s.BossGetsCoin, "the explorer at level " + level);
            Check(s.BossHealth == bossHealth[level - 1] && s.PlayerStartHealth == 15 + 5 * (level - 1), "Health at level " + level);
            Check(s.Chapter == 1 && s.BossesDefeated == level - 1 && s.PlotTwistCardId == "ULDA_801" && s.BossPhases == null, "what the cards are told at level " + level);
            Check(s.BossDeck.Count > 0 && s.BossDeck.All(id => Cards.FromId(id).Implemented) && Cards.FromId(s.BossHeroPowerCardId).Implemented,
                "a working boss at level " + level);
            Check(met.Add(s.BossHeroCardId) && s.BossHeroCardId != "ULDA_BOSS_58h", "a boss not met before at level " + level);
            if (level == 1)
            {
                Check(Dbf(s.BossHeroCardId) == fresh[Next][0], "the first boss is the one the chapter showed");
                Check(s.PlayerDeck.Count == 11 && s.PlayerDeck.Count(id => id == "CS2_182") == 10 && s.PlayerDeck.Contains("ULDA_203"), "the starting deck and the signature treasure");
                var game = Play(s);
                Check(game.Player1.Hero.Card.Id == "ULDA_Reno" && game.Player1.Hero.Health == 15 && game.Player2.Hero.Health == 10, "the heroes of the first fight");
                Check(!game.IdEntityDic.Values.Any(c => c.Card.Id == "ULDA_801t"), "no Surprises before the opening exchange");
                foreach (var player in new[] { game.Player1, game.Player2 })
                    Check(game.Process(ChooseTask.Mulligan(player, new List<int>())), "exchange opening cards");
                game.MainBegin();
                Check(game.IdEntityDic.Values.Count(c => c.Controller == game.Player1 && c.Card.Id == "ULDA_801t") == 1, "the chapter's twist is cast");
                Check(AdventureRunDeck.Chapter(game) == 1 && AdventureRunDeck.BossesDefeated(game) == 0, "the game knows where the run is");
            }
            svc.Settle(Key, "boss-" + level, Win());
            svc = Service(store);
            Check(svc.Settle(Key, "boss-" + level, Win()).Changed.Count == 0, "a fight is settled once");
            var values = svc.ServerSubkeys(Key);
            Check(values[Defeated].Length == level && values[Health].Single() == 15 + 5 * level, "progress after level " + level);
            Check(new[] { LootA, LootA + 1, LootA + 2 }.All(k => values[k].Length == 4 && values[k].Skip(1).All(id => CardAt(id).Implemented)), "three loot buckets after level " + level);
            int offered = values[Treasure].Length;
            Check(offered == (level % 2 == 1 ? 3 : 0), "a reward after bosses 1, 3, 5 and 7: " + offered + " at level " + level);
            if (offered > 0)
            {
                bool passives = level == 1 || level == 5;
                Check(values[Treasure].All(id => CardAt(id).Implemented && (CardAt(id)[GameTag.DUNGEON_PASSIVE_BUFF] != 0) == passives),
                    (passives ? "passives" : "treasures") + " after level " + level);
            }
            if (level == 3 || level == 5)
            {
                Check(values[Override].Single() == Tavern, "a tavern after boss " + level);
                svc.ClientWrote(Key, PickLoot, new long[] { 2 });
                svc.ClientWrote(Key, PickTreasure, new long[] { 1 });
                var friendly = svc.PrepareMatch(Key, Tavern).Setup;
                var tavern = Play(friendly);
                Check(tavern.Step == Step.MAIN_ACTION && tavern.CurrentPlayer == tavern.Player1 && tavern.Player1.Choice == null, "the tavern has no mulligan");
                bool vip = friendly.TavernUpgraded;
                Check(tavern.Player1.HandZone.Count == (vip ? 9 : 5) &&
                    (vip ? tavern.Player1.BaseMana >= 6 && tavern.Player1.BaseMana <= 7 : tavern.Player1.BaseMana == (level == 3 ? 2 : 3)) &&
                    tavern.Player2.BoardZone.Count == (vip ? 7 : 4), "Bazaar Bob sets the tavern after boss " + level + ", VIP " + vip);
                Check(tavern.Process(EndTurnTask.Any(tavern.Player1)) && tavern.Player1.PlayState == PlayState.WON, "the tavern ends as a win");
                svc.Settle(Key, "tavern-" + level, new MatchResult { Outcome = MatchOutcomeKind.Won, DeckEdits = AdventureScenario.CollectDeckEdits(tavern) });
                Check(svc.ServerSubkeys(Key)[Defeated].Length == level && svc.ServerSubkeys(Key)[Override].Single() == 0, "a tavern is no boss");
            }
            else BetweenBosses(svc, "first-" + level);
        }

        var lordStart = svc.PrepareMatch(Key, Chapter1).Setup;
        Check(lordStart.BossHeroCardId == "ULDA_BOSS_39h" && lordStart.BossHealth == 300 && lordStart.BossHeroPowerCardId == "ULDA_BOSS_39p1", "Vesh, in his first phase");
        // The later phases use the Hero Powers their hero cards name (ULDA_BOSS_39h2, 39h3): for Vesh the "px" ones in both modes.
        Check(lordStart.BossPhases.Count == 2 && lordStart.BossPhases[0].HealthAtOrBelow == 200 && lordStart.BossPhases[0].HeroPowerCardId == "ULDA_BOSS_39px2" &&
            lordStart.BossPhases[1].HealthAtOrBelow == 100 && lordStart.BossPhases[1].HeroPowerCardId == "ULDA_BOSS_39px3",
            "his two later phases: " + string.Join(", ", lordStart.BossPhases.Select(p => p.HealthAtOrBelow + " " + p.HeroPowerCardId)));
        Check(lordStart.BossDeck.Count > 0 && lordStart.BossPhases.All(p => p.Deck.Count > 0 && p.Deck.Concat(p.ExtraCards).All(id => Cards.FromId(id).Implemented)), "a deck for each phase");
        var lordGame = Play(lordStart);
        Check(lordGame.Player2.Hero.Health == 300 && lordGame.Player2.Hero.HeroPower.Card.Id == "ULDA_BOSS_39p1", "the Plague Lord's fight starts");
        Check(AdventureScenario.CollectStats(lordGame).BossHealth == 300, "the game reports the boss's Health");

        // ---- lost: the damage stays for the next run
        svc.Settle(Key, "lord-lost", Result(MatchOutcomeKind.Lost, 180));
        var lost = svc.ServerSubkeys(Key);
        Check(lost[Active].Single() == 0 && lost[LostTo].Single() == Dbf("ULDA_BOSS_39h") && lost[FinalBossHealth][0] == 180 && lost[FinalBossHealth][1] == 300,
            "a lost fight keeps the Plague Lord's Health");

        ReachTheLord(svc, "second");
        var hurt = svc.PrepareMatch(Key, Chapter1).Setup;
        Check(hurt.BossHeroCardId == "ULDA_BOSS_39h2" && hurt.BossHealth == 180 && hurt.BossHeroPowerCardId == "ULDA_BOSS_39px2" &&
            hurt.BossPhases.Count == 1 && hurt.BossPhases[0].HealthAtOrBelow == 100, "the next run meets him where he was left: in his second phase");
        svc.Settle(Key, "lord-tie", Result(MatchOutcomeKind.Tied, 150));
        var tied = svc.ServerSubkeys(Key);
        Check(tied[Active].Single() == 1 && tied[FinalBossHealth][0] == 150 && svc.PrepareMatch(Key, Chapter1).Setup.BossHealth == 150, "a tie is fought again, with his Health as it was left");
        svc.Settle(Key, "lord-won", Win());
        var won = Service(store).ServerSubkeys(Key);
        Check(won[Active].Single() == 0 && won[RunWins].Single() == 1 && won[RenoPlagueLords].Single() == 1 && won[FinalBossHealth][0] == 300,
            "the chapter is won; the Plague Lord is whole again for the next visit");

        // ---- what a game can tell the run
        Select(svc);
        var first = svc.PrepareMatch(Key, Chapter1).Setup;
        svc.Settle(Key, "edits-1", Win(
            new DeckEdit { Kind = DeckEditKind.SetHeroPower, CardId = "ULDA_BOSS_09p" },
            new DeckEdit { Kind = DeckEditKind.NextBossBonus, CardId = "ULDA_504" },
            new DeckEdit { Kind = DeckEditKind.PlagueLordDamage, Amount = 10 },
            new DeckEdit { Kind = DeckEditKind.PlagueLordDamage, Amount = 12 }));
        BetweenBosses(svc, "edits-1");
        var second = svc.PrepareMatch(Key, Chapter1).Setup;
        Check(second.PlayerHeroPowerCardId == "ULDA_BOSS_09p", "Stolen Titan Secrets: the stolen Hero Power starts the next game");
        Check(second.PlayerBonusMana == 4 && second.PlayerExtraDraws == 2, "Tea Time: 4 Mana Crystals and 2 extra cards for the next boss");
        var tea = Play(second);
        Check(tea.Player1.BaseMana >= 4, "the game starts with the bonus Mana Crystals");
        string escaped = second.BossHeroCardId;
        svc.Settle(Key, "edits-2", Win(new DeckEdit { Kind = DeckEditKind.EscapeToTavern, Amount = 7 }));
        var afterEscape = svc.ServerSubkeys(Key);
        Check(afterEscape[Defeated].Length == 1 && afterEscape[Override].Single() == Tavern, "the Hearthstone: no boss beaten, a tavern next");
        svc.PrepareMatch(Key, Tavern);
        svc.Settle(Key, "edits-tavern", Win());
        var other = svc.PrepareMatch(Key, Chapter1).Setup;
        Check(other.BossHeroCardId != escaped && other.BossHealth == 15 && other.BossesDefeated == 1, "afterwards another boss of the same level");
        Check(other.PlayerBonusMana == 4 && other.PlayerExtraDraws == 2, "the bonus for the next boss was not spent on the fight that was left");
        svc.Settle(Key, "edits-3", Win());
        BetweenBosses(svc, "edits-3");
        Check(svc.PrepareMatch(Key, Chapter1).Setup.PlayerBonusMana == 0, "the bonus is for one boss only");
        svc.Settle(Key, "edits-4", Win());
        BetweenBosses(svc, "edits-4");
        for (int level = 4; level <= 7; level++)
        {
            Check(svc.PrepareMatch(Key, Chapter1) != null, "boss " + level + " of the edits run");
            svc.Settle(Key, "edits-more-" + level, Win());
            BetweenBosses(svc, "edits-more-" + level);
        }
        Check(svc.PrepareMatch(Key, Chapter1).Setup.BossHealth == 300 - 22, "\"Gnomebliterator\": the damage waits for the Plague Lord");
        svc.ClientWrote(Key, 662, new long[] { 1 });
        Check(svc.ServerSubkeys(Key)[Active].Single() == 0 && svc.ServerSubkeys(Key)[FinalBossHealth][0] == 278, "a retired run keeps what was done to him");

        // ---- the random deck
        Select(svc, RandomDeckId, null);
        var random = svc.PrepareMatch(Key, Chapter1).Setup;
        Check(random.PlayerDeck.Count == 10 && random.PlayerDeck.Count(id => Cards.FromId(id).Class == CardClass.MAGE || Cards.FromId(id).Class == CardClass.ROGUE) == 6 &&
            random.PlayerDeck.Count(id => Cards.FromId(id).Class == CardClass.NEUTRAL) == 4, "a random deck of the explorer's two classes");
        CheckFinale();
        CheckFourChapters();
        Console.WriteLine("PASS Tombs of Terror run: eight levels, both taverns, plague-lord phases and saved health, four-explorer finale");
    }
}
