using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class RumbleRunShrineRulesProof
{
    private static Game CreateGame(int seed = 1)
    {
        var g = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
        g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
        g.Player2.BaseMana = 10; g.Player2.UsedMana = 0;
        return g;
    }

    internal static void Run()
    {
        DormantSpawnCountdownAndRevival();
        SilenceDestroysShrine();
        BounceDestroysShrine();
        ShuffleToDeckDestroysShrine();
        MindControlDestroysShrine();
        TransformBlockedOnShrine();
        ResurrectExcludesShrine();
        Console.WriteLine("RumbleRunShrineRulesProof: PASS");
    }

    private static void DormantSpawnCountdownAndRevival()
    {
        var g = CreateGame(11);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var shrine = Summon(p1, "TRLA_115"); // Gonk's Mark 0/3
        var khadgar = Summon(p1, "DAL_575"); // Must NOT double dormant token
        shrine.Damage = 2;

        // Destroy Shrine -> spawns dormant TRLA_115t with 3 turns remaining
        Play(g, p1, "CS2_024", shrine); // Frostbolt (3 dmg) kills 0/3 Shrine
        var dormants = p1.BoardZone.Where(m => m.Card.Id == "TRLA_115t").ToList();
        Core2026Proof.Check(dormants.Count == 1, "Shrine death spawns exactly 1 dormant token (not doubled by Khadgar)");
        var dormant = dormants[0];
        Core2026Proof.Check(dormant.Untouchable && dormant[GameTag.DORMANT_VISUAL] == 1 && dormant[GameTag.HIDE_STATS] == 1,
            "Dormant Shrine has UNTOUCHABLE, DORMANT_VISUAL, HIDE_STATS");
        Core2026Proof.Check(dormant[GameTag.SCORE_VALUE_1] == 3 && dormant[GameTag.SCORE_VALUE_2] == 3,
            "Dormant Shrine starts at 3/3 countdown");
        Core2026Proof.Check(!p1.BoardZone.Any(m => m.Card.Id == "TRLA_115"), "Active Shrine left board");

        // Opponent turn start must NOT tick controller's dormant Shrine
        End(g);
        Core2026Proof.Check(dormant[GameTag.SCORE_VALUE_1] == 3, "Opponent turn start does not tick friendly dormant Shrine");

        // Controller turn 1 start: 3 -> 2
        End(g);
        Core2026Proof.Check(dormant[GameTag.SCORE_VALUE_1] == 2, "Friendly turn start ticks dormant Shrine 3 -> 2");

        // Clone & snapshot mid-countdown
        var snap = g.SaveSnapshot();
        var clone = g.CloneExact(history: true);
        var restored = Game.LoadSnapshotWithPools(snap, g.OfflinePools);
        Core2026Proof.Check(Canonical.State(g) == Canonical.State(clone) && Canonical.State(g) == Canonical.State(restored),
            "Mid-countdown dormant Shrine clone/snapshot parity");

        foreach (var game in new[] { g, clone, restored })
        {
            // Opponent turn -> still 2
            End(game);
            var d = game.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115t");
            Core2026Proof.Check(d[GameTag.SCORE_VALUE_1] == 2, "Still 2 on opponent turn");
            // Friendly turn 2: 2 -> 1
            End(game);
            Core2026Proof.Check(d[GameTag.SCORE_VALUE_1] == 1, "Ticks 2 -> 1");
            // Opponent turn -> still 1
            End(game);
            // Friendly turn 3: revives full-health TRLA_115
            End(game);
            Core2026Proof.Check(!game.Player1.BoardZone.Any(m => m.Card.Id == "TRLA_115t"), "Dormant token replaced on revive");
            var revived = game.Player1.BoardZone.Single(m => m.Card.Id == "TRLA_115");
            Core2026Proof.Check(revived.Health == revived.BaseHealth && revived.Damage == 0 && !revived.Untouchable,
                "Revived Shrine returns at full health and active");
        }
        Core2026Proof.Check(Canonical.State(g) == Canonical.State(clone) && Canonical.State(g) == Canonical.State(restored),
            "Post-revival continuation parity");
    }

    private static void SilenceDestroysShrine()
    {
        var g2 = CreateGame(12);
        var enemyShrine = Summon(g2.Player2, "TRLA_112");
        Play(g2, g2.Player1, "EX1_332", enemyShrine); // Priest Silence
        Core2026Proof.Check(!g2.Player2.BoardZone.Any(m => m.Card.Id == "TRLA_112"), "Silencing Shrine destroys it");
        Core2026Proof.Check(g2.Player2.BoardZone.Any(m => m.Card.Id == "TRLA_112t" && m[GameTag.SCORE_VALUE_1] == 3),
            "Silenced Shrine becomes dormant for 3 turns");
    }

    private static void BounceDestroysShrine()
    {
        var g = CreateGame(13);
        var enemyShrine = Summon(g.Player2, "TRLA_104");
        int handBefore = g.Player2.HandZone.Count;
        Play(g, g.Player1, "EX1_581", enemyShrine); // Sap
        Core2026Proof.Check(g.Player2.HandZone.Count == handBefore && !g.Player2.HandZone.Any(c => c.Card.Id == "TRLA_104"),
            "Sap does not return Shrine to hand");
        Core2026Proof.Check(g.Player2.BoardZone.Any(m => m.Card.Id == "TRLA_104t" && m[GameTag.SCORE_VALUE_1] == 3),
            "Sapped Shrine is destroyed into dormant token");
    }

    private static void ShuffleToDeckDestroysShrine()
    {
        var g = CreateGame(14);
        var enemyShrine = Summon(g.Player2, "TRLA_105");
        Play(g, g.Player1, "LOOT_008"); // Psychic Scream
        Core2026Proof.Check(!g.Player2.DeckZone.Any(c => c.Card.Id == "TRLA_105") && !g.Player1.DeckZone.Any(c => c.Card.Id == "TRLA_105"),
            "Psychic Scream does not shuffle Shrine into either deck");
        Core2026Proof.Check(g.Player2.BoardZone.Any(m => m.Card.Id == "TRLA_105t" && m[GameTag.SCORE_VALUE_1] == 3),
            "Shuffled Shrine becomes dormant on owner board");
    }

    private static void MindControlDestroysShrine()
    {
        var g = CreateGame(15);
        var enemyShrine = Summon(g.Player2, "TRLA_108");
        Play(g, g.Player1, "CS1_113", enemyShrine); // Mind Control
        Core2026Proof.Check(!g.Player1.BoardZone.Any(m => m.Card.Id == "TRLA_108" || m.Card.Id == "TRLA_108t"),
            "Mind Control never transfers Shrine to opponent");
        Core2026Proof.Check(g.Player2.BoardZone.Any(m => m.Card.Id == "TRLA_108t" && m[GameTag.SCORE_VALUE_1] == 3),
            "Mind Controlled Shrine dies and goes dormant on original owner board");
    }

    private static void TransformBlockedOnShrine()
    {
        var g = CreateGame(16);
        var enemyShrine = Summon(g.Player2, "TRLA_113");
        Play(g, g.Player1, "CS2_022", enemyShrine); // Polymorph
        Core2026Proof.Check(g.Player2.BoardZone.Any(m => m.Card.Id == "TRLA_113"),
            "Polymorph does not transform Shrine");
        Core2026Proof.Check(!g.Player2.BoardZone.Any(m => m.Card.Id == "CS2_tk1"),
            "Polymorph does not create a Sheep out of a Shrine");
    }

    private static void ResurrectExcludesShrine()
    {
        var g = CreateGame(17);
        var p1 = g.Player1;
        var shrine = Summon(p1, "TRLA_106"); // Bottled Terror (has Deathrattle!)
        Play(g, p1, "CS2_024", shrine); // Kill Shrine (0/2)
        Core2026Proof.Check(p1.BoardZone.Any(m => m.Card.Id == "TRLA_106t"), "Bottled Terror died into dormant token");

        // Resurrect (BRM_017) must NOT resurrect Shrine (and should not even consider Shrine a dead friendly minion)
        Core2026Proof.Check(!g.HistoryFacts.Query.FriendlyDeaths(p1.Id).Any(), "Shrine excluded from FriendlyDeaths resurrect pool");
        Core2026Proof.Check(!g.HistoryFacts.Query.FriendlyDeathrattles(p1.Id).Any(), "Deathrattle Shrine excluded from N'Zoth/Twilight pool");
        Play(g, p1, "OG_133"); // N'Zoth
        Core2026Proof.Check(!p1.BoardZone.Any(m => m.Card.Id == "TRLA_106"), "N'Zoth does not resummon dead Bottled Terror Shrine");
    }
}
