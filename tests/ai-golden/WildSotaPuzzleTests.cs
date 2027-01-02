using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static ReplyTests;

// Executable engine-backed multi-turn puzzles & regression tests for PR #1's cherry-picked
// Wild SOTA fixes (sota-playbook-v3 / sota-fair-reply-policy / Carnivorous Cube / Kael'thas).
public static class WildSotaPuzzleTests
{
    private const int MasterCap = 7000;

    private static readonly IReadOnlyList<MatchupClasses> DefaultMatchups = Array.AsReadOnly(new[] {
        new MatchupClasses(Matchup.Aggro, CardClass.HUNTER, (CardClass)14, CardClass.SHAMAN),
        new MatchupClasses(Matchup.Midrange, CardClass.WARRIOR, CardClass.PALADIN, CardClass.ROGUE, CardClass.DEATHKNIGHT),
        new MatchupClasses(Matchup.Control, CardClass.MAGE, CardClass.PRIEST, CardClass.WARLOCK, CardClass.DRUID)
    });

    private static readonly string[] FillerPool = {
        "CS2_182", "CS2_120", "CS2_119", "CS2_231", "CS2_121", "CS2_200",
        "CS2_172", "CS2_141", "CS2_147", "CS2_131", "CS2_179", "CS2_186",
        "CS2_187", "CS2_189", "CS2_196", "CS2_197", "CS2_201", "CS2_213",
        "CS2_222", "CS2_226", "EX1_015", "EX1_019", "EX1_025", "EX1_028",
        "EX1_046", "EX1_048", "EX1_066", "EX1_082", "EX1_085", "EX1_093"
    };

    private static DeckPlan BuildPlan(string id, IEnumerable<string> deckIds,
        bool isAggro = false, bool isCombo = false, bool isControl = false,
        IEnumerable<CardRoleEntry> roles = null)
    {
        var ids = deckIds.ToArray();
        var pb = DeckPlaybook.Infer(ids, isAggro: isAggro, isCombo: isCombo);
        const int Any = int.MaxValue;
        EvaluatorWeights weights;
        AggressionPoint[] aggression;
        if (isAggro)
        {
            weights = new EvaluatorWeights(.6, 1.5, 2.8, 1.0, 1.4, 1.5, 0, 0, 0, 2, 0, 0);
            aggression = new[] {
                new AggressionPoint(1, Any, Any, 1.4),
                new AggressionPoint(1, Any, 15, 2.0),
                new AggressionPoint(1, 8, Any, .8),
                new AggressionPoint(1, 8, 10, 2.0)
            };
        }
        else if (isControl)
        {
            weights = new EvaluatorWeights(1.1, .7, 2.2, 1.3, 1.4, 2.5, 0, 0, 0, 1, 0, 0);
            aggression = new[] {
                new AggressionPoint(1, Any, Any, .5),
                new AggressionPoint(8, Any, Any, 1.0),
                new AggressionPoint(1, Any, 10, 1.3),
                new AggressionPoint(1, 12, Any, .3),
                new AggressionPoint(1, 12, 6, 1.6)
            };
        }
        else if (isCombo)
        {
            weights = new EvaluatorWeights(1.0, .8, 2.2, 1.2, 1.8, 1.5, 0, 0, 0, 1, 0, 0);
            aggression = new[] {
                new AggressionPoint(1, Any, Any, .6),
                new AggressionPoint(1, Any, 12, 1.6),
                new AggressionPoint(1, 10, Any, .4),
                new AggressionPoint(1, 10, 8, 1.8)
            };
        }
        else
        {
            weights = new EvaluatorWeights(.9, 1.0, 2.4, 1.2, 1.6, 2, 0, 0, 0, 1.5, 0, 0);
            aggression = new[] {
                new AggressionPoint(1, Any, Any, .8),
                new AggressionPoint(7, Any, Any, 1.2),
                new AggressionPoint(1, Any, 12, 1.5),
                new AggressionPoint(1, 10, Any, .5),
                new AggressionPoint(1, 10, 8, 1.8)
            };
        }
        return new DeckPlan(id, id, DefaultMatchups, Array.Empty<MulliganRule>(),
            roles ?? Array.Empty<CardRoleEntry>(), Array.Empty<HoldRule>(), Array.Empty<RemovalThreshold>(),
            aggression, Array.Empty<PlanHint>(), Array.Empty<DiscoverPreference>(), Array.Empty<RewindPreference>(),
            weights, pb, isWild: true);
    }

