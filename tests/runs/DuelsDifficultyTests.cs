using System;
using System.Collections.Generic;
using System.Linq;

// Track 1D: verifies EncounterSpec defaults and DuelsOpponent.ToSpec plumbing for the Duels difficulty curve.
// Note: RunsTests.csproj does not compile plugin/Npc/World/*.cs, so RunBossPilot.Create curve assertions live outside RunsTests.
public static class DuelsDifficultyTests
{
    public static void Run(Action<bool, string> check, RunDefinition duels, RunEngine engine, DuelsOpponentCatalog catalog,
        Func<string, int> setOf)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (duels == null) throw new ArgumentNullException(nameof(duels));
        if (engine == null) throw new ArgumentNullException(nameof(engine));
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));

        // Non-Duels specs leave every Duels difficulty input at its legacy default.
        var plain = new EncounterSpec();
        check(!plain.IsDuels && !plain.DuelsHeroic && plain.PlayerLosses == 0 && !plain.PlayerDuelsRating.HasValue,
            "duels difficulty: EncounterSpec defaults leave non-Duels runs unchanged");

        var matchmaker = new DuelsMatchmaker(engine, catalog, setOf);
        var opp = matchmaker.Choose(9001, 0, 0, 1);
        var validDeck = catalog.Archetypes.First(a => a.Class == "MAGE").Deck;

        // Casual run without explicit rating keeps PlayerDuelsRating null while marking IsDuels = true.
        RunState casualRun = engine.StartDuels("MAGE", "PVPDR_SCH_Magep3", "PVPDR_042", validDeck, 9001, setOf, heroic: false);
        EncounterSpec casualDefault = opp.ToSpec(duels, casualRun, engine);
        check(casualDefault.IsDuels && !casualDefault.DuelsHeroic
            && casualDefault.PlayerBossesDefeated == 0 && casualDefault.PlayerLosses == 0
            && !casualDefault.PlayerDuelsRating.HasValue,
            "duels difficulty: ToSpec populates Casual IsDuels/record fields with null default rating");

        // Casual run with explicit rating and losses forwards both verbatim.
        casualRun.BossesDefeated = 5;
        casualRun.Losses = 2;
        EncounterSpec casualRated = opp.ToSpec(duels, casualRun, engine, playerDuelsRating: 676);
        check(casualRated.IsDuels && !casualRated.DuelsHeroic
            && casualRated.PlayerBossesDefeated == 5 && casualRated.PlayerLosses == 2
            && casualRated.PlayerDuelsRating == 676,
            "duels difficulty: ToSpec forwards Casual wins, losses, and rating");

        // Heroic run forwards DuelsHeroic = true and Heroic rating.
        RunState heroicRun = engine.StartDuels("MAGE", "PVPDR_SCH_Magep3", "PVPDR_042", validDeck, 9002, setOf, heroic: true);
        heroicRun.BossesDefeated = 6;
        heroicRun.Losses = 1;
        EncounterSpec heroicRated = opp.ToSpec(duels, heroicRun, engine, playerDuelsRating: 2000);
        check(heroicRated.IsDuels && heroicRated.DuelsHeroic
            && heroicRated.PlayerBossesDefeated == 6 && heroicRated.PlayerLosses == 1
            && heroicRated.PlayerDuelsRating == 2000,
            "duels difficulty: ToSpec forwards Heroic flag, wins, losses, and rating");

        // High-rated player (>4000) forwarded verbatim for RunBossPilot bonus capping.
        EncounterSpec veteran = opp.ToSpec(duels, heroicRun, engine, playerDuelsRating: 5000);
        check(veteran.IsDuels && veteran.DuelsHeroic && veteran.PlayerDuelsRating == 5000,
            "duels difficulty: ToSpec forwards veteran rating 5000 verbatim");
    }
}
