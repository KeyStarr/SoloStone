using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static ReplyTests;

// Deterministic fair-view puzzle suite covering all 6 Wild archetype playbook domains (#881):
// 1. KingsbaneWeapon
// 2. Combo / OTK / Spell Chains (Shudderwock, Holy Wrath, Waygate, Kael'thas, Aranna, Mill, Demon Seed)
// 3. DiscardSynergy
// 4. FaceClockAggro (2-turn face-clock reach)
// 5. ResurrectBigCheat & CubeDeathrattle
// 6. DisruptionControl (Reno, Dirty Rat, Zola + Defile, Loatheb)
public static class WildArchetypePlaybookTests
{
    private const int DefaultCap = 8000;

    private static readonly IReadOnlyList<MatchupClasses> DefaultMatchups = Array.AsReadOnly(new[] {
        new MatchupClasses(Matchup.Aggro, CardClass.HUNTER, (CardClass)14, CardClass.SHAMAN),
        new MatchupClasses(Matchup.Midrange, CardClass.WARRIOR, CardClass.PALADIN, CardClass.ROGUE, CardClass.DEATHKNIGHT),
        new MatchupClasses(Matchup.Control, CardClass.MAGE, CardClass.PRIEST, CardClass.WARLOCK, CardClass.DRUID)
    });

    private static readonly string[] SingletonPool = {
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

        return new DeckPlan(
            id, id, DefaultMatchups,
            Array.Empty<MulliganRule>(),
            roles ?? Array.Empty<CardRoleEntry>(),
            Array.Empty<HoldRule>(),
            Array.Empty<RemovalThreshold>(),
            aggression,
            Array.Empty<PlanHint>(),
            Array.Empty<DiscoverPreference>(),
            Array.Empty<RewindPreference>(),
            weights,
            pb,
            isWild: true);
    }