    private static List<Card> PadDeck(IEnumerable<string> keepInDeck, int total = 30)
    {
        var list = new List<Card>();
        var reserved = new HashSet<string>(keepInDeck ?? Array.Empty<string>(), StringComparer.Ordinal);
        int idx = 0;
        while (list.Count < 6)
        {
            string f = FillerPool[idx++ % FillerPool.Length];
            if (!reserved.Contains(f)) list.Add(Cards.FromId(f));
        }
        if (keepInDeck != null)
            foreach (var id in keepInDeck) list.Add(Cards.FromId(id));
        while (list.Count < total) list.Add(Cards.FromId(FillerPool[idx++ % FillerPool.Length]));
        return list;
    }

    private static Game MakeWildGame(CardClass ownClass, CardClass enemyClass,
        IEnumerable<string> keepInOwnDeck = null, int mana = 10, int turn = 9,
        int ownLife = 30, int enemyLife = 30, bool exhaustHeroPower = false, int seed = 77)
    {
        var g = new Game(new GameConfig {
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = ownClass,
            Player2HeroClass = enemyClass,
            Player1Deck = PadDeck(keepInOwnDeck),
            Player2Deck = PadDeck(null),
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            History = true,
            Logging = false,
            RandomSeed = seed
        });
        g.StartGame();
        foreach (var p in new[] { g.Player1, g.Player2 })
            foreach (var c in p.HandZone.ToArray()) { p.HandZone.Remove(c); p.SetasideZone.Add(c); }
        g.Turn = turn;
        g.Player1.BaseMana = mana;
        g.Player1.UsedMana = 0;
        g.Player2.BaseMana = Math.Min(10, Math.Max(1, turn));
        g.Player2.UsedMana = 0;
        g.Player1.Hero.Damage = Math.Max(0, 30 - ownLife);
        g.Player2.Hero.Damage = Math.Max(0, 30 - enemyLife);
        if (exhaustHeroPower && g.Player1.Hero.HeroPower != null)
            g.Player1.Hero.HeroPower.IsExhausted = true;
        return g;
    }

    private static IPlayable AddHand(Game g, bool own, string cardId)
    {
        var p = own ? g.Player1 : g.Player2;
        return Entity.FromCard(p, Cards.FromId(cardId), zone: p.HandZone);
    }

    private static Minion AddBoard(Game g, bool own, string cardId, bool ready = true)
    {
        var p = own ? g.Player1 : g.Player2;
        var m = (Minion)Entity.FromCard(p, Cards.FromId(cardId), zone: p.BoardZone);
        m[GameTag.EXHAUSTED] = ready ? 0 : 1;
        m[GameTag.NUM_TURNS_IN_PLAY] = ready ? 1 : 0;
        return m;
    }

    private static Weapon AddWeapon(Game g, string cardId, int? atk = null, int? dur = null)
    {
        var w = (Weapon)Entity.FromCard(g.Player1, Cards.FromId(cardId));
        if (atk.HasValue) w.AttackDamage = atk.Value;
        if (dur.HasValue) w.Durability = dur.Value;
        g.Player1.Hero.AddWeapon(w);
        return w;
    }

    private static NpcProfile MasterProfile(AiFixes fixes = null)
    {
        var baseProf = NpcCatalog.All[0];
        var masterBudget = new Budget(28000, MasterCap, 500, 8, 3, 160, 16, false, 45, 55, null);
        return baseProf.WithBudget(masterBudget).WithFixes(fixes ?? new AiFixes());
    }

