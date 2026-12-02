using SabberStoneCore.Adventure;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

internal static partial class RunServiceTests
{
    private static IDungeonRunService HeroicChapterRun(Store store, IDungeonRunService service, int wing, string twist)
    {
        const int heroicKey = 344, heroicTavern = 3359;
        int scenario = 3328 + wing, levels = wing == 4 ? 12 : 8;
        var normal = service.ServerSubkeys(Key);
        long preview = service.ServerSubkeys(heroicKey)[19][wing];
        Check(service.PrepareMatch(Key, scenario) == null && service.PrepareMatch(heroicKey, Bank) == null,
            "scenario and difficulty save key must agree");
        Select(service, scenario: scenario, key: heroicKey);
        var health = new[] { 10, 15, 20, 30, 40, 50, 60, 70, 75, 80, 90, 100 };
        var finalistCards = new[] { "KAR_092", "BOT_604", "GIL_147", "KAR_711" };
        var copies = new[] { 2, 4, 2, 2 };
        for (int level = 1; level <= levels; level++)
        {
            var setup = service.PrepareMatch(heroicKey, scenario)?.Setup;
            Check(setup != null && setup.ScenarioId == scenario && setup.Chapter == wing + 1 && setup.PlotTwistCardId == twist,
                $"Heroic mission and twist for chapter {wing + 1} level {level}");
            Check(setup.BossHealth == health[level - 1] && setup.PlayerStartHealth == 15 + 5 * (level - 1),
                "recorded encounter health ladder on Heroic");
            var boss = Cards.FromId(setup.BossHeroCardId);
            int power = boss[GameTag.HEROIC_HERO_POWER];
            if (power == 0) power = boss[GameTag.HERO_POWER];
            Check(Dbf(setup.BossHeroPowerCardId) == power, "Heroic boss uses the power on its definition");
            if (level == 1) Check(preview == boss.AssetId, "preview matches the Heroic encounter");
            if (level > 8) Check(setup.BossDeck.Count(id => id == finalistCards[level - 9]) == copies[level - 9],
                "distinct Heroic deck for Kirin Tor finalist " + level);

            service = Service(store);
            var resumed = service.PrepareMatch(heroicKey, scenario)?.Setup;
            Check(resumed?.BossHeroCardId == setup.BossHeroCardId && resumed.BossDeck.SequenceEqual(setup.BossDeck) &&
                resumed.BossHeroPowerCardId == setup.BossHeroPowerCardId, "Heroic encounter survives reload");
            string matchId = $"wing-{wing}-boss-{level}";
            service.Settle(heroicKey, matchId, Win());
            Check(service.Settle(heroicKey, matchId, Win()).Changed.Count == 0, "Heroic settlement only applies once");
            if (level == levels) continue;
            service.ClientWrote(heroicKey, 101, new long[] { 1 });
            if (service.ServerSubkeys(heroicKey)[26].Length > 0) service.ClientWrote(heroicKey, 102, new long[] { 1 });
            if (level != 3 && level != 5) continue;
            Check(service.ServerSubkeys(heroicKey)[266].Single() == heroicTavern &&
                service.PrepareMatch(heroicKey, Tavern) == null, "Heroic tavern override belongs to its difficulty");
            service = Service(store);
            var tavern = service.PrepareMatch(heroicKey, heroicTavern)?.Setup;
            Check(tavern?.IsTavern == true && tavern.PlotTwistCardId == null, "Heroic tavern resumes from save");
            service.Settle(heroicKey, $"wing-{wing}-tavern-{level}", Win());
        }
        var heroic = service.ServerSubkeys(heroicKey);
        Check(heroic[81].Single() == 0 && heroic[249].Single() == wing + 1 && heroic[309 + wing].Single() == Dbf("DALA_Rakanishu"),
            "Heroic win recorded on its own chapter");
        var after = service.ServerSubkeys(Key);
        Check(after.Count == normal.Count && normal.All(p => after[p.Key].SequenceEqual(p.Value)),
            "playing Heroic leaves the Normal run and all Normal progress intact");
        Console.WriteLine($"PASS Dalaran Heroic chapter {wing + 1}: {levels} encounters, two taverns, unlock, difficulty and reload");
        return service;
    }
}