    private static List<Card> PadDeck(IEnumerable<string> remainingInDeck, bool singleton = false, int total = 30)
    {
        var list = new List<Card>();
        // StartGame draws the opening hand + turn-1 draw (4 cards) from the front of Player1Deck.
        // Putting 6 filler cards first guarantees every card in remainingInDeck stays inside DeckZone
        // and is tracked in OwnDeckKnowledge.
        var reserved = new HashSet<string>(remainingInDeck ?? Array.Empty<string>(), StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        int idx = 0;
        while (list.Count < 6)
        {
            string filler = SingletonPool[idx % SingletonPool.Length];
            idx++;
            if (reserved.Contains(filler)) continue;
            if (singleton && used.Contains(filler)) continue;
            list.Add(Cards.FromId(filler));
            used.Add(filler);
        }
        if (remainingInDeck != null)
        {
            foreach (var id in remainingInDeck)
            {
                list.Add(Cards.FromId(id));
                used.Add(id);
            }
        }
        while (list.Count < total)
        {
            string filler = SingletonPool[idx % SingletonPool.Length];
            idx++;
            if (singleton && used.Contains(filler)) continue;
            list.Add(Cards.FromId(filler));
            used.Add(filler);
        }
        return list;
    }

    private static Game MakeGame(CardClass ownClass, CardClass enemyClass = CardClass.MAGE,
        IEnumerable<string> keepInOwnDeck = null, int mana = 10, int turn = 7,
        int ownLife = 30, int enemyLife = 30, bool exhaustHeroPower = true,
        bool singletonOwnDeck = false, int seed = 7)
    {
        var ownDeck = PadDeck(keepInOwnDeck, singleton: singletonOwnDeck);
        var enemyDeck = PadDeck(null, singleton: false);
        var g = new Game(new GameConfig {
            Player1HeroClass = ownClass,
            Player2HeroClass = enemyClass,
            Player1Deck = ownDeck,
            Player2Deck = enemyDeck,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            History = true,
            Logging = false,
            RandomSeed = seed
        });
        g.StartGame();
        foreach (var p in new[] { g.Player1, g.Player2 })
        {
            foreach (var c in p.HandZone.ToArray())
            {
                p.HandZone.Remove(c);
                p.SetasideZone.Add(c);
            }
        }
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

    private static Weapon Equip(Game g, string cardId, int? attack = null, int? durability = null)
    {
        var w = (Weapon)Entity.FromCard(g.Player1, Cards.FromId(cardId));
        if (attack.HasValue) w.AttackDamage = attack.Value;
        if (durability.HasValue) w.Durability = durability.Value;
        g.Player1.Hero.AddWeapon(w);
        return w;
    }

    private static IPlayable Hand(Game g, string cardId) =>
        Entity.FromCard(g.Player1, Cards.FromId(cardId), zone: g.Player1.HandZone);

    private static IPlayable EnemyHand(Game g, string cardId) =>
        Entity.FromCard(g.Player2, Cards.FromId(cardId), zone: g.Player2.HandZone);

    private static void TrimDeckTo(Game g, bool own, params string[] cardIds)
    {
        var p = own ? g.Player1 : g.Player2;
        foreach (var c in p.DeckZone.ToArray())
        {
            p.DeckZone.Remove(c);
            p.SetasideZone.Add(c);
        }
        foreach (var id in cardIds)
            Entity.FromCard(p, Cards.FromId(id), zone: p.DeckZone);
    }

    private static NpcProfile Profile(bool playbooksOn = true) =>
        NpcCatalog.All[0].WithFixes(new AiFixes(playbooksOn ? Array.Empty<string>() : new[] { "archetype-playbooks" }));

    private static PlannedTurn Plan(Game g, DeckPlan plan, bool playbooksOn = true, int cap = DefaultCap)
    {
        var job = TurnPlanner.Job(View(g), Profile(playbooksOn), plan, 71, cap);
        Run(job);
        return job.Result;
    }

    private static GoldenDecision Decide(Game g, DeckPlan plan, bool playbooksOn = true)
    {
        var prof = Profile(playbooksOn);
        var pilot = new GoldenPilot(prof, plan);
        return pilot.Decide(View(g), new GoldenContext(g.Turn, 1, 71, prof));
    }

    private static double PlaybookOnlyScore(Game g, DeckPlan plan)
    {
        var view = View(g);
        var on = new DeckPlanEvaluator(plan) { ArchetypePlaybooks = true };
        var off = new DeckPlanEvaluator(plan) { ArchetypePlaybooks = false };
        return view.Evaluate(on) - view.Evaluate(off);
    }

    private static bool Plays(PlannedTurn r, IPlayable card) =>
        r.Line.Any(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == card.Id);

    private static int PlayIndex(PlannedTurn r, IPlayable card)
    {
        for (int i = 0; i < r.Line.Count; i++)
            if (r.Line[i].Type == PlayerTaskType.PLAY_CARD && r.Line[i].Source == card.Id) return i;
        return -1;
    }

    private static string Describe(PlannedTurn r) => string.Join(" ; ", r.Line);

    private static void ExecutePlay(Game g, IPlayable card, IEntity target = null)
    {
        var opts = g.Player1.Options();
        var task = opts.FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && t.Source != null && t.Source.Id == card.Id
            && (target == null || (t.Target != null && t.Target.Id == target.Id)));
        Check(task != null, "fixture: PLAY_CARD option missing for " + card.Card.Id);
        Check(g.Process(task), "fixture: PLAY_CARD rejected for " + card.Card.Id);
    }

    // =========================================================================
    // 0. Playbook inference across all 6 domains
    // =========================================================================

    public static void TestPlaybookInferCoversAllSixDomainsAndVanillaIsEmpty()
    {
        Check(DeckPlaybook.Infer(new[] { "CS2_182", "CS2_120", "CS2_200" }) == DeckPlaybook.Empty,
            "vanilla deck infers Empty playbook");

        var kb = DeckPlaybook.Infer(new[] { "LOOT_542", "LOOT_033", "CS2_074" });
        Check(kb.Has(PlaybookKind.KingsbaneWeapon), "KingsbaneWeapon inferred");

        var shudder = DeckPlaybook.Infer(new[] { "GIL_820", "LOOT_358", "CFM_668", "FP1_030" });
        Check(shudder.Has(PlaybookKind.ShudderwockCombo) && shudder.Has(PlaybookKind.DisruptionControl),
            "ShudderwockCombo + DisruptionControl inferred");

        var hw = DeckPlaybook.Infer(new[] { "EX1_365", "MAW_016", "GDB_142", "TRL_300" });
        Check(hw.Has(PlaybookKind.HolyWrathCombo), "HolyWrathCombo inferred");

        var waygate = DeckPlaybook.Infer(new[] { "UNG_028", "SCH_352", "EX1_608", "EX1_295" });
        Check(waygate.Has(PlaybookKind.WaygateSpellChain), "WaygateSpellChain inferred");

        var kael = DeckPlaybook.Infer(new[] { "BT_255", "EX1_169", "BT_134" });
        Check(kael.Has(PlaybookKind.KaelthasSpellChain), "KaelthasSpellChain inferred");

        var aranna = DeckPlaybook.Infer(new[] { "VAC_501", "SW_039", "VAC_419" });
        Check(aranna.Has(PlaybookKind.ArannaFatigueQuest), "ArannaFatigueQuest inferred");

        var mill = DeckPlaybook.Infer(new[] { "EX1_050", "EX1_144", "BRM_007", "NEW1_004" });
        Check(mill.Has(PlaybookKind.MillFatigue), "MillFatigue inferred");

        var seed = DeckPlaybook.Infer(new[] { "SW_091", "GDB_125", "LOOT_014" });
        Check(seed.Has(PlaybookKind.DemonSeedQuest), "DemonSeedQuest inferred");

        var discard = DeckPlaybook.Infer(new[] { "KAR_089", "EX1_308", "BT_300", "BT_301" });
        Check(discard.Has(PlaybookKind.DiscardSynergy), "DiscardSynergy inferred");

        var aggro = DeckPlaybook.Infer(new[] { "TSC_086", "CFM_637", "DRG_056", "CS2_146" });
        Check(aggro.Has(PlaybookKind.FaceClockAggro), "FaceClockAggro inferred from Swordfish/Pirates");

        var res = DeckPlaybook.Infer(new[] { "LOOT_507", "ICC_213", "ICC_235", "REV_923", "BOT_099" });
        Check(res.Has(PlaybookKind.ResurrectBigCheat), "ResurrectBigCheat inferred");

        var cube = DeckPlaybook.Infer(new[] { "LOOT_161", "LOOT_017", "LOOT_368" });
        Check(cube.Has(PlaybookKind.CubeDeathrattle), "CubeDeathrattle inferred");

        var disrupt = DeckPlaybook.Infer(new[] { "WW_0700", "CFM_790", "LOOT_516", "FP1_030" });
        Check(disrupt.Has(PlaybookKind.DisruptionControl), "DisruptionControl inferred");
    }

    // =========================================================================
    // 1. KingsbaneWeapon
    // =========================================================================

    public static void TestKingsbaneEquipsWeaponBeforeCastingWeaponBuff()
    {
        var deck = new[] { "LOOT_542", "LOOT_033", "CS2_074", "ICC_221", "ICC_233" };
        var plan = BuildPlan("test-kingsbane", deck);
        var g = MakeGame(CardClass.ROGUE, CardClass.MAGE, mana: 2, turn: 2);
        var kb = Hand(g, "LOOT_542");
        var poison = Hand(g, "CS2_074");

        var root = View(g);
        var eqAction = root.Actions.Single(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == kb.Id);
        Check(DeckPlaybook.ActionOrderBonus(root.Facts, eqAction, plan.Playbook) >= 20,
            "Kingsbane equip receives positive ActionOrderBonus");

        var result = Plan(g, plan);
        int kbIdx = PlayIndex(result, kb);
        int poisonIdx = PlayIndex(result, poison);
        Check(kbIdx >= 0 && poisonIdx > kbIdx,
            "TurnPlanner equips Kingsbane before casting Deadly Poison: " + Describe(result));
    }

    public static void TestKingsbaneTutorsWeaponBeforeBuffingBasicDagger()
    {
        var deck = new[] { "LOOT_542", "LOOT_033", "CS2_074", "ICC_221", "TRL_124", "ETC_418" };
        var plan = BuildPlan("test-kingsbane-tutor", deck);
        var g = MakeGame(CardClass.ROGUE, CardClass.MAGE, keepInOwnDeck: new[] { "LOOT_542" }, mana: 3, turn: 3);
        Equip(g, "CS2_082");
        var shiny = Hand(g, "LOOT_033");
        var poison = Hand(g, "CS2_074");

        var root = View(g);
        Check(root.Facts.OwnDeckKnowledge.ContainsKey("LOOT_542"), "fixture: OwnDeckKnowledge knows Kingsbane is in deck");
        var tutorAction = root.Actions.Single(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == shiny.Id);
        var buffAction = root.Actions.Single(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == poison.Id);
        Check(DeckPlaybook.ActionOrderBonus(root.Facts, tutorAction, plan.Playbook) >
              DeckPlaybook.ActionOrderBonus(root.Facts, buffAction, plan.Playbook),
            "tutoring Kingsbane outranks buffing basic dagger in ActionOrderBonus");

        var result = Plan(g, plan);
        int shinyIdx = PlayIndex(result, shiny);
        int poisonIdx = PlayIndex(result, poison);
        Check(shinyIdx >= 0, "TurnPlanner plays Cavern Shinyfinder to tutor Kingsbane: " + Describe(result));
        Check(poisonIdx < 0 || poisonIdx > shinyIdx,
            "TurnPlanner does not cast Deadly Poison on basic dagger before tutoring Kingsbane: " + Describe(result));
    }

    public static void TestKingsbaneConservesOneDurabilityBuffedWeaponWhenHoldingBuffsWithoutTutor()
    {
        var deck = new[] { "LOOT_542", "LOOT_033", "CS2_074", "ICC_221", "ICC_233" };
        var plan = BuildPlan("test-kingsbane-conserve", deck);

        // Non-lethal: 5/1 Kingsbane equipped, holding buffs, no tutor, enemy at 20 HP.
        var g = MakeGame(CardClass.ROGUE, CardClass.MAGE, mana: 0, turn: 6, ownLife: 28, enemyLife: 20);
        Equip(g, "LOOT_542", attack: 5, durability: 1);
        Hand(g, "CS2_074");
        Hand(g, "ICC_221");

        var result = Plan(g, plan);
        Check(!result.Line.Any(a => a.Type == PlayerTaskType.HERO_ATTACK),
            "conserves 5/1 buffed Kingsbane when holding buffs and no tutor on non-lethal: " + Describe(result));

        // Lethal override: enemy at 5 HP -> must swing to win!
        var lethalGame = MakeGame(CardClass.ROGUE, CardClass.MAGE, mana: 0, turn: 6, ownLife: 28, enemyLife: 5);
        Equip(lethalGame, "LOOT_542", attack: 5, durability: 1);
        Hand(lethalGame, "CS2_074");
        Hand(lethalGame, "ICC_221");

        var lethalDecision = Decide(lethalGame, plan);
        Check(lethalDecision.Action.Type == PlayerTaskType.HERO_ATTACK && lethalDecision.Action.Target == lethalGame.Player2.Hero.Id,
            "swings 5/1 Kingsbane when it is lethal: " + lethalDecision.Action);
    }

    public static void TestKingsbaneAwardsHoldBonusForBuffsWhileWeaponInDeck()
    {
        var deck = new[] { "LOOT_542", "LOOT_033", "CS2_074", "ICC_221" };
        var plan = BuildPlan("test-kingsbane-hold-buff", deck);
        var g = MakeGame(CardClass.ROGUE, CardClass.MAGE, keepInOwnDeck: new[] { "LOOT_542" }, mana: 1, turn: 3);
        Equip(g, "CS2_082");
        var poison = Hand(g, "CS2_074");
        Hand(g, "ICC_221");

        double holdScore = PlaybookOnlyScore(g, plan);
        var root = View(g);
        var afterBuff = root.Apply(root.Actions.Single(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == poison.Id));
        var on = new DeckPlanEvaluator(plan) { ArchetypePlaybooks = true };
        var off = new DeckPlanEvaluator(plan) { ArchetypePlaybooks = false };
        double afterPb = afterBuff.Evaluate(on) - afterBuff.Evaluate(off);

        Check(holdScore > afterPb,
            "holding weapon buff while Kingsbane is in deck scores higher playbook bonus: " + holdScore + " vs " + afterPb);

        var result = Plan(g, plan);
        Check(!Plays(result, poison),
            "TurnPlanner holds Deadly Poison instead of spending it on basic dagger while Kingsbane is in deck: " + Describe(result));
    }

    // =========================================================================
    // 2. Combo / OTK / Spell Chains
    // =========================================================================

    public static void TestShudderwockHeldBeforePrerequisitesPlayed()
    {
        var deck = new[] { "GIL_820", "LOOT_358", "CFM_668", "TSC_960", "FP1_030", "AV_255", "RLK_222" };
        var plan = BuildPlan("test-shudder-hold", deck, isCombo: true);
        var g = MakeGame(CardClass.SHAMAN, CardClass.MAGE, mana: 9, turn: 9);
        var shudder = Hand(g, "GIL_820");

        double pbBonus = PlaybookOnlyScore(g, plan);
        Check(pbBonus >= 13.5, "holding Shudderwock before prerequisites awards +14 bonus: " + pbBonus);

        var result = Plan(g, plan);
        Check(!Plays(result, shudder),
            "TurnPlanner holds Shudderwock before bounce/copy/payoff prerequisites are played: " + Describe(result));

        // ICC_466 (Saronite Chain Gang), BAR_860 (Firemancer Flurgl), and TTN_800 (Golganneth) are NOT self-copy/Battlecry payoffs.
        Check(!DeckPlaybook.IsShudderReady(new[] { "ICC_466", "BAR_860", "TTN_800" }),
            "ICC_466 + BAR_860 + TTN_800 must NOT satisfy shudderReady");
        // Three payoffs with zero bounce and zero copy must NOT satisfy shudderReady either.
        Check(!DeckPlaybook.IsShudderReady(new[] { "FP1_030", "AV_255", "RLK_222" }),
            "3 payoffs without any bounce or self-copy must NOT satisfy shudderReady");
        // Verified copy + bounce or bounce + payoff or copy + payoff satisfy shudderReady.
        Check(DeckPlaybook.IsShudderReady(new[] { "CFM_668", "LOOT_358" }),
            "CFM_668 + LOOT_358 satisfies shudderReady");
        Check(DeckPlaybook.IsShudderReady(new[] { "TSC_960", "FP1_030" }),
            "TSC_960 + FP1_030 satisfies shudderReady");
        Check(DeckPlaybook.IsShudderReady(new[] { "LOOT_358", "FP1_030" }),
            "LOOT_358 + FP1_030 satisfies shudderReady");
    }

    public static void TestShudderwockPlayedAfterGrumbleAndPayoffPrerequisites()
    {
        var deck = new[] { "GIL_820", "LOOT_358", "CFM_668", "TSC_960", "FP1_030" };
        var plan = BuildPlan("test-shudder-play", deck, isCombo: true);
        // Find a deterministic seed where Shudderwock replays CFM_668 before LOOT_358 so we also prove the discounted return loop!
        Game g = null;
        IPlayable shudder = null;
        for (int s = 1; s <= 25; s++)
        {
            var probe = MakeGame(CardClass.SHAMAN, CardClass.MAGE, mana: 10, turn: 9, seed: s);
            ExecutePlay(probe, Hand(probe, "CFM_668"));
            probe.Player1.UsedMana = 0;
            ExecutePlay(probe, Hand(probe, "LOOT_358"));
            probe.Player1.UsedMana = 0;
            ExecutePlay(probe, Hand(probe, "FP1_030"));
            foreach (var m in probe.Player1.BoardZone.ToArray()) { probe.Player1.BoardZone.Remove(m); probe.Player1.SetasideZone.Add(m); }
            foreach (var c in probe.Player1.HandZone.ToArray()) { probe.Player1.HandZone.Remove(c); probe.Player1.SetasideZone.Add(c); }
            probe.Turn = 10;
            probe.Player1.BaseMana = 9;
            probe.Player1.UsedMana = 0;
            var sh = Hand(probe, "GIL_820");
            var probeCopy = probe.CloneExact();
            var shCopy = probeCopy.Player1.HandZone.Single(c => c.Card.Id == "GIL_820");
            ExecutePlay(probeCopy, shCopy);
            if (probeCopy.Player1.HandZone.Any(c => c.Card.Id == "GIL_820" && c.Cost == 1))
            {
                g = probe;
                shudder = sh;
                break;
            }
        }
        Check(g != null && shudder != null, "fixture: found deterministic seed where CFM_668 + LOOT_358 returns 1-cost Shudderwock");

        var root = View(g);
        Check(root.Facts.Own.PlayedCardIds.Contains("CFM_668")
              && root.Facts.Own.PlayedCardIds.Contains("LOOT_358")
              && root.Facts.Own.PlayedCardIds.Contains("FP1_030"),
            "fixture: PlayedCardIds contains Doppelgangster, Grumble, and Loatheb");

        var result = Plan(g, plan);
        Check(Plays(result, shudder),
            "TurnPlanner plays Shudderwock once self-copy + bounce + payoff prerequisites are played: " + Describe(result));

        ExecutePlay(g, shudder);
        Check(g.Player1.HandZone.Any(c => c.Card.Id == "GIL_820" && c.Cost == 1),
            "executing planned Shudderwock returns a 1-cost Shudderwock copy to hand for the loop");
    }

    public static void TestHolyWrathHeldWhenDeckUnordered()
    {
        var deck = new[] { "EX1_365", "MAW_016", "GDB_142", "TRL_300" };
        var plan = BuildPlan("test-holywrath-hold", deck, isCombo: true);
        var g = MakeGame(CardClass.PALADIN, CardClass.MAGE,
            keepInOwnDeck: new[] { "GDB_142", "TRL_300", "CS2_231", "CS2_231", "CS2_231", "CS2_231" },
            mana: 5, turn: 5);
        Board(g, false, "CS2_182"); // enemy 4/5 minion (valid target)
        var hw = Hand(g, "EX1_365");

        var root = View(g);
        Check(!root.Facts.Own.DeckOrderedHighToLow && root.Facts.Own.DeckCount > 2,
            "fixture: deck is unordered with >2 cards");
        Check(PlaybookOnlyScore(g, plan) >= 13.5, "holding unordered Holy Wrath awards +14 bonus");

        var result = Plan(g, plan);
        Check(!Plays(result, hw),
            "TurnPlanner holds unordered Holy Wrath instead of firing blind: " + Describe(result));
    }

    public static void TestHolyWrathSequencesOrderInTheCourtBeforeHolyWrath()
    {
        var deck = new[] { "EX1_365", "MAW_016", "GDB_142", "TRL_300" };
        var plan = BuildPlan("test-holywrath-combo", deck, isCombo: true);
        // MAW_016 (2 mana) orders deck high-to-low and draws top card (GDB_142, 100 cost), leaving TRL_300 (25 cost) on top.
        // EX1_365 (5 mana) draws TRL_300 and deals 25 damage (minion-targeted in current engine rules).
        var g = MakeGame(CardClass.PALADIN, CardClass.MAGE,
            keepInOwnDeck: new[] { "TRL_300", "GDB_142" }, mana: 7, turn: 7);
        var giant = Board(g, false, "EX1_572"); // 4/12 enemy Ysera
        var order = Hand(g, "MAW_016");
        var hw = Hand(g, "EX1_365");

        var root = View(g);
        var orderAct = root.Actions.Single(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == order.Id);
        var hwAct = root.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == hw.Id);
        Check(DeckPlaybook.ActionOrderBonus(root.Facts, orderAct, plan.Playbook) >= 20,
            "Order in the Court receives strong positive ordering bonus when paired with Holy Wrath");
        Check(DeckPlaybook.ActionOrderBonus(root.Facts, hwAct, plan.Playbook) <= -15,
            "Unordered Holy Wrath receives negative ordering bonus");

        var result = Plan(g, plan);
        int orderIdx = PlayIndex(result, order);
        int hwIdx = PlayIndex(result, hw);
        Check(orderIdx >= 0 && hwIdx > orderIdx,
            "TurnPlanner sequences Order in the Court BEFORE Holy Wrath: " + Describe(result));
        Check(result.Line[hwIdx].Target == giant.Id,
            "Ordered Holy Wrath targets the 4/12 enemy threat: " + Describe(result));
    }