    private static FairBotState ProdView(Game g) => FairBotState.Create(g, 1, 71, DeckStyle.Tempo,
        new FairOptions { RemoveOpponentSecrets = true, TrackOwnDeck = true, MaterializeOwnDeckTriggers = true, ShowPublicCaptures = true, ShowOwnCarriedCards = true });

    private static PlannedTurn PlanMaster(Game g, DeckPlan plan, int seed = 71, IEnumerable<string> oppPlayed = null, AiFixes fixes = null)
    {
        var job = TurnPlanner.Job(ProdView(g), MasterProfile(fixes), plan, seed, MasterCap, oppPlayed);
        Run(job);
        return job.Result;
    }

    private static bool LinePlaysCard(Game g, IReadOnlyList<BotAction> line, string cardId)
    {
        foreach (var a in line)
        {
            if (a.Type == PlayerTaskType.PLAY_CARD && g.IdEntityDic.TryGetValue(a.Source, out var e) && e.Card.Id == cardId)
                return true;
        }
        return false;
    }

    private static int IndexOfCardPlay(Game g, IReadOnlyList<BotAction> line, string cardId)
    {
        for (int i = 0; i < line.Count; i++)
            if (line[i].Type == PlayerTaskType.PLAY_CARD && g.IdEntityDic.TryGetValue(line[i].Source, out var e) && e.Card.Id == cardId)
                return i;
        return -1;
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    // 1. Secrets + defensive alternative (low-HP survival stall)
    public static void TestSota_HostageMagePlaysIceBlockAtLowHpOverSleetSkater()
    {
        var deckIds = new[] { "UNG_028", "EX1_295", "REV_504", "TOY_375", "VAC_304", "SCH_352", "RLK_803" };
        var plan = BuildPlan("sota-hostage-iceblock", deckIds, isCombo: true);
        var g = MakeWildGame(CardClass.MAGE, CardClass.PRIEST, mana: 7, turn: 13, ownLife: 3, enemyLife: 23, seed: 101);
        AddHand(g, true, "TOY_375");  // Sleet Skater (5)
        AddHand(g, true, "EX1_295");  // Ice Block (3)
        AddHand(g, true, "VAC_304");  // Tidepool Pupil (2)
        AddBoard(g, false, "CS3_013", ready: true); // 4/3 enemy threat
        AddBoard(g, false, "CS2_146", ready: true); // 2/1 Pirate
        AddHand(g, false, "DS1_233");
        AddHand(g, false, "EX1_308");
        var res = PlanMaster(g, plan, oppPlayed: new[] { "CFM_637", "GVG_009", "DS1_233" });
        Require(LinePlaysCard(g, res.Line, "EX1_295"),
            "At 3 HP vs aggro threat, Hostage Mage must play Ice Block instead of locking mana on Sleet Skater; line=" + string.Join(";", res.Line));
    }

    // 2. Two-card combo clear sequencing (Flurgl + Toxfin vs wide enemy board)
    public static void TestSota_ShudderwockSequencesFlurglBeforeToxfin()
    {
        var deckIds = new[] { "GIL_820", "LOOT_358", "CFM_668", "BAR_860", "DAL_077", "SW_115", "FP1_030" };
        var plan = BuildPlan("sota-flurgl-toxfin", deckIds, isCombo: true);
        var g = MakeWildGame(CardClass.SHAMAN, CardClass.SHAMAN, mana: 6, turn: 11, ownLife: 14, enemyLife: 26, exhaustHeroPower: true, seed: 103);
        AddHand(g, true, "BAR_860"); // Firemancer Flurgl (4)
        AddHand(g, true, "DAL_077"); // Toxfin (1)
        AddHand(g, true, "SW_115");  // Bolner (2)
        AddBoard(g, false, "CS2_182", ready: true); // 4/5
        AddBoard(g, false, "CS2_200", ready: true); // 6/7
        AddBoard(g, false, "CS2_179", ready: true); // 3/5 Taunt
        AddHand(g, false, "CS2_120");
        var res = PlanMaster(g, plan);
        int iFlurgl = IndexOfCardPlay(g, res.Line, "BAR_860");
        int iToxfin = IndexOfCardPlay(g, res.Line, "DAL_077");
        Require(iFlurgl >= 0 && iToxfin > iFlurgl,
            "Must sequence Firemancer Flurgl before Toxfin to clear wide board; line=" + string.Join(";", res.Line));
    }

    // 3. Explosive 3-spell chain respecting pinned Kael'thas (3rd spell costs 1) and 4-5 cost Druid payoffs
    public static void TestSota_KaelthasSequencesTwoCheapSpellsIntoDiscountedFiveDrop()
    {
        var deckIds = new[] { "BT_255", "CORE_EX1_169", "CORE_AT_037", "BT_135", "EX1_164", "BT_130" };
        var plan = BuildPlan("sota-kael-chain", deckIds, isCombo: true);
        // Play Kael'thas authentically on turn 1 (matching HistoryFacts.ThisTurn) so his aura registers, then set mana to 2.
        var g = MakeWildGame(CardClass.DRUID, CardClass.WARRIOR, mana: 10, turn: 1, ownLife: 22, enemyLife: 28, exhaustHeroPower: true, seed: 104);
        var kael = AddHand(g, true, "BT_255");
        var playKael = g.Player1.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == kael.Id);
        Require(g.Process(playKael), "fixture: failed to play Kael'thas");
        g.Player1.BaseMana = 2;
        g.Player1.UsedMana = 0;
        AddHand(g, true, "CORE_EX1_169"); // Innervate (0)
        AddHand(g, true, "CORE_AT_037");  // Living Roots (1)
        AddHand(g, true, "BT_135");       // Glowfly Swarm (5 -> costs 1 as 3rd spell!)
        AddHand(g, true, "BT_130");       // Overgrowth (4)
        AddHand(g, false, "CS2_182");
        var res = PlanMaster(g, plan);
        Require(LinePlaysCard(g, res.Line, "BT_135") || LinePlaysCard(g, res.Line, "BT_130"),
            "With Kael'thas on board and 2 cheap spells + 2 mana, must chain into discounted 5-cost Glowfly Swarm / Overgrowth; line=" + string.Join(";", res.Line));
    }