    public static void TestWaygateHoldsTimeWarpOnEmptyBoard()
    {
        var deck = new[] { "UNG_028", "SCH_352", "EX1_608", "DAL_603", "EX1_295" };
        var plan = BuildPlan("test-waygate-timewarp", deck, isCombo: true);

        var emptyGame = MakeGame(CardClass.MAGE, CardClass.WARRIOR, mana: 5, turn: 7);
        var twEmpty = Hand(emptyGame, "UNG_028t");
        Check(PlaybookOnlyScore(emptyGame, plan) >= 13.5, "holding Time Warp on empty board awards +14 bonus");
        var emptyResult = Plan(emptyGame, plan);
        Check(!Plays(emptyResult, twEmpty),
            "TurnPlanner holds Time Warp on empty board without finisher: " + Describe(emptyResult));
    }

    public static void TestWaygateCastsTimeWarpWithStrongBoard()
    {
        var deck = new[] { "UNG_028", "SCH_352", "EX1_608", "DAL_603", "EX1_295" };
        var plan = BuildPlan("test-waygate-timewarp-cast", deck, isCombo: true);

        var boardGame = MakeGame(CardClass.MAGE, CardClass.WARRIOR, mana: 5, turn: 7, enemyLife: 20);
        Board(boardGame, true, "CS2_200", ready: true); // 6/7
        Board(boardGame, true, "CS2_200", ready: true); // 6/7 (12 total attack -> lethal across extra turn)
        var twBoard = Hand(boardGame, "UNG_028t");
        Check(PlaybookOnlyScore(boardGame, plan) < 1.0,
            "Time Warp hold bonus drops with strong own board: " + PlaybookOnlyScore(boardGame, plan));
        var boardResult = Plan(boardGame, plan);
        Check(Plays(boardResult, twBoard),
            "TurnPlanner casts Time Warp with strong board follow-up: " + Describe(boardResult));
    }

    public static void TestWaygateHoldsPotionOfIllusionWithoutHighValueTarget()
    {
        var deck = new[] { "UNG_028", "SCH_352", "RLK_803", "EX1_608", "EX1_295" };
        var plan = BuildPlan("test-waygate-potion", deck, isCombo: true);

        // Part A: only a 1/1 Wisp on board -> hold Potion of Illusion.
        var weakGame = MakeGame(CardClass.MAGE, CardClass.WARRIOR, mana: 4, turn: 6);
        Board(weakGame, true, "CS2_231");
        var potionWeak = Hand(weakGame, "SCH_352");
        Check(PlaybookOnlyScore(weakGame, plan) >= 8.0, "holding Potion without high-value target awards +8.5 bonus");
        var weakResult = Plan(weakGame, plan);
        Check(!Plays(weakResult, potionWeak),
            "TurnPlanner holds Potion of Illusion when only a 1/1 Wisp is on board: " + Describe(weakResult));

        // Part B: high-value minion (RLK_803 Rommath) on board -> hold bonus drops and TurnPlanner plays Potion.
        var goodGame = MakeGame(CardClass.MAGE, CardClass.WARRIOR, mana: 4, turn: 8);
        Board(goodGame, true, "RLK_803");
        var potionGood = Hand(goodGame, "SCH_352");
        Check(PlaybookOnlyScore(goodGame, plan) < 1.0,
            "Potion hold bonus drops with Rommath on board: " + PlaybookOnlyScore(goodGame, plan));
        var goodResult = Plan(goodGame, plan);
        Check(Plays(goodResult, potionGood),
            "TurnPlanner plays Potion of Illusion to copy high-value Rommath: " + Describe(goodResult));
    }

    public static void TestKaelthasSequencesCheapCheapExpensiveSpellChain()
    {
        var deck = new[] { "BT_255", "EX1_169", "CS2_008", "ICC_085" };
        var plan = BuildPlan("test-kaelthas", deck, isCombo: true);
        // Keep turn = 1 (matching HistoryFacts.ThisTurn after StartGame) so Kael'thas's restless aura counts casts this turn.
        // Play Kael'thas authentically so his aura registers, then reset mana to 1: two 0-cost Moonfires unlock 10-cost ICC_085!
        var g = MakeGame(CardClass.DRUID, CardClass.WARRIOR, mana: 10, turn: 1, ownLife: 24, enemyLife: 25);
        ExecutePlay(g, Hand(g, "BT_255"));
        g.Player1.BaseMana = 1;
        g.Player1.UsedMana = 0;
        var m1 = Hand(g, "CS2_008");  // 0-cost Moonfire
        var m2 = Hand(g, "CS2_008");  // 0-cost Moonfire
        var big = Hand(g, "ICC_085"); // 10-cost Ultimate Infestation (costs 1 as 3rd spell)

        var result = Plan(g, plan);
        int i1 = PlayIndex(result, m1);
        int i2 = PlayIndex(result, m2);
        int iBig = PlayIndex(result, big);
        Check(i1 >= 0 && i2 >= 0 && iBig >= 0,
            "TurnPlanner chains two cheap spells into discounted Ultimate Infestation with Kael'thas: " + Describe(result));
        Check(i1 < iBig && i2 < iBig,
            "both cheap spells precede the expensive 3rd spell: " + Describe(result));
    }

    public static void TestArannaHeldWithFullDeckAndNoSelfDamage()
    {
        var deck = new[] { "VAC_501", "SW_039", "VAC_419", "VAC_404" };
        var plan = BuildPlan("test-aranna-hold", deck, isCombo: true);

        var earlyGame = MakeGame(CardClass.DEMONHUNTER, CardClass.WARRIOR, mana: 5, turn: 5, ownLife: 28, enemyLife: 28);
        var arannaEarly = Hand(earlyGame, "VAC_501");
        Check(PlaybookOnlyScore(earlyGame, plan) >= 5.5,
            "holding Aranna with full deck and no self-damage pair awards +6.0 bonus: " + PlaybookOnlyScore(earlyGame, plan));
        var earlyResult = Plan(earlyGame, plan);
        Check(!Plays(earlyResult, arannaEarly),
            "TurnPlanner holds Aranna when deck is full and no self-damage follow-up fits: " + Describe(earlyResult));
    }

    public static void TestArannaPlayedOnFatigueTurnWithSelfDamage()
    {
        var deck = new[] { "VAC_501", "SW_039", "VAC_419", "VAC_404" };
        var plan = BuildPlan("test-aranna-play", deck, isCombo: true);

        var fatigueGame = MakeGame(CardClass.DEMONHUNTER, CardClass.WARRIOR, mana: 7, turn: 9, ownLife: 20, enemyLife: 12);
        TrimDeckTo(fatigueGame, true, "CS2_231");
        var arannaLate = Hand(fatigueGame, "VAC_501");
        var acu = Hand(fatigueGame, "VAC_419");
        var lateResult = Plan(fatigueGame, plan);
        int aIdx = PlayIndex(lateResult, arannaLate);
        int sIdx = PlayIndex(lateResult, acu);
        Check(aIdx >= 0 && sIdx > aIdx,
            "TurnPlanner plays Aranna followed by Acupuncture on fatigue/self-damage turn: " + Describe(lateResult));
    }