    // 4. Cube Warlock with CORE_LOOT_368 (Core Voidlord) + board-space awareness
    public static void TestSota_CubeWarlockCubesCoreVoidlord()
    {
        var deckIds = new[] { "LOOT_161", "CORE_LOOT_368", "CORE_EX1_310", "LOOT_420", "ICC_831", "OG_133" };
        var plan = BuildPlan("sota-cube-core-voidlord", deckIds, isControl: true);
        var g = MakeWildGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 5, turn: 11, ownLife: 20, enemyLife: 28, exhaustHeroPower: true, seed: 107);
        var voidlord = AddBoard(g, true, "CORE_LOOT_368", ready: false);
        voidlord.Damage = 6; // Damaged 3/3 Voidlord — huge Cube value!
        AddHand(g, true, "LOOT_161"); // Carnivorous Cube (5)
        AddBoard(g, false, "CS2_182", ready: true); // 4/5
        AddHand(g, false, "CS2_120");
        var res = PlanMaster(g, plan);
        Require(LinePlaysCard(g, res.Line, "LOOT_161"),
            "Cube Warlock should play Carnivorous Cube on damaged CORE_LOOT_368 Voidlord; line=" + string.Join(";", res.Line));
    }

    // 5. ScoreCube low-cost filler guard: Cubing a 1-cost filler (CS2_189) must NOT receive the Cube held bonus
    // that a high-cost Cube target (CORE_LOOT_368) receives.
    public static void TestSota_CubeLowCostFillerDoesNotEarnHeldBonus()
    {
        var deckIds = new[] { "LOOT_161", "CORE_LOOT_368", "CORE_EX1_310", "LOOT_420", "ICC_831", "OG_133" };
        var plan = BuildPlan("sota-cube-filler-guard", deckIds, isControl: true);

        double PlaybookDeltaAfterCubing(string targetId)
        {
            var g = MakeWildGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 5, turn: 11, ownLife: 20, enemyLife: 28, exhaustHeroPower: true, seed: 108);
            var target = AddBoard(g, true, targetId, ready: false);
            var cube = AddHand(g, true, "LOOT_161");
            var playCube = g.Player1.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD
                && t.Source?.Id == cube.Id && t.ActionTarget?.Id == target.Id);
            Require(playCube != null && g.Process(playCube), "fixture: failed to Cube " + targetId);

            var facts = ProdView(g).Facts;
            var cubeCard = facts.Own.Board.FirstOrDefault(m => m.CardId == "LOOT_161");
            Require(cubeCard != null && cubeCard.Held != null && cubeCard.Held.Contains(targetId),
                "fixture: Cube must hold " + targetId);

            var evalOn = DeckPlanEvaluator.ForProfile(plan, MasterProfile());
            var evalOff = new DeckPlanEvaluator(plan) { ArchetypePlaybooks = false, SotaPlaybookV3 = false };
            return evalOn.Evaluate(facts) - evalOff.Evaluate(facts);
        }

        double fillerBonus = PlaybookDeltaAfterCubing("CS2_189");       // Elven Archer (1-cost filler)
        double voidlordBonus = PlaybookDeltaAfterCubing("CORE_LOOT_368"); // Core Voidlord (KnownCubeHighTargets)
        Require(fillerBonus < 1.0,
            "Cubing 1-cost filler CS2_189 must NOT earn Cube held playbook bonus; got " + fillerBonus.ToString("0.00"));
        Require(voidlordBonus >= fillerBonus + 17.0,
            "Cubing CORE_LOOT_368 must earn the high-value SOTA Cube held bonus over CS2_189; voidlord="
            + voidlordBonus.ToString("0.00") + " filler=" + fillerBonus.ToString("0.00"));
    }

    // 6. Kingsbane weapon preservation vs defensive trade override
    public static void TestSota_KingsbanePreservesDurabilityWhenSafeAndTradesWhenThreatened()
    {
        var deckIds = new[] { "LOOT_542", "CORE_CS2_074", "ICC_221", "LOOT_033", "CS2_233", "GVG_022" };
        var plan = BuildPlan("sota-kb-dual", deckIds, isAggro: false, isCombo: false);

        // Part A: Safe board, 1-durability 7/1 Kingsbane, no tutor in hand -> DO NOT break into 28 HP face!
        var gSafe = MakeWildGame(CardClass.ROGUE, CardClass.WARRIOR, keepInOwnDeck: new[] { "LOOT_033" },
            mana: 2, turn: 7, ownLife: 26, enemyLife: 28, exhaustHeroPower: true, seed: 114);
        AddWeapon(gSafe, "LOOT_542", atk: 7, dur: 1);
        AddHand(gSafe, true, "CS2_233"); // Blade Flurry (2) - should also NOT throw away 7/1 Kingsbane on empty board!
        AddHand(gSafe, false, "CS2_182");
        var rSafe = PlanMaster(gSafe, plan);
        bool brokeSafe = rSafe.Line.Any(a => a.Type == PlayerTaskType.HERO_ATTACK) || LinePlaysCard(gSafe, rSafe.Line, "CS2_233");
        Require(!brokeSafe,
            "Safe Kingsbane Rogue without a tutor must preserve 1-durability 7/1 Kingsbane; line=" + string.Join(";", rSafe.Line));

        // Part B: 7 HP facing 6/6 lethal minion on enemy board, 6/1 Kingsbane equipped -> MUST break Kingsbane to kill lethal attacker and survive!
        var gThreat = MakeWildGame(CardClass.ROGUE, CardClass.WARRIOR, keepInOwnDeck: new[] { "LOOT_033" },
            mana: 0, turn: 9, ownLife: 7, enemyLife: 28, exhaustHeroPower: true, seed: 115);
        AddWeapon(gThreat, "LOOT_542", atk: 6, dur: 1);
        var threat = AddBoard(gThreat, false, "CS2_200", ready: true); // 6/7 -> set to 6/6
        threat.Damage = 1;
        AddHand(gThreat, false, "CS2_120");
        var rThreat = PlanMaster(gThreat, plan);
        Require(rThreat.Line.Any(a => a.Type == PlayerTaskType.HERO_ATTACK && a.Target == threat.Id),
            "Threatened Kingsbane Rogue must override preservation to kill lethal 6/6 attacker; line=" + string.Join(";", rThreat.Line));

        // Part C: 12 HP Rogue with a 6/1 Lifesteal Kingsbane facing a 12/6 lethal minion -> MUST break Kingsbane to kill the 12/6!
        var gLifesteal = MakeWildGame(CardClass.ROGUE, CardClass.WARRIOR, keepInOwnDeck: new[] { "LOOT_033" },
            mana: 1, turn: 9, ownLife: 12, enemyLife: 28, exhaustHeroPower: true, seed: 116);
        AddWeapon(gLifesteal, "LOOT_542", atk: 6, dur: 1);
        var leech = AddHand(gLifesteal, true, "ICC_221");
        Require(gLifesteal.Process(PlayCardTask.Spell(gLifesteal.Player1, leech)), "fixture: cast Leeching Poison on Kingsbane");
        gLifesteal.Player1.BaseMana = 0;
        gLifesteal.Player1.UsedMana = 0;
        var lethalGiant = AddBoard(gLifesteal, false, "NEW1_030", ready: true); // Deathwing 12/12 -> 12/6
        lethalGiant.Damage = 6;
        AddHand(gLifesteal, false, "CS2_120");
        var rLifesteal = PlanMaster(gLifesteal, plan);
        Require(rLifesteal.Line.Any(a => a.Type == PlayerTaskType.HERO_ATTACK && a.Target == lethalGiant.Id),
            "12 HP Rogue with 6/1 Lifesteal Kingsbane facing 12/6 lethal minion must break Kingsbane to kill the 12/6; line=" + string.Join(";", rLifesteal.Line));
    }

    // 7. Time Out! (TRL_302e) immunity must zero PublicFaceDamage/PublicIncomingDamage so TurnPlanner plays it to survive lethal boards.
    public static void TestSota_TimeOutImmunitySurvivesLethalBoard()
    {
        var deckIds = new[] { "EX1_365", "MAW_016", "SCH_428", "TRL_300", "GDB_142", "TRL_302", "AV_343", "CORE_EX1_619" };
        var plan = BuildPlan("sota-timeout-survival", deckIds, isCombo: true);
        var g = MakeWildGame(CardClass.PALADIN, CardClass.PRIEST,
            keepInOwnDeck: new[] { "CORE_EX1_619", "TRL_300", "GDB_142", "CS2_231" },
            mana: 6, turn: 12, ownLife: 6, enemyLife: 15, exhaustHeroPower: false, seed: 117);
        var threat1 = AddBoard(g, false, "CS2_200", ready: true); // 6/7 lethal attacker
        var threat2 = AddBoard(g, false, "SW_448", ready: true);  // 5/6 lethal attacker
        var timeOut = AddHand(g, true, "TRL_302");
        AddHand(g, true, "EX1_365");
        AddHand(g, true, "AV_343");
        AddHand(g, false, "CS2_182");

        // Verify TRL_302e sets HeroImmuneUntilNextTurn, zeroes public threat, and flips PublicBoardSurvives to true.
        var root = ProdView(g);
        var playTimeOut = root.Actions.Single(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == timeOut.Id);
        var after = root.Apply(playTimeOut);
        var eval = DeckPlanEvaluator.ForProfile(plan, MasterProfile());
        Require(after.Facts.Own.Hero.Immune && after.Facts.Own.HeroImmuneUntilNextTurn,
            "TRL_302 must set Hero.Immune and HeroImmuneUntilNextTurn");
        Require(DeckPlanEvaluator.PublicFaceDamage(after.Facts.Own, after.Facts.Opponent, after.Facts.CurrentPlayerId) == 0,
            "PublicFaceDamage must be 0 while HeroImmuneUntilNextTurn is active");
        Require(eval.PublicIncomingDamage(after.Facts) == 0,
            "PublicIncomingDamage must be 0 while HeroImmuneUntilNextTurn is active");
        Require(DeckPlanEvaluator.PublicBoardSurvives(after.Facts),
            "PublicBoardSurvives must be true while HeroImmuneUntilNextTurn is active");

        // Compare otherwise-identical immune states differing ONLY in HeroImmuneUntilNextTurn (TRL_302e).
        var gTimeOutEnch = g.CloneExact();
        Require(gTimeOutEnch.Process(PlayCardTask.Spell(gTimeOutEnch.Player1, gTimeOutEnch.Player1.HandZone.Single(c => c.Card.Id == "TRL_302"))),
            "fixture: cast TRL_302 on clone");
        var gNoEnch = gTimeOutEnch.CloneExact();
        gNoEnch.Player1.Hero.AppliedEnchantments.RemoveAll(e => e.Card.Id == "TRL_302e");
        gNoEnch.Player1.Hero[GameTag.IMMUNE] = 1;
        var vWithEnch = ProdView(gTimeOutEnch);
        var vNoEnch = ProdView(gNoEnch);
        Require(vWithEnch.Facts.Own.Hero.Immune && vNoEnch.Facts.Own.Hero.Immune
            && vWithEnch.Facts.Own.HeroImmuneUntilNextTurn && !vNoEnch.Facts.Own.HeroImmuneUntilNextTurn,
            "fixture: clones must share Hero.Immune=true while differing only in HeroImmuneUntilNextTurn");
        Require(GoldenPublicKey.For(vNoEnch, includeEffects: false) != GoldenPublicKey.For(vWithEnch, includeEffects: false),
            "GoldenPublicKey must distinguish HeroImmuneUntilNextTurn when Hero.Immune, mana, hand, and board are identical");

        // Advance through opponent's turn (immunity persists and blocks public threat) and into caster's next turn (immunity clears and lethal threat returns).
        Require(gTimeOutEnch.Process(EndTurnTask.Any(gTimeOutEnch.Player1)), "fixture: end P1 turn after TRL_302");
        var onOppTurn = ProdView(gTimeOutEnch).Facts;
        Require(onOppTurn.Own.Hero.Immune && onOppTurn.Own.HeroImmuneUntilNextTurn,
            "TRL_302e immunity must persist through opponent's turn");
        Require(DeckPlanEvaluator.PublicFaceDamage(onOppTurn.Own, onOppTurn.Opponent, onOppTurn.CurrentPlayerId) == 0
            && eval.PublicIncomingDamage(onOppTurn) == 0 && DeckPlanEvaluator.PublicBoardSurvives(onOppTurn),
            "TRL_302e must zero public threat during opponent's turn");
        Require(gTimeOutEnch.Process(EndTurnTask.Any(gTimeOutEnch.Player2)), "fixture: end P2 turn");
        var onNextOwnTurn = ProdView(gTimeOutEnch).Facts;
        Require(!onNextOwnTurn.Own.Hero.Immune && !onNextOwnTurn.Own.HeroImmuneUntilNextTurn,
            "TRL_302e immunity must clear at the start of caster's next turn");
        Require(DeckPlanEvaluator.PublicFaceDamage(onNextOwnTurn.Own, onNextOwnTurn.Opponent, onNextOwnTurn.CurrentPlayerId) >= 11
            && !DeckPlanEvaluator.PublicBoardSurvives(onNextOwnTurn),
            "lethal board threat must return once TRL_302e expires on caster's next turn");

        var result = PlanMaster(g, plan);
        Require(LinePlaysCard(g, result.Line, "TRL_302"),
            "6 HP Paladin facing 11 lethal board attack must play TRL_302 (Time Out!) to survive; line=" + string.Join(";", result.Line));
    }
}