    public static void TestMillFatigueHoldsColdlightWithoutPairAndPlaysWithFullEnemyHandOrPair()
    {
        var deck = new[] { "EX1_050", "EX1_144", "BRM_007", "NEW1_004", "LOE_077" };
        var plan = BuildPlan("test-mill", deck, isCombo: true);

        // Part A: opponent has 2 cards in hand, 10+ in deck, no bounce/Brann -> hold Coldlight Oracle.
        var holdGame = MakeGame(CardClass.ROGUE, CardClass.WARRIOR, mana: 3, turn: 4);
        EnemyHand(holdGame, "CS2_182");
        EnemyHand(holdGame, "CS2_120");
        var coldlightHold = Hand(holdGame, "EX1_050");
        Check(PlaybookOnlyScore(holdGame, plan) >= 7.0,
            "holding lone Coldlight against small enemy hand awards +7.5 bonus");
        var holdResult = Plan(holdGame, plan);
        Check(!Plays(holdResult, coldlightHold),
            "TurnPlanner holds lone Coldlight Oracle against small enemy hand: " + Describe(holdResult));

        // Part B: opponent has 9 cards in hand (full/milling) -> hold bonus drops and TurnPlanner plays Coldlight.
        var fullHandGame = MakeGame(CardClass.ROGUE, CardClass.WARRIOR, mana: 3, turn: 6);
        for (int i = 0; i < 9; i++) EnemyHand(fullHandGame, "CS2_182");
        var coldlightMill = Hand(fullHandGame, "EX1_050");
        Check(PlaybookOnlyScore(fullHandGame, plan) < 1.0,
            "Coldlight hold bonus drops against 9-card enemy hand: " + PlaybookOnlyScore(fullHandGame, plan));
        var millResult = Plan(fullHandGame, plan);
        Check(Plays(millResult, coldlightMill),
            "TurnPlanner plays Coldlight Oracle to mill a 9-card enemy hand: " + Describe(millResult));

        // Part C: paired with EX1_144 Shadowstep (with a high friendly minion so DisruptionControl bounce hold is inactive) -> Mill hold bonus drops.
        var pairGame = MakeGame(CardClass.ROGUE, CardClass.WARRIOR, mana: 4, turn: 5);
        Board(pairGame, true, "CS2_182");
        EnemyHand(pairGame, "CS2_182");
        Hand(pairGame, "EX1_050");
        Hand(pairGame, "EX1_144");
        Check(PlaybookOnlyScore(pairGame, plan) < 1.0,
            "Coldlight hold bonus drops when paired with Shadowstep: " + PlaybookOnlyScore(pairGame, plan));
    }

    public static void TestDemonSeedPlaysBlightbornTamsinPromptly()
    {
        var deck = new[] { "SW_091", "GDB_125", "LOOT_014", "EX1_302", "CS2_062" };
        var plan = BuildPlan("test-demonseed-tamsin", deck, isCombo: true);
        var g = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 5, turn: 6, ownLife: 24, enemyLife: 26);
        var tamsin = Hand(g, "SW_091t4");

        // Holding playable Blightborn Tamsin has a negative playbook score (-5.0) while active aura awards +12.0.
        Check(PlaybookOnlyScore(g, plan) <= -4.5,
            "holding playable Blightborn Tamsin incurs urgency penalty: " + PlaybookOnlyScore(g, plan));

        var decision = Decide(g, plan);
        Check(decision.Action.Type == PlayerTaskType.PLAY_CARD && decision.Action.Source == tamsin.Id,
            "GoldenPilot immediately plays Blightborn Tamsin: " + decision.Action);
    }

    public static void TestDemonSeedHoldsHealthstoneWhenHealthy()
    {
        var deck = new[] { "SW_091", "GDB_125", "LOOT_014", "EX1_302", "CS2_062" };
        var plan = BuildPlan("test-demonseed-stone", deck, isCombo: true);
        var g = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 1, turn: 2, ownLife: 30, enemyLife: 30);
        var stone = Hand(g, "GDB_125"); // 0-mana Healthstone

        Check(PlaybookOnlyScore(g, plan) >= 6.0,
            "holding Healthstone at full life awards +6.5 bonus: " + PlaybookOnlyScore(g, plan));
        var result = Plan(g, plan);
        Check(!Plays(result, stone),
            "TurnPlanner holds 0-mana Healthstone when healthy: " + Describe(result));
    }

    public static void TestDemonSeedProgressesQuestSafelyWithHealthstoneInHand()
    {
        var deck = new[] { "SW_091", "GDB_125", "LOOT_014", "EX1_302", "CS2_062" };
        var plan = BuildPlan("test-demonseed-progress", deck, isCombo: true);
        var g = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 1, turn: 2, ownLife: 30, enemyLife: 30);
        Entity.FromCard(g.Player1, Cards.FromId("SW_091"), zone: g.Player1.SecretZone);
        var kobold = Hand(g, "LOOT_014"); // 1-mana 2/1 draw + 2 self-damage (progresses SW_091)
        var stone = Hand(g, "GDB_125");   // 0-mana Healthstone

        var result = Plan(g, plan);
        Check(Plays(result, kobold),
            "TurnPlanner plays Kobold Librarian to safely progress The Demon Seed even while holding Healthstone at 30 HP: " + Describe(result));
        Check(!Plays(result, stone),
            "TurnPlanner still holds Healthstone when healthy (ownLife > 18): " + Describe(result));
    }

    // =========================================================================
    // 3. DiscardSynergy
    // =========================================================================

    public static void TestDiscardPlaysMalchezaarsImpBeforeDiscardSpell()
    {
        var deck = new[] { "KAR_089", "EX1_308", "BT_300", "BT_301", "RLK_534", "AT_022", "KAR_205" };
        var plan = BuildPlan("test-discard-imp", deck, isAggro: true);
        int mana = Cards.FromId("KAR_089").Cost + Cards.FromId("EX1_308").Cost;
        var g = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: mana, turn: 3, ownLife: 28, enemyLife: 24);
        Board(g, false, "CS2_182"); // enemy 4/5 -> damage to 4/4 so Soulfire cleanly removes a real threat
        g.Player2.BoardZone[0].Damage = 1;
        var imp = Hand(g, "KAR_089");
        var soulfire = Hand(g, "EX1_308");
        Hand(g, "BT_300"); // Hand of Gul'dan (discard payoff)

        var root = View(g);
        var impAct = root.Actions.Single(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == imp.Id);
        Check(DeckPlaybook.ActionOrderBonus(root.Facts, impAct, plan.Playbook) >= 18,
            "Malchezaar's Imp receives setup ordering bonus when holding discard enabler");

        var result = Plan(g, plan);
        int impIdx = PlayIndex(result, imp);
        int sfIdx = PlayIndex(result, soulfire);
        Check(impIdx >= 0 && sfIdx > impIdx,
            "TurnPlanner plays Malchezaar's Imp BEFORE casting Soulfire: " + Describe(result));
    }

    public static void TestDiscardPlaysEnablerWithPayoffInsteadOfOffPlanHardCast()
    {
        var deck = new[] { "KAR_089", "EX1_308", "BT_300", "BT_301", "RLK_534", "AT_022", "KAR_205" };
        var plan = BuildPlan("test-discard-enabler", deck, isAggro: true);

        // 4 mana: Nightshade Matron (4 mana, discards highest-cost card -> BT_300 Hand of Gul'dan draws 3!)
        // vs hard-casting Fist of Jaraxxus (4 mana) or Silverware Golem (3 mana) off-plan.
        var g = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 4, turn: 4, ownLife: 28, enemyLife: 24);
        var matron = Hand(g, "BT_301");   // 4-cost 5/5 Rush, discards highest-cost card
        Hand(g, "BT_300");                // 6-cost Hand of Gul'dan (discarded -> draw 3!)
        var fist = Hand(g, "AT_022");     // 4-cost Fist of Jaraxxus (off-plan hard cast)
        var golem = Hand(g, "KAR_205");   // 3-cost Silverware Golem (off-plan hard cast)

        var result = Plan(g, plan);
        Check(Plays(result, matron) && !Plays(result, fist) && !Plays(result, golem),
            "TurnPlanner plays Nightshade Matron to discard Hand of Gul'dan rather than hard-casting Fist/Golem: " + Describe(result));

        // Also verify RLK_534 Soul Barrage (5-cost) discarded by BT_301 Nightshade Matron beats hard-casting AT_022 / KAR_205.
        var g2 = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 4, turn: 4, ownLife: 28, enemyLife: 24);
        var matron2 = Hand(g2, "BT_301");
        Hand(g2, "RLK_534");              // 5-cost Soul Barrage (discarded -> deals 6!)
        var fist2 = Hand(g2, "AT_022");
        var golem2 = Hand(g2, "KAR_205");

        var result2 = Plan(g2, plan);
        Check(Plays(result2, matron2) && !Plays(result2, fist2) && !Plays(result2, golem2),
            "TurnPlanner plays Nightshade Matron to discard Soul Barrage rather than hard-casting Fist/Golem: " + Describe(result2));
    }

    public static void TestDiscardWondersReprintClassifications()
    {
        var pb = DeckPlaybook.Infer(new[] { "KAR_089", "BT_300", "WON_100", "WON_105", "WON_096" }, isAggro: true);
        Check(pb.Has(PlaybookKind.DiscardSynergy), "DiscardSynergy inferred with KAR_089 + BT_300 + WON_100");
        Check(pb.IsDiscardEnabler("WON_100") && !pb.IsDiscardPayoff("WON_100"),
            "WON_100 (Dark Bargain) is a discard enabler, NOT a payoff");
        Check(!pb.IsDiscardEnabler("WON_105") && !pb.IsDiscardPayoff("WON_105"),
            "WON_105 (Cho'gall) is neither a discard enabler nor a payoff");
        Check(!pb.IsDiscardEnabler("WON_096") && !pb.IsDiscardPayoff("WON_096") && !pb.IsKeyEngine("WON_096"),
            "WON_096 (Dark Peddler) is not a discard enabler, payoff, or key discard engine");

        // WON_096 on board must NOT receive the persistent discard engine bonus, while AT_021 (Tiny Knight of Evil) DOES.
        var plan = BuildPlan("test-discard-won096", new[] { "KAR_089", "BT_300", "EX1_308", "AT_021", "WON_096" });
        var baseGame = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 3, turn: 4);
        Hand(baseGame, "EX1_308");
        double basePb = PlaybookOnlyScore(baseGame, plan);

        var peddlerGame = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 3, turn: 4);
        Board(peddlerGame, true, "WON_096");
        Hand(peddlerGame, "EX1_308");
        double peddlerPb = PlaybookOnlyScore(peddlerGame, plan);
        Check(Math.Abs(peddlerPb - basePb) < 0.01,
            "WON_096 (Dark Peddler) on board awards no discard engine bonus: " + peddlerPb + " vs " + basePb);

        var knightGame = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 3, turn: 4);
        Board(knightGame, true, "AT_021");
        Hand(knightGame, "EX1_308");
        double knightPb = PlaybookOnlyScore(knightGame, plan);
        Check(knightPb >= basePb + 3.0,
            "AT_021 (Tiny Knight of Evil) on board still awards +3.5 discard engine bonus: " + knightPb + " vs " + basePb);
    }

    // =========================================================================
    // 4. FaceClockAggro (2-turn face-clock)
    // =========================================================================

    public static void TestFaceClockAggroGoesFaceOnTwoTurnClockInsteadOfValueTrading()
    {
        var deck = new[] { "TSC_086", "CFM_637", "DRG_056", "CS2_146", "AT_029", "CS2_073" };
        var plan = BuildPlan("test-faceclock-face", deck, isAggro: true);
        // Enemy at 12 HP, own hero healthy (26 HP). Own board has 5/4 + 4/4 ready + 3/2 weapon = 12 damage on board/weapon
        // -> well inside 2-turn face clock; enemy has a non-Taunt 4/4 that trading into would waste face damage.
        var g = MakeGame(CardClass.ROGUE, CardClass.MAGE, mana: 0, turn: 5, ownLife: 26, enemyLife: 12);
        var a1 = Board(g, true, "CS2_182", ready: true); // 4/5
        var a2 = Board(g, true, "CS2_182", ready: true); // 4/5
        Equip(g, "TSC_086", attack: 2, durability: 2);
        Board(g, false, "CS2_182"); // enemy non-Taunt 4/5

        var eval = new DeckPlanEvaluator(plan);
        var facts = View(g).Facts;
        double reach = eval.EstimateTwoTurnReach(facts.Own, facts.Opponent, facts.Own.Hand, false);
        Check(reach >= facts.Opponent.EffectiveLife,
            "fixture: enemy life is within 2-turn reach: reach=" + reach + " life=" + facts.Opponent.EffectiveLife);

        var result = Plan(g, plan);
        bool a1Face = result.Line.Any(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Source == a1.Id && a.Target == g.Player2.Hero.Id);
        bool a2Face = result.Line.Any(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Source == a2.Id && a.Target == g.Player2.Hero.Id);
        Check(a1Face && a2Face,
            "FaceClockAggro sends both attackers face on a 2-turn clock instead of value-trading: " + Describe(result));
    }

    public static void TestFaceClockAggroTradesWhenOpponentHasLethalOnBoard()
    {
        var deck = new[] { "TSC_086", "CFM_637", "DRG_056", "CS2_146", "AT_029" };
        var plan = BuildPlan("test-faceclock-survival", deck, isAggro: true);
        // Own hero at 6 HP; enemy has a 7/4 non-Taunt threat (immediate lethal next turn!) and enemy hero is at 18 HP.
        var g = MakeGame(CardClass.ROGUE, CardClass.MAGE, mana: 0, turn: 6, ownLife: 6, enemyLife: 18);
        var attacker = Board(g, true, "CS2_182", ready: true); // 4/5 ready
        var threat = Board(g, false, "CS2_186"); // War Golem 7/7 -> damage to 7/4 so our 4/5 kills it cleanly
        threat.Damage = 3;

        var result = Plan(g, plan);
        Check(result.Line.Any(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Source == attacker.Id && a.Target == threat.Id),
            "FaceClockAggro trades into opponent's lethal board threat instead of ignoring survival: " + Describe(result));
    }

    public static void TestFaceClockAggroAccountsForTauntBlockingFace()
    {
        var deck = new[] { "TSC_086", "CFM_637", "DRG_056", "CS2_146", "AT_029" };
        var plan = BuildPlan("test-faceclock-taunt", deck, isAggro: true);
        var g = MakeGame(CardClass.ROGUE, CardClass.MAGE, mana: 0, turn: 5, ownLife: 24, enemyLife: 10);
        var a1 = Board(g, true, "CS2_182", ready: true); // 4/5
        var a2 = Board(g, true, "CS2_182", ready: true); // 4/5
        var taunt = Board(g, false, "CS2_179"); // 3/5 Taunt Sen'jin Shieldmasta
        taunt.Damage = 1; // 3/4 Taunt so one 4/5 clears it and the other goes face

        var eval = new DeckPlanEvaluator(plan);
        var withTaunt = View(g).Facts;
        double reachWithTaunt = eval.EstimateTwoTurnReach(withTaunt.Own, withTaunt.Opponent, withTaunt.Own.Hand, false);

        var gNoTaunt = g.CloneExact();
        foreach (var m in gNoTaunt.Player2.BoardZone.ToArray())
        {
            gNoTaunt.Player2.BoardZone.Remove(m);
            gNoTaunt.Player2.SetasideZone.Add(m);
        }
        var noTaunt = View(gNoTaunt).Facts;
        double reachNoTaunt = eval.EstimateTwoTurnReach(noTaunt.Own, noTaunt.Opponent, noTaunt.Own.Hand, false);

        Check(reachWithTaunt < reachNoTaunt,
            "EstimateTwoTurnReach subtracts enemy Taunt health: " + reachWithTaunt + " vs " + reachNoTaunt);

        var result = Plan(g, plan);
        bool clearsTaunt = result.Line.Any(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Target == taunt.Id);
        bool pushesFace = result.Line.Any(a => a.Type == PlayerTaskType.MINION_ATTACK && a.Target == g.Player2.Hero.Id);
        Check(clearsTaunt && pushesFace,
            "FaceClockAggro clears Taunt blocker and sends remaining attacker face: " + Describe(result));
    }

    public static void TestFaceClockAggroRoutesAllAttacksThroughTauntAndBudgetsHeroPowerMana()
    {
        var deck = new[] { "TSC_086", "CFM_637", "DRG_056", "CS2_146", "AT_029" };
        var plan = BuildPlan("test-faceclock-reach-budget", deck, isAggro: true);
        var eval = new DeckPlanEvaluator(plan);

        // 1. Weapon swings + Charge minions + weapon buffs must route through Taunt, while face burn bypasses Taunt.
        var gTaunt = MakeGame(CardClass.ROGUE, CardClass.WARRIOR, mana: 5, turn: 5, ownLife: 24, enemyLife: 12);
        Equip(gTaunt, "TSC_086", attack: 3, durability: 2); // 6 attack over 2 swings
        Hand(gTaunt, "CS2_124"); // Wolfrider: 3 mana, 3 Charge
        Hand(gTaunt, "CS2_074"); // Deadly Poison: 1 mana, +2 weapon buff
        Board(gTaunt, false, "CS2_179"); // 3/5 Taunt -> blocks 5 attack damage
        var fTaunt = View(gTaunt).Facts;
        double reachWithTaunt = eval.EstimateTwoTurnReach(fTaunt.Own, fTaunt.Opponent, fTaunt.Own.Hand, false);
        // Total attack = 6 (weapon 2 swings) + 3 (Wolfrider) + 2 (Deadly Poison) = 11; Taunt absorbs 5 -> 6 face reach.
        Check(Math.Abs(reachWithTaunt - 6.0) < 0.01,
            "weapon swings + Charge + weapon buff route through 5-HP Taunt (expected 6, got " + reachWithTaunt + ")");

        // Adding a 4-mana 6-dmg burn spell (CS2_029 Fireball) with nextMana=6 bypasses Taunt (6 burn + max(0, 6+2-5)=3 attack = 9).
        var gBurn = MakeGame(CardClass.ROGUE, CardClass.WARRIOR, mana: 5, turn: 5, ownLife: 24, enemyLife: 12);
        Equip(gBurn, "TSC_086", attack: 3, durability: 2);
        Hand(gBurn, "CS2_029"); // 4 mana, 6 burn (bypasses Taunt)
        Hand(gBurn, "CS2_074"); // 1 mana, +2 weapon buff
        Board(gBurn, false, "CS2_179"); // 3/5 Taunt
        var fBurn = View(gBurn).Facts;
        double reachBurn = eval.EstimateTwoTurnReach(fBurn.Own, fBurn.Opponent, fBurn.Own.Hand, false);
        Check(Math.Abs(reachBurn - 9.0) < 0.01,
            "burn spell bypasses Taunt while weapon + buff route through Taunt (expected 9, got " + reachBurn + ")");

        // 2. Hero power mana is budgeted alongside hand burn (Hunter Steady Shot: 2 mana, 2 dmg).
        var gTight = MakeGame(CardClass.HUNTER, CardClass.WARRIOR, mana: 3, turn: 3, ownLife: 24, enemyLife: 12, exhaustHeroPower: false);
        Hand(gTight, "CS2_029"); // 4 mana, 6 burn; nextMana = 4 -> Fireball uses all 4 mana, no mana left for 2-cost Steady Shot!
        var fTight = View(gTight).Facts;
        double reachTight = eval.EstimateTwoTurnReach(fTight.Own, fTight.Opponent, fTight.Own.Hand, false);
        Check(Math.Abs(reachTight - 6.0) < 0.01,
            "Hero power is NOT free when hand burn consumes all next-turn mana (expected 6, got " + reachTight + ")");

        var gRoom = MakeGame(CardClass.HUNTER, CardClass.WARRIOR, mana: 5, turn: 5, ownLife: 24, enemyLife: 12, exhaustHeroPower: false);
        Hand(gRoom, "CS2_029"); // 4 mana, 6 burn; nextMana = 6 -> Fireball (4) + Steady Shot (2) = 8!
        var fRoom = View(gRoom).Facts;
        double reachRoom = eval.EstimateTwoTurnReach(fRoom.Own, fRoom.Opponent, fRoom.Own.Hand, false);
        Check(Math.Abs(reachRoom - 8.0) < 0.01,
            "Hero power fits alongside hand burn when mana permits (expected 8, got " + reachRoom + ")");

        var gEmptyHand = MakeGame(CardClass.HUNTER, CardClass.WARRIOR, mana: 5, turn: 5, ownLife: 24, enemyLife: 12, exhaustHeroPower: false);
        var fEmpty = View(gEmptyHand).Facts;
        double reachEmpty = eval.EstimateTwoTurnReach(fEmpty.Own, fEmpty.Opponent, fEmpty.Own.Hand, false);
        Check(Math.Abs(reachEmpty - 4.0) < 0.01,
            "Hero power budgets up to 2 uses when BaseMana >= 4 and mana fits (expected 4, got " + reachEmpty + ")");
    }

    // =========================================================================
    // 5. ResurrectBigCheat & CubeDeathrattle
    // =========================================================================

    public static void TestCubeHeldWhenNoGoodTargetOnBoard()
    {
        var deck = new[] { "LOOT_161", "LOOT_017", "LOOT_368", "LOOT_306", "LOOT_420" };
        var plan = BuildPlan("test-cube-hold", deck, isControl: true);

        // Empty board: hold Carnivorous Cube.
        var emptyGame = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 5, turn: 6);
        var cubeEmpty = Hand(emptyGame, "LOOT_161");
        Check(PlaybookOnlyScore(emptyGame, plan) >= 9.5, "holding Cube on empty board awards +10 bonus");
        var emptyResult = Plan(emptyGame, plan);
        Check(!Plays(emptyResult, cubeEmpty),
            "TurnPlanner holds Carnivorous Cube on empty board: " + Describe(emptyResult));

        // Only a 2/1 Kobold Librarian on board (not a good Cube target): still hold Cube.
        var weakGame = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 5, turn: 6);
        Board(weakGame, true, "LOOT_014");
        var cubeWeak = Hand(weakGame, "LOOT_161");
        var weakResult = Plan(weakGame, plan);
        Check(!Plays(weakResult, cubeWeak),
            "TurnPlanner holds Carnivorous Cube rather than eating a 2/1 Kobold Librarian: " + Describe(weakResult));
    }

    public static void TestCubePlusDarkPactComboOnVoidlord()
    {
        var deck = new[] { "LOOT_161", "LOOT_017", "LOOT_368", "LOOT_306", "LOOT_420" };
        var plan = BuildPlan("test-cube-voidlord", deck, isControl: true);
        var g = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 6, turn: 8, ownLife: 24, enemyLife: 28);
        var voidlord = Board(g, true, "LOOT_368");
        var cube = Hand(g, "LOOT_161");
        var pact = Hand(g, "LOOT_017");

        var root = View(g);
        var cubeAct = root.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == cube.Id && a.Target == voidlord.Id);
        var pactAct = root.Actions.First(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == pact.Id && a.Target == voidlord.Id);
        Check(DeckPlaybook.ActionOrderBonus(root.Facts, cubeAct, plan.Playbook) >
              DeckPlaybook.ActionOrderBonus(root.Facts, pactAct, plan.Playbook),
            "ActionOrderBonus prefers Cube before Dark Pact on Voidlord");

        var result = Plan(g, plan);
        int cubeIdx = PlayIndex(result, cube);
        int pactIdx = PlayIndex(result, pact);
        Check(cubeIdx >= 0 && result.Line[cubeIdx].Target == voidlord.Id,
            "TurnPlanner plays Carnivorous Cube targeting Voidlord: " + Describe(result));
        Check(pactIdx > cubeIdx && result.Line[pactIdx].Target == cube.Id,
            "TurnPlanner follows with Dark Pact targeting Cube to summon two Voidlords: " + Describe(result));
    }

    public static void TestBigPriestAvoidsWeakPolluterWithCleanGraveyardAndResurrect()
    {
        var deck = new[] { "LOOT_507", "ICC_213", "ICC_235", "DAL_724", "BRM_017", "ICC_314" };
        var plan = BuildPlan("test-big-priest", deck, isControl: true);
        var g = MakeGame(CardClass.PRIEST, CardClass.WARRIOR, mana: 10, turn: 5, ownLife: 28, enemyLife: 30);
        // Clean graveyard: only ICC_314 (The Lich King, 8-cost) died via a genuine board death.
        var lichKing = Board(g, true, "ICC_314");
        var swDeath = Hand(g, "EX1_622"); // Shadow Word: Death kills our own 8/8 Lich King cleanly.
        ExecutePlay(g, swDeath, lichKing);
        g.Player1.BaseMana = 2;
        g.Player1.UsedMana = 0;
        var polluter = Hand(g, "CS2_120"); // 2-cost 2/3 River Crocolisk (pollutes resurrect pool)
        Hand(g, "ICC_213");                // Eternal Servitude
        Hand(g, "LOOT_507");               // Lesser Diamond Spellstone

        var root = View(g);
        Check(root.Facts.Own.DeadMinionIds.Contains("ICC_314"), "fixture: DeadMinionIds contains The Lich King");

        var result = Plan(g, plan);
        Check(!Plays(result, polluter),
            "Big Priest holds weak Cost<=3 polluter minion with clean graveyard and resurrect spells in hand: " + Describe(result));
    }

    public static void TestBigShamanHoldsCheatSpellsWithoutBigMinionAndPlaysWithBigMinion()
    {
        var deck = new[] { "REV_923", "BOT_099", "GVG_029", "CS2_038", "ICC_314" };
        var plan = BuildPlan("test-big-shaman", deck, isControl: true);
        Check(plan.Playbook.Has(PlaybookKind.ResurrectBigCheat), "REV_923 / BOT_099 deck infers ResurrectBigCheat");

        // Part A: Hand has BOT_099 Eureka! + only a small 2-drop (no Cost >= 7 minion) -> hold Eureka!
        var holdGame = MakeGame(CardClass.SHAMAN, CardClass.WARRIOR, mana: 6, turn: 6);
        var eurekaHold = Hand(holdGame, "BOT_099");
        Hand(holdGame, "CS2_120"); // 2-cost minion
        Check(PlaybookOnlyScore(holdGame, plan) >= 7.5,
            "holding Eureka! without a Cost>=7 minion awards +8.0 bonus: " + PlaybookOnlyScore(holdGame, plan));
        var holdResult = Plan(holdGame, plan);
        Check(!Plays(holdResult, eurekaHold),
            "TurnPlanner holds Eureka! when hand has no big minion (Cost >= 7): " + Describe(holdResult));

        // Part B: Hand has GVG_029 Ancestor's Call + only a small 2-drop -> hold Ancestor's Call!
        var callGame = MakeGame(CardClass.SHAMAN, CardClass.WARRIOR, mana: 4, turn: 5);
        var callHold = Hand(callGame, "GVG_029");
        Hand(callGame, "CS2_120");
        Check(PlaybookOnlyScore(callGame, plan) >= 7.5,
            "holding Ancestor's Call without a Cost>=7 minion awards +8.0 bonus");
        var callResult = Plan(callGame, plan);
        Check(!Plays(callResult, callHold),
            "TurnPlanner holds Ancestor's Call when hand has no big minion (Cost >= 7): " + Describe(callResult));

        // Part C: Hand has BOT_099 Eureka! + Cost 8 ICC_314 The Lich King -> cast Eureka!
        var cheatGame = MakeGame(CardClass.SHAMAN, CardClass.WARRIOR, mana: 6, turn: 6);
        var eurekaPlay = Hand(cheatGame, "BOT_099");
        Hand(cheatGame, "ICC_314"); // 8-cost 8/8 Taunt
        var cheatResult = Plan(cheatGame, plan);
        Check(Plays(cheatResult, eurekaPlay),
            "TurnPlanner casts Eureka! when paired with a Cost>=7 minion: " + Describe(cheatResult));
    }

    // =========================================================================
    // 6. DisruptionControl
    // =========================================================================

    public static void TestRenoLoneRangerHeldOnEmptyAndTinyEnemyBoard()
    {
        var deck = new[] { "WW_0700", "CFM_790", "LOOT_516", "FP1_030" };
        var plan = BuildPlan("test-reno-hold", deck, isControl: true);
        int renoCost = Cards.FromId("WW_0700").Cost;

        // Empty enemy board at healthy 28 HP -> hold Reno.
        var emptyGame = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: renoCost, turn: renoCost,
            ownLife: 28, enemyLife: 28, singletonOwnDeck: true);
        var renoEmpty = Hand(emptyGame, "WW_0700");
        Check(PlaybookOnlyScore(emptyGame, plan) >= 11.5,
            "holding Reno on empty board at healthy life awards +12 bonus: " + PlaybookOnlyScore(emptyGame, plan));
        var emptyResult = Plan(emptyGame, plan);
        Check(!Plays(emptyResult, renoEmpty),
            "TurnPlanner holds Reno, Lone Ranger on empty enemy board at healthy life: " + Describe(emptyResult));

        // Tiny enemy board (single 2/3 minion) at healthy 28 HP -> playbook still awards full hold bonus.
        // Note: TurnPlanner may still legitimately play Reno into an 8-mana Warrior reply when holding only Reno,
        // because Reno's 1-slot board lock dominates a pass; verify the hold bonus applies AND an alternative play holds Reno.
        var tinyGame = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: renoCost, turn: renoCost,
            ownLife: 28, enemyLife: 28, singletonOwnDeck: true);
        Board(tinyGame, false, "CS2_120");
        var renoTiny = Hand(tinyGame, "WW_0700");
        Check(PlaybookOnlyScore(tinyGame, plan) >= 23.5,
            "holding Reno on tiny 1-minion enemy board at healthy life awards full hold bonus: " + PlaybookOnlyScore(tinyGame, plan));
        var altPlay = Hand(tinyGame, "CS2_182"); // 4-cost 4/5 Chillwind Yeti
        var altResult = Plan(tinyGame, plan);
        Check(!Plays(altResult, renoTiny) && Plays(altResult, altPlay),
            "TurnPlanner holds Reno, Lone Ranger on tiny 1-minion enemy board when a normal play exists: " + Describe(altResult));
    }

    public static void TestRenoLoneRangerFiredOnWideBoardAndHeldOnLoneSargerasPortal()
    {
        var deck = new[] { "WW_0700", "CFM_790", "LOOT_516", "FP1_030" };
        var plan = BuildPlan("test-reno-fire", deck, isControl: true);
        int renoCost = Cards.FromId("WW_0700").Cost;

        // Wide removable enemy board (3 big minions, 14+ atk) -> fire Reno and clear the board!
        var wideGame = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: renoCost, turn: renoCost,
            ownLife: 24, enemyLife: 28, singletonOwnDeck: true);
        Board(wideGame, false, "CS2_182"); // 4/5
        Board(wideGame, false, "CS2_182"); // 4/5
        Board(wideGame, false, "CS2_200"); // 6/7
        var renoWide = Hand(wideGame, "WW_0700");
        Check(PlaybookOnlyScore(wideGame, plan) < 1.0,
            "Reno hold bonus drops against wide removable enemy board: " + PlaybookOnlyScore(wideGame, plan));
        var wideResult = Plan(wideGame, plan);
        Check(Plays(wideResult, renoWide),
            "TurnPlanner fires Reno, Lone Ranger against wide removable enemy board: " + Describe(wideResult));
        ExecutePlay(wideGame, renoWide);
        Check(wideGame.Player2.BoardZone.Count == 0,
            "executing Reno, Lone Ranger clears all removable enemy minions");

        // Lone unremovable Sargeras Twisting Nether portal (TTN_960t, Untouchable) -> Reno does NOT remove it, so hold Reno!
        var portalGame = MakeGame(CardClass.WARLOCK, CardClass.WARLOCK, mana: renoCost, turn: renoCost,
            ownLife: 26, enemyLife: 28, singletonOwnDeck: true);
        Board(portalGame, false, "TTN_960t");
        var renoPortal = Hand(portalGame, "WW_0700");
        Check(PlaybookOnlyScore(portalGame, plan) >= 23.5,
            "Reno keeps full hold bonus against lone unremovable Sargeras portal TTN_960t: " + PlaybookOnlyScore(portalGame, plan));
        var portalResult = Plan(portalGame, plan);
        Check(!Plays(portalResult, renoPortal),
            "TurnPlanner does NOT waste Reno, Lone Ranger on a lone unremovable Sargeras portal TTN_960t: " + Describe(portalResult));
    }

    public static void TestDirtyRatHeldEarlyWithoutRemoval()
    {
        var deck = new[] { "WW_0700", "CFM_790", "EX1_246", "LOOT_516", "FP1_030" };
        var plan = BuildPlan("test-dirty-rat-hold", deck, isControl: true,
            roles: new[] { new CardRoleEntry("EX1_246", CardRole.Removal) });

        var earlyGame = MakeGame(CardClass.SHAMAN, CardClass.MAGE, mana: 2, turn: 2, ownLife: 30, enemyLife: 30);
        EnemyHand(earlyGame, "CS2_182");
        EnemyHand(earlyGame, "CS2_200");
        var ratEarly = Hand(earlyGame, "CFM_790");
        Check(PlaybookOnlyScore(earlyGame, plan) >= 8.5,
            "holding Dirty Rat on Turn 2 without removal awards +9 bonus: " + PlaybookOnlyScore(earlyGame, plan));
        var earlyResult = Plan(earlyGame, plan);
        Check(!Plays(earlyResult, ratEarly),
            "TurnPlanner holds Dirty Rat on Turn 2 with no removal in hand: " + Describe(earlyResult));
    }

    public static void TestDirtyRatAllowedLaterWithRemoval()
    {
        var deck = new[] { "WW_0700", "CFM_790", "EX1_246", "LOOT_516", "FP1_030" };
        var plan = BuildPlan("test-dirty-rat-play", deck, isControl: true,
            roles: new[] { new CardRoleEntry("EX1_246", CardRole.Removal) });

        var lateGame = MakeGame(CardClass.SHAMAN, CardClass.MAGE, mana: 6, turn: 6, ownLife: 28, enemyLife: 28);
        EnemyHand(lateGame, "CS2_182");
        var ratLate = Hand(lateGame, "CFM_790");
        Hand(lateGame, "EX1_246"); // Hex (Removal)
        Check(PlaybookOnlyScore(lateGame, plan) < 1.0,
            "Dirty Rat hold bonus drops after turn 4 when paired with removal: " + PlaybookOnlyScore(lateGame, plan));
        var lateResult = Plan(lateGame, plan);
        Check(Plays(lateResult, ratLate),
            "TurnPlanner allows Dirty Rat on Turn 6 when paired with removal: " + Describe(lateResult));
    }

    public static void TestZolaHeldOnEmptyBoardWhileDefileStillClearsThreat()
    {
        var deck = new[] { "WW_0700", "CFM_790", "LOOT_516", "ICC_041", "FP1_030" };
        var plan = BuildPlan("test-zola-defile", deck, isControl: true,
            roles: new[] { new CardRoleEntry("ICC_041", CardRole.Removal) });

        // Part A: Empty own board, empty enemy board -> hold Zola the Gorgon.
        var emptyGame = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 3, turn: 4, ownLife: 28, enemyLife: 28);
        var zolaEmpty = Hand(emptyGame, "LOOT_516");
        Check(PlaybookOnlyScore(emptyGame, plan) >= 6.5,
            "holding Zola on empty board awards +7 bonus: " + PlaybookOnlyScore(emptyGame, plan));
        var emptyResult = Plan(emptyGame, plan);
        Check(!Plays(emptyResult, zolaEmpty),
            "TurnPlanner holds Zola the Gorgon on empty board: " + Describe(emptyResult));

        // Part B: Empty own board, threatening enemy Defile ladder (1, 2, 3, 4 health minions = 13 attack, own life 12)
        // Holding Zola (+7) MUST NOT prevent casting Defile to clear the board!
        var threatGame = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 5, turn: 5, ownLife: 12, enemyLife: 28);
        var m1 = Board(threatGame, false, "CS2_231"); m1.AttackDamage = 2; // 2/1
        var m2 = Board(threatGame, false, "CS2_172"); // 3/2
        var m3 = Board(threatGame, false, "CS2_120"); m3.AttackDamage = 4; // 4/3
        var m4 = Board(threatGame, false, "CS2_182"); m4.Damage = 1; // 4/4
        var zolaThreat = Hand(threatGame, "LOOT_516");
        var defile = Hand(threatGame, "ICC_041");

        var threatResult = Plan(threatGame, plan);
        Check(Plays(threatResult, defile),
            "TurnPlanner casts Defile to clear threatening ladder while holding Zola: " + Describe(threatResult));
        Check(!Plays(threatResult, zolaThreat),
            "TurnPlanner still holds Zola on empty board after Defile clear: " + Describe(threatResult));
    }

    public static void TestLoathebPlayedAggressivelyWithWideOwnBoard()
    {
        var deck = new[] { "WW_0700", "CFM_790", "LOOT_516", "FP1_030" };
        var plan = BuildPlan("test-loatheb", deck, isControl: true);

        // Part A: Empty own board on Turn 5, enemy at 30 HP -> evaluator grants +5 hold bonus for Loatheb.
        var emptyGame = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 5, turn: 5, ownLife: 28, enemyLife: 30);
        Hand(emptyGame, "FP1_030");
        Check(PlaybookOnlyScore(emptyGame, plan) >= 4.5,
            "holding Loatheb on empty board early awards +5 hold bonus: " + PlaybookOnlyScore(emptyGame, plan));

        // Part B: Own board attack >= 6 (two 4/5 Yetis = 8 attack) -> TurnPlanner plays Loatheb aggressively!
        var wideOwnGame = MakeGame(CardClass.WARLOCK, CardClass.MAGE, mana: 5, turn: 5, ownLife: 28, enemyLife: 24);
        Board(wideOwnGame, true, "CS2_182", ready: false); // 4/5
        Board(wideOwnGame, true, "CS2_182", ready: false); // 4/5 (8 total attack >= 6)
        var loatheb = Hand(wideOwnGame, "FP1_030");

        var result = Plan(wideOwnGame, plan);
        Check(Plays(result, loatheb),
            "TurnPlanner plays Loatheb aggressively when own board attack >= 6: " + Describe(result));
    }

    // =========================================================================
    // 7. New Wild Archetype Domains + Replay Regression Fixes (#881 v2)
    // =========================================================================

    public static void TestPlaybookInferCoversFiveNewDomains()
    {
        var raza = DeckPlaybook.Infer(new[] { "CFM_020", "ICC_830", "LOE_011" });
        Check(raza.Has(PlaybookKind.RazaAnduin) && raza.Has(PlaybookKind.RenoValuePile),
            "RazaAnduin + RenoValuePile inferred");

        var miracle = DeckPlaybook.Infer(new[] { "EX1_095", "EX1_145", "CS2_008" });
        Check(miracle.Has(PlaybookKind.MiracleSpellDiscount),
            "MiracleSpellDiscount inferred from Gadgetzan Auctioneer");

        var lynessa = DeckPlaybook.Infer(new[] { "VAC_507", "BT_020", "BT_026", "BT_025" });
        Check(lynessa.Has(PlaybookKind.MiracleSpellDiscount) && lynessa.Has(PlaybookKind.TribalSynergyBoard),
            "MiracleSpellDiscount + TribalSynergyBoard inferred from Lynessa/Librams");

        var questline = DeckPlaybook.Infer(new[] { "SW_322", "CS2_029" });
        Check(questline.Has(PlaybookKind.QuestlineTempoBurn),
            "QuestlineTempoBurn inferred from Defend the Dwarven District");

        var evenShaman = DeckPlaybook.Infer(new[] { "GIL_692", "REV_921", "OG_028" });
        Check(evenShaman.Has(PlaybookKind.TribalSynergyBoard),
            "TribalSynergyBoard inferred from Even Shaman totems");

        var mech = DeckPlaybook.Infer(new[] { "GVG_006", "GVG_085", "GVG_044", "GVG_096", "GVG_102", "GVG_076", "TSC_642" });
        Check(mech.Has(PlaybookKind.TribalSynergyBoard),
            "TribalSynergyBoard inferred from Mech synergy");
    }

    public static void TestQuestPlayedTurnOneOverOneDropMinion()
    {
        // UNG_028 (Open the Waygate) must be played T1 ahead of a 1-drop minion (LOOT_231).
        var deck = new[] { "UNG_028", "SCH_352", "EX1_608", "EX1_295", "REV_504" };
        var plan = BuildPlan("test-t1-quest", deck, isCombo: true);

        var game = MakeGame(CardClass.MAGE, CardClass.WARRIOR, mana: 1, turn: 1, ownLife: 30, enemyLife: 30);
        var quest = Hand(game, "UNG_028");
        Hand(game, "CS2_231"); // 1-cost Wisp filler (or 1-drop alternative)
        var result = Plan(game, plan);
        Check(Plays(result, quest),
            "TurnPlanner plays Open the Waygate on Turn 1 over a filler minion: " + Describe(result));
    }

    public static void TestSolidAlibiPlayedAtLowHp()
    {
        var deck = new[] { "UNG_028", "REV_504", "EX1_295", "SCH_352" };
        var plan = BuildPlan("test-solid-alibi", deck, isCombo: true);

        // Low HP against a lethal board (two 6/7 Boulderfist Ogres = 12 atk vs 8 HP); REV_504 costs 3 mana.
        var game = MakeGame(CardClass.MAGE, CardClass.WARRIOR, mana: 3, turn: 7, ownLife: 8, enemyLife: 24);
        Board(game, false, "CS2_200");
        Board(game, false, "CS2_200");
        var alibi = Hand(game, "REV_504");
        var result = Plan(game, plan);
        Check(Plays(result, alibi),
            "TurnPlanner casts Solid Alibi (REV_504) at low HP against lethal board: " + Describe(result));
    }

    public static void TestTimeWarpExtraTurnLooksAheadToLethal()
    {
        var deck = new[] { "UNG_028", "UNG_028t", "CS2_029", "EX1_295" };
        var plan = BuildPlan("test-time-warp-extra", deck, isCombo: true);

        // Own board has 5 atk Yeti (already attacked this turn or ready) and enemy is at 10 HP with empty board.
        // Casting Time Warp (5 mana) grants an extra turn where Yeti + Fireball = 11 dmg lethal!
        var game = MakeGame(CardClass.MAGE, CardClass.WARRIOR, mana: 10, turn: 8, ownLife: 20, enemyLife: 10);
        Board(game, true, "CS2_182", ready: false); // 4/5 Yeti (not ready now, wakes up on extra turn)
        var tw = Hand(game, "UNG_028t");
        Hand(game, "CS2_029"); // Fireball (6 dmg)
        var result = Plan(game, plan);
        Check(Plays(result, tw),
            "TurnPlanner casts Time Warp when extra turn reaches lethal: " + Describe(result));

        // Directly verify ReplyJob extraTurnBeam distinguishes lethal vs non-lethal after Time Warp.
        ExecutePlay(game, tw);
        var eval = new DeckPlanEvaluator(plan);
        var lethalJob = new ReplyJob(View(game), Profile(true), 71, eval, null, 80, samples: 2);
        while (!lethalJob.IsDone) lethalJob.StepNode();
        Check(lethalJob.Nodes > 1 && lethalJob.Value >= 850.0,
            $"ReplyJob extraTurnBeam must credit lethal >= 850 (nodes={lethalJob.Nodes}, value={lethalJob.Value:F1})");

        var nonLethalGame = MakeGame(CardClass.MAGE, CardClass.WARRIOR, mana: 10, turn: 8, ownLife: 20, enemyLife: 30);
        Board(nonLethalGame, true, "CS2_182", ready: false);
        var tw2 = Hand(nonLethalGame, "UNG_028t");
        Hand(nonLethalGame, "CS2_029");
        ExecutePlay(nonLethalGame, tw2);
        var nonLethalJob = new ReplyJob(View(nonLethalGame), Profile(true), 71, eval, null, 80, samples: 2);
        while (!nonLethalJob.IsDone) nonLethalJob.StepNode();
        Check(nonLethalJob.Value < 850.0,
            $"ReplyJob extraTurnBeam must keep non-lethal < 850 (value={nonLethalJob.Value:F1})");
    }

    public static void TestFinalShowdownStageThreeAndRewardIds()
    {
        var deck = new[] { "SW_039", "VAC_501", "VAC_419" };
        var plan = BuildPlan("test-sw039-ids", deck, isCombo: true);

        // Stage 3 active (SW_039t3) awards +10 progression bonus.
        var gStage = MakeGame(CardClass.DEMONHUNTER, CardClass.WARRIOR, mana: 6, turn: 6, ownLife: 26, enemyLife: 26);
        Entity.FromCard(gStage.Player1, Cards.FromId("SW_039t3"), zone: gStage.Player1.SecretZone);
        double stageScore = PlaybookOnlyScore(gStage, plan);
        Check(stageScore >= 9.5, "Final Showdown stage 3 (SW_039t3) awards +10 bonus: " + stageScore);

        // Completed reward minion in hand (SW_039t3_t, Demonslayer Kurtrus) gets urgency penalty while unplayed.
        var gReward = MakeGame(CardClass.DEMONHUNTER, CardClass.WARRIOR, mana: 6, turn: 6, ownLife: 26, enemyLife: 26);
        Hand(gReward, "SW_039t3_t");
        double rewardScore = PlaybookOnlyScore(gReward, plan);
        Check(rewardScore <= -9.5, "Final Showdown reward (SW_039t3_t) urges immediate play: " + rewardScore);
    }

    public static void TestKingsbaneRefusesTutorlessBreakAtOneDurability()
    {
        var deck = new[] { "LOOT_542", "CS2_074", "ICC_233" }; // No Cavern Shinyfinder / Raiding Party tutor
        var plan = BuildPlan("test-kb-nobreak", deck, isAggro: false);

        var game = MakeGame(CardClass.ROGUE, CardClass.WARRIOR, mana: 2, turn: 6, ownLife: 24, enemyLife: 20);
        Equip(game, "LOOT_542", attack: 10, durability: 1);
        var before = PlaybookOnlyScore(game, plan);

        // Compare against same game with weapon already broken (no weapon).
        var brokenGame = MakeGame(CardClass.ROGUE, CardClass.WARRIOR, mana: 2, turn: 6, ownLife: 24, enemyLife: 20);
        var after = PlaybookOnlyScore(brokenGame, plan);
        Check(before > after + 10.0,
            $"10-atk Kingsbane at 1 durability outscores broken weapon state (kept={before:F1}, broken={after:F1})");
    }

    public static void TestBonewebEggHeldWhenDiscardEnablerAvailable()
    {
        var deck = new[] { "KAR_089", "BT_300", "BT_301", "SCH_147", "EX1_308" };
        var plan = BuildPlan("test-boneweb-hold", deck, isAggro: false);

        var game = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 2, turn: 2, ownLife: 30, enemyLife: 30);
        var egg = Hand(game, "SCH_147"); // Boneweb Egg 0/2
        Hand(game, "EX1_308"); // Soulfire enabler
        var result = Plan(game, plan);
        Check(!Plays(result, egg),
            "TurnPlanner holds Boneweb Egg (SCH_147) instead of hard-casting it onto the board: " + Describe(result));
    }

    public static void TestBigPriestPenalizesCheapPolluterOnBoard()
    {
        var deck = new[] { "LOOT_507", "ICC_213", "ICC_235", "REV_923", "BOT_099" };
        var plan = BuildPlan("test-big-priest-pollute", deck, isControl: true);

        var cleanGame = MakeGame(CardClass.PRIEST, CardClass.WARRIOR, mana: 6, turn: 6, ownLife: 26, enemyLife: 28,
            keepInOwnDeck: new[] { "LOOT_507", "ICC_213" });
        double cleanScore = PlaybookOnlyScore(cleanGame, plan);

        var pollutedGame = MakeGame(CardClass.PRIEST, CardClass.WARRIOR, mana: 6, turn: 6, ownLife: 26, enemyLife: 28,
            keepInOwnDeck: new[] { "LOOT_507", "ICC_213" });
        Board(pollutedGame, true, "CS2_231", ready: false); // Stolen 1-cost Wisp pollutes pool
        double pollutedScore = PlaybookOnlyScore(pollutedGame, plan);

        Check(cleanScore - pollutedScore >= 10.0,
            $"Big Priest penalizes cheap polluter on board (clean={cleanScore:F1}, polluted={pollutedScore:F1})");
    }

    public static void TestBeatdownRoleSwitchesToDefenderAgainstAggroAndAggressorVsControl()
    {
        var slowKinds = PlaybookKind.ShudderwockCombo | PlaybookKind.DisruptionControl;
        Check(DeckPlanEvaluator.ResolveBeatdownRole(slowKinds, OpponentPosture.Aggro, 28, 30, 3) == BeatdownRole.Defender,
            "Slow combo switches to Defender against Aggro posture");
        Check(DeckPlanEvaluator.ResolveBeatdownRole(slowKinds, OpponentPosture.Control, 28, 30, 2) == BeatdownRole.Balanced,
            "Slow combo stays Balanced against Control at healthy HP");
        Check(DeckPlanEvaluator.ResolveBeatdownRole(slowKinds, OpponentPosture.Combo, 28, 30, 2) == BeatdownRole.Aggressor,
            "Slow combo switches to Aggressor against faster Combo clock");

        var fastKinds = PlaybookKind.FaceClockAggro;
        Check(DeckPlanEvaluator.ResolveBeatdownRole(fastKinds, OpponentPosture.Control, 26, 28, 2) == BeatdownRole.Aggressor,
            "Aggro deck is Aggressor against Control");

        // Verify opponent Shadowform Hero Power (EX1_625t) classifies Priest as Aggro!
        var deck = new[] { "GIL_820", "LOOT_358", "CFM_668", "CFM_790" };
        var plan = BuildPlan("test-shadow-priest-posture", deck, isControl: true);
        var game = MakeGame(CardClass.SHAMAN, CardClass.PRIEST, mana: 3, turn: 3, ownLife: 24, enemyLife: 30);
        var shadowHp = (HeroPower)Entity.FromCard(game.Player2, Cards.FromId("EX1_625t"));
        game.Player2.Hero.HeroPower = shadowHp;
        var eval = new DeckPlanEvaluator(plan);
        Check(eval.ClassifyOpponentPosture(View(game).Facts.Opponent) == OpponentPosture.Aggro,
            "Shadowform Priest (EX1_625t) classifies as Aggro posture, not Control");
    }

    public static void TestRazaAnduinAndMiracleAndRenoAndTribalScorePositive()
    {
        // RazaAnduin: 0-cost Voidform Hero Power rewards cheap cards in hand.
        var razaDeck = new[] { "CFM_020", "ICC_830", "LOE_011" };
        var razaPlan = BuildPlan("test-raza", razaDeck, isControl: true);
        var razaGame = MakeGame(CardClass.PRIEST, CardClass.WARRIOR, mana: 8, turn: 8, ownLife: 24, enemyLife: 16, singletonOwnDeck: true);
        var voidHp = (HeroPower)Entity.FromCard(razaGame.Player1, Cards.FromId("ICC_830p"));
        voidHp.Cost = 0;
        razaGame.Player1.Hero.HeroPower = voidHp;
        Hand(razaGame, "CS2_231");
        Hand(razaGame, "CS2_231");
        double razaScore = PlaybookOnlyScore(razaGame, razaPlan);
        Check(razaScore >= 18.0, "RazaAnduin scores 0-cost Voidform + cheap cards strongly: " + razaScore);

        // Miracle: Gadgetzan Auctioneer on board with cheap spells scores positively.
        var miracleDeck = new[] { "EX1_095", "EX1_145", "CS2_008" };
        var miraclePlan = BuildPlan("test-miracle", miracleDeck, isCombo: true);
        var miracleGame = MakeGame(CardClass.ROGUE, CardClass.WARRIOR, mana: 6, turn: 6, ownLife: 26, enemyLife: 26);
        Board(miracleGame, true, "EX1_095", ready: false);
        Hand(miracleGame, "CS2_008");
        Hand(miracleGame, "CS2_008");
        double miracleScore = PlaybookOnlyScore(miracleGame, miraclePlan);
        Check(miracleScore >= 12.0, "Miracle rewards active Auctioneer with cheap spells: " + miracleScore);

        // RenoValuePile: holding Reno Jackson at 26 HP rewards patience.
        var renoDeck = new[] { "LOE_011", "ULD_003", "CS2_182" };
        var renoPlan = BuildPlan("test-reno-val", renoDeck, isControl: true);
        var renoGame = MakeGame(CardClass.WARLOCK, CardClass.WARRIOR, mana: 6, turn: 6, ownLife: 26, enemyLife: 26, singletonOwnDeck: true);
        Hand(renoGame, "LOE_011");
        double renoScore = PlaybookOnlyScore(renoGame, renoPlan);
        Check(renoScore >= 12.0, "RenoValuePile rewards holding Reno Jackson at high HP: " + renoScore);

        // TribalSynergyBoard: Mechwarper + Mechs score higher than empty board.
        var mechDeck = new[] { "GVG_006", "GVG_085", "GVG_044", "GVG_096", "GVG_102", "GVG_076", "TSC_642" };
        var mechPlan = BuildPlan("test-mech", mechDeck, isAggro: true);
        var mechBoard = MakeGame(CardClass.PALADIN, CardClass.WARRIOR, mana: 4, turn: 4, ownLife: 26, enemyLife: 24);
        Board(mechBoard, true, "GVG_006", ready: false);
        Board(mechBoard, true, "GVG_085", ready: false);
        var emptyMech = MakeGame(CardClass.PALADIN, CardClass.WARRIOR, mana: 4, turn: 4, ownLife: 26, enemyLife: 24);
        Check(PlaybookOnlyScore(mechBoard, mechPlan) > PlaybookOnlyScore(emptyMech, mechPlan) + 6.0,
            "TribalSynergyBoard rewards active Mech engine + Mech board");
    }
}
