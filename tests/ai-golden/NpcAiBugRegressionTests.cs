using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static ReplyTests;

public static class NpcAiBugRegressionTests
{
    private static FairOptions SecretOptions => new FairOptions {
        RemoveOpponentSecrets = true,
        TrackOwnDeck = true,
        MaterializeOwnDeckTriggers = true,
        ShowOwnCarriedCards = true,
        ShowPublicCaptures = true
    };

    private static BotAction[] BeamPlacements(Game game, int source)
    {
        var beam = new TurnBeam(View(game), s => s.Evaluate(), 120, 6, false);
        Run(beam);
        return beam.Leaves.Concat(beam.Progress).Where(n => n.Actions.Count > 0)
            .Select(n => n.Actions[0]).Where(a => a.Source == source).Distinct()
            .OrderBy(a => a.Position).ToArray();
    }

    // #982: Sweep all 12 Titans and 4 Old Gods in FairBotState (with 2 opponent secrets so secretSlots
    // allocate right next to Titan ability actors) plus direct TurnPlanner Amitus search and EnsureActors collision recovery.
    public static void TestAllTitansAndOldGodsActivateCleanlyWithSecrets()
    {
        string[] titans = {
            "TTN_075", "TTN_092", "TTN_415", "TTN_429", "TTN_721", "TTN_737",
            "TTN_800", "TTN_858", "TTN_862", "TTN_903", "TTN_960", "YOG_516"
        };
        foreach (string id in titans)
        {
            var g = new Game(new GameConfig {
                Player1HeroClass = CardClass.PALADIN, Player2HeroClass = CardClass.MAGE,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
                StartPlayer = 1, RandomSeed = 71, SkipMulligan = true, Shuffle = false,
                History = true, Logging = false, PoolFormat = GenerationFormat.Wild, FormatType = FormatType.FT_WILD
            });
            g.StartGame();
            foreach (var c in g.Player1.HandZone.ToArray()) g.Player1.HandZone.Remove(c);
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
            // Two opponent secrets reserve secretSlots at the end of IdEntityDic, triggering the #982 ID collision if Titan actors are dropped.
            Entity.FromCard(g.Player2, Cards.FromId("EX1_289"), zone: g.Player2.SecretZone);
            Entity.FromCard(g.Player2, Cards.FromId("FP1_018"), zone: g.Player2.SecretZone);
            Board(g, true, "CS2_182");
            Board(g, false, "CS2_182");
            var card = Entity.FromCard(g.Player1, Cards.FromId(id), zone: g.Player1.HandZone);
            card.Cost = 0;
            Check(g.Process(g.Player1.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source == card)),
                "play Titan " + id);
            var titan = g.Player1.BoardZone.Single(m => m.Card.Id == id);
            var faults = new List<string>();
            var state = FairBotState.Create(g, 1, 71, DeckStyle.Tempo, SecretOptions);
            state.FaultReporter = faults.Add;
            var acts = state.Actions.Where(a => a.Type == PlayerTaskType.ACTIVATE_TITAN && a.Source == titan.Id).ToArray();
            Check(acts.Length > 0, id + " exposes ACTIVATE_TITAN");
            foreach (var act in acts)
            {
                var next = state.Apply(act);
                Check(next != null, id + " Apply succeeded for " + act);
            }
            Check(faults.Count == 0, id + " emitted simulation faults: " + string.Join("; ", faults));
            Check(state.Describe() == FairBotState.Create(Variant(g), 1, 71, DeckStyle.Tempo, SecretOptions).Describe(),
                id + " fair view leaked hidden state");
        }

        // Sweep all 4 Old Gods in FairBotState with 2 opponent secrets.
        string[] oldGods = { "BE_009", "BE_013", "BE_017", "BE_784" };
        foreach (string id in oldGods)
        {
            var g = Fixture(CardClass.WARLOCK, CardClass.MAGE);
            Entity.FromCard(g.Player2, Cards.FromId("EX1_289"), zone: g.Player2.SecretZone);
            Entity.FromCard(g.Player2, Cards.FromId("FP1_018"), zone: g.Player2.SecretZone);
            Board(g, true, "CS2_182");
            Board(g, false, "CS2_182");
            var god = Board(g, true, id, true);
            var faults = new List<string>();
            var state = FairBotState.Create(g, 1, 71, DeckStyle.Control, SecretOptions);
            state.FaultReporter = faults.Add;
            var act = state.Actions.SingleOrDefault(a => a.Type == PlayerTaskType.ACTIVATE_OLD_GOD && a.Source == god.Id);
            Check(act != null, id + " exposes ACTIVATE_OLD_GOD");
            var next = state.Apply(act);
            Check(next != null && next.HasPendingChoice, id + " activates into Discover choice cleanly");
            Check(faults.Count == 0, id + " emitted simulation faults: " + string.Join("; ", faults));
        }

        // Direct engine EnsureActors 2-pass collision guard: simulate stale ActorTag(2/3) colliding with NextId.
        {
            var g = Fixture(CardClass.PALADIN, CardClass.MAGE);
            var amitus = Board(g, true, "TTN_858", true);
            for (int n = 1; n <= 3; n++)
            {
                var actor = TitanRules.Actor(amitus, n);
                Check(actor != null, "initial Amitus actor " + n);
                g.Player1.SetasideZone.Remove(actor);
                g.IdEntityDic.Remove(actor.Id);
            }
            // Point ActorTag(2) and ActorTag(3) to the exact IDs NextId will allocate next.
            int nextId = g.NextId;
            amitus[(GameTag)33760] = nextId + 99;
            amitus[(GameTag)33761] = nextId + 1;
            amitus[(GameTag)33762] = nextId + 2;
            var t1 = g.Player1.Options().OfType<ActivateTitanTask>().Single(t => t.Source == amitus && t.ChooseOne == 1);
            Check(g.Process(t1), "EnsureActors 2-pass must not retire newly allocated ability 1 actor on stale tag collision");
        }

        // Full TurnPlanner search on Amitus (TTN_858) with 2 opponent Mage secrets produces 0 faults.
        {
            var g = Fixture(CardClass.PALADIN, CardClass.MAGE);
            g.Player1.BaseMana = 8; g.Player1.UsedMana = 7;
            Entity.FromCard(g.Player2, Cards.FromId("EX1_289"), zone: g.Player2.SecretZone);
            Entity.FromCard(g.Player2, Cards.FromId("FP1_018"), zone: g.Player2.SecretZone);
            Board(g, true, "CS2_182", true);
            Board(g, true, "TTN_858", true);
            var faults = new List<string>();
            var state = FairBotState.Create(g, 1, 71, DeckStyle.Combo, SecretOptions);
            state.FaultReporter = faults.Add;
            var job = TurnPlanner.Job(state, NpcCatalog.All[0], DeckPlans.PurePaladin, 71, 3500);
            Run(job);
            Check(faults.Count == 0, "TurnPlanner on Amitus emitted simulation faults: " + string.Join("; ", faults));
        }
    }

    // #981: At 10 mana with playable spells into 2 Mage secrets (including the board-locked 7/7 Manastorm
    // Turn 30 state with The Immovable Object), the AI must play a spell rather than passing 10 mana.
    public static void TestTenManaTurnPlaysSpellIntoTwoMageSecrets()
    {
        // Case A: Exact Turn 30 shape (Immovable Object equipped, hero frozen, empty board vs 7/7 Manastorm board + 2 Mage secrets).
        var g = new Game(new GameConfig {
            Player1HeroClass = CardClass.PALADIN, Player2HeroClass = CardClass.MAGE,
            Player1Deck = new[] { "BAR_873", "BOT_909", "BOT_909", "VAC_916" }.Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 8).ToList(),
            StartPlayer = 1, RandomSeed = 71, SkipMulligan = true, Shuffle = false,
            History = true, Logging = false, PoolFormat = GenerationFormat.Wild, FormatType = FormatType.FT_WILD
        });
        g.StartGame();
        g.Turn = 30;
        foreach (var c in g.Player1.HandZone.ToArray()) g.Player1.HandZone.Remove(c);
        g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
        g.Player1.Hero.Damage = 4;
        g.Player1.Hero.IsFrozen = true;
        // Equip The Immovable Object (AV_146)
        var cariel = Entity.FromCard(g.Player1, Cards.FromId("AV_206"), zone: g.Player1.HandZone);
        cariel.Cost = 0;
        Check(g.Process(g.Player1.Options().First(t => t.Source == cariel)), "equip Cariel + Immovable Object");
        g.Player1.Hero.Armor = 0; g.Player1.Hero.Damage = 4; g.Player1.Hero.IsFrozen = true;
        g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;

        var aura1 = Entity.FromCard(g.Player1, Cards.FromId("TTN_908"), zone: g.Player1.HandZone);
        Entity.FromCard(g.Player1, Cards.FromId("TTN_908"), zone: g.Player1.HandZone);
        Entity.FromCard(g.Player1, Cards.FromId("ETC_318"), zone: g.Player1.HandZone);
        Entity.FromCard(g.Player1, Cards.FromId("ETC_318"), zone: g.Player1.HandZone);
        Entity.FromCard(g.Player1, Cards.FromId("GAME_005"), zone: g.Player1.HandZone);
        var detector = Entity.FromCard(g.Player1, Cards.FromId("VAC_330"), zone: g.Player1.HandZone);
        Entity.FromCard(g.Player1, Cards.FromId("VAC_460"), zone: g.Player1.HandZone);

        // Opponent 7/7 board + Manastorm Summoning + 2 Mage secrets
        Entity.FromCard(g.Player2, Cards.FromId("CFM_620"), zone: g.Player2.SecretZone);
        Entity.FromCard(g.Player2, Cards.FromId("EX1_295"), zone: g.Player2.SecretZone);
        var manastorm = Board(g, false, "JAIL_122");
        Generic.AddEnchantmentBlock(g, Cards.FromId("JAIL_122e5"), manastorm, g.Player2);
        Board(g, false, "JAIL_321");
        foreach (string id in new[] { "CS2_146", "CS2_146", "CS2_231", "CS2_146", "CS2_121" }) Board(g, false, id);

        var comboWeights = new EvaluatorWeights(1.0, .8, 2.2, 1.2, 1.8, 1.5, 0, 0, 5, 1, 0, 0);
        var plan = new DeckPlan("test-lynessa", "npc-wild-lynessa-libram-paladin",
            DeckPlans.PurePaladin.MatchupClasses, Array.Empty<MulliganRule>(),
            new[] { new CardRoleEntry("TTN_908", CardRole.Aura) },
            Array.Empty<HoldRule>(), Array.Empty<RemovalThreshold>(),
            DeckPlans.PurePaladin.AggressionCurve, Array.Empty<PlanHint>(),
            Array.Empty<DiscoverPreference>(), Array.Empty<RewindPreference>(), comboWeights);
        var state = FairBotState.Create(g, 1, 71, DeckStyle.Combo, SecretOptions);
        var job = TurnPlanner.Job(state, NpcCatalog.All[0], plan, 71, 7000);
        Run(job);
        Check(job.Result.Line.Count > 0 && job.Result.Line[0].Type == PlayerTaskType.PLAY_CARD,
            "must play a card instead of passing 10 mana: " + PlannerTests.Describe(job.Result));
        Check(!job.Result.Line.Any(a => a.Source == detector.Id),
            "must not overwrite The Immovable Object with Metal Detector: " + PlannerTests.Describe(job.Result));
        Check(job.Result.Line.Any(a => a.Source == aura1.Id || state.Facts.Own.Hand.Any(c => c.EntityId == a.Source && c.CardId == "TTN_908")),
            "must cast Crusader Aura while keeping opponent board-locked: " + PlannerTests.Describe(job.Result));

        // Case B: Non-board-locked 2-Mage-secret board -> AI casts Oh, Manager! / Crusader Aura cleanly.
        var g2 = Fixture(CardClass.PALADIN, CardClass.MAGE);
        g2.Player1.BaseMana = 10; g2.Player1.UsedMana = 0;
        Entity.FromCard(g2.Player2, Cards.FromId("CFM_620"), zone: g2.Player2.SecretZone);
        Entity.FromCard(g2.Player2, Cards.FromId("EX1_295"), zone: g2.Player2.SecretZone);
        Board(g2, false, "CS2_146");
        Board(g2, false, "CS2_121");
        Entity.FromCard(g2.Player1, Cards.FromId("VAC_460"), zone: g2.Player1.HandZone);
        Entity.FromCard(g2.Player1, Cards.FromId("TTN_908"), zone: g2.Player1.HandZone);
        var state2 = FairBotState.Create(g2, 1, 71, DeckStyle.Combo, SecretOptions);
        var job2 = TurnPlanner.Job(state2, NpcCatalog.All[0], plan, 71, 5000);
        Run(job2);
        Check(job2.Result.Line.Any(a => a.Type == PlayerTaskType.PLAY_CARD),
            "must cast spells into 2 Mage secrets on normal board: " + PlannerTests.Describe(job2.Result));

        // Case C: Unaffordable quiet hold-extension must NOT evict an affordable original combat finalist.
        {
            var g3 = Fixture(CardClass.PALADIN, CardClass.MAGE);
            Board(g3, false, "CS2_146");
            var wisp1 = Entity.FromCard(g3.Player1, Cards.FromId("CS2_231"), zone: g3.Player1.HandZone);
            var wisp2 = Entity.FromCard(g3.Player1, Cards.FromId("CS2_231"), zone: g3.Player1.HandZone);
            var bolt = Entity.FromCard(g3.Player1, Cards.FromId("CS2_024"), zone: g3.Player1.HandZone);
            var root3 = View(g3);
            var killAction = root3.Actions.First(a => a.Source == bolt.Id && a.Target == g3.Player2.BoardZone[0].Id);
            var wisp1Action = root3.Actions.First(a => a.Source == wisp1.Id);
            var killedState = root3.Apply(killAction);
            var s1 = root3.Apply(wisp1Action);
            var wisp2Action = s1.Actions.First(a => a.Source == wisp2.Id);
            var s2 = s1.Apply(wisp2Action);

            var hold = new TurnLine { State = root3, Value = 10 };
            var failedNormal = new TurnLine { State = killedState, Actions = new List<BotAction> { killAction }, Value = 5 };
            var combatSlot = new TurnLine { State = killedState, Actions = new List<BotAction> { killAction }, Value = 20 };
            // Build a 2-step released quiet line whose RebuildNodes == 2 exceeds the exact remaining budget for combatSlot (RebuildNodes == 0).
            var origin0 = new TurnLine { State = root3 };
            var quietStep1 = new TurnLine { State = s1, Origin = origin0, Actions = new List<BotAction> { wisp1Action }, Value = 12 };
            var quietLine = new TurnLine { State = s2, Origin = quietStep1, Actions = new List<BotAction> { wisp1Action, wisp2Action }, Value = 15 };
            quietLine.Release(keepCombatKey: true);
            quietStep1.Release(keepCombatKey: true);
            Check(quietLine.RebuildNodes == 2 && combatSlot.RebuildNodes == 0, "fixture: quiet needs 2 rebuild nodes, combat needs 0");

            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var job3 = TurnPlanner.Job(root3, NpcCatalog.All[0], DeckPlans.PurePaladin, 71, 10000);
            var beam3 = (TurnBeam)typeof(TurnPlannerJob).GetField("beam", F).GetValue(job3);
            typeof(TurnBeam).GetField("<IsDone>k__BackingField", F).SetValue(beam3, true);
            beam3.Leaves.Clear();
            beam3.Leaves.AddRange(new[] { hold, failedNormal, combatSlot, quietLine });
            int replyK = (int)typeof(TurnPlannerJob).GetField("replyK", F).GetValue(job3);
            int replyNodes = (int)typeof(TurnPlannerJob).GetField("replyNodes", F).GetValue(job3);
            int exactForCombat = ReplyModel.SearchAllowance(replyK, replyNodes, combatSlot.NeedsActualReplay);
            typeof(TurnPlannerJob).GetField("normalReplyLimit", F).SetValue(job3, 2);
            typeof(TurnPlannerJob).GetField("holdLine", F).SetValue(job3, hold);
            typeof(TurnPlannerJob).GetField("holdStaticValue", F).SetValue(job3, hold.Value);
            typeof(TurnPlannerJob).GetField("originalHand", F).SetValue(job3, root3.Facts.Own.Hand.Select(c => c.EntityId).ToArray());
            typeof(TurnPlannerJob).GetField("leaves", F).SetValue(job3, new List<TurnLine> { failedNormal, hold, combatSlot });
            typeof(TurnPlannerJob).GetField("scored", F).SetValue(job3, new List<TurnLine> { failedNormal, hold });
            typeof(TurnPlannerJob).GetField("index", F).SetValue(job3, 2);
            // Leave exact room for combatSlot (0 rebuild + exactForCombat), 2 nodes short for quietLine (2 rebuild + exactForCombat).
            typeof(TurnPlannerJob).GetField("steps", F).SetValue(job3, 10000 - exactForCombat - 1);
            job3.StepNode();
            var activeLeaves = (List<TurnLine>)typeof(TurnPlannerJob).GetField("leaves", F).GetValue(job3);
            var activeReply = typeof(TurnPlannerJob).GetField("reply", F).GetValue(job3);
            Check(!activeLeaves.Contains(quietLine) && activeLeaves.Contains(combatSlot) && activeReply != null,
                "unaffordable quiet extension must not be inserted or abort an affordable combat finalist");
        }
    }

    // #976: NPC AI enumerates and uses Magnetic placements (left of eligible friendly Mechs / Beast for TTN_087)
    // across TurnPlanner, LethalSolver, BoundedFallbackJob, BotSearch, and FastFinish.
    public static void TestMagneticPlacementAndLethalAcrossPlanners()
    {
        // 1. TurnBeam enumerates left-of-Mech AND standalone right-end (while skipping non-Mech interior slots).
        {
            var g = Fixture(CardClass.PALADIN);
            Board(g, true, "CS2_182"); // pos 0: non-Mech
            var mech = Board(g, true, "GVG_085"); // pos 1: Mech
            Board(g, true, "CS2_182"); // pos 2: non-Mech
            var zilliax = Entity.FromCard(g.Player1, Cards.FromId("BOT_548"), zone: g.Player1.HandZone);
            g.Player1.UsedMana = 10 - zilliax.Cost;
            var plays = BeamPlacements(g, zilliax.Id);
            Check(plays.Select(a => a.Position).SequenceEqual(new[] { mech.ZonePosition, 3 }),
                "Magnetic minion must enumerate left-of-Mech (1) and standalone (3), got: " + string.Join(",", plays.Select(a => a.Position)));
        }

        // 2. Multi-race Magnetic (TTN_087 Absorbent Parasite: Mech + Beast) enumerates both Beast and Mech host slots.
        {
            var g = Fixture(CardClass.HUNTER);
            var beast = Board(g, true, "CS2_120"); // pos 0: Beast (River Crocolisk)
            Board(g, true, "CS2_182"); // pos 1: non-Mech/non-Beast
            var mech = Board(g, true, "GVG_085"); // pos 2: Mech
            var parasite = Entity.FromCard(g.Player1, Cards.FromId("TTN_087"), zone: g.Player1.HandZone);
            g.Player1.UsedMana = 10 - parasite.Cost;
            var plays = BeamPlacements(g, parasite.Id);
            Check(plays.Select(a => a.Position).SequenceEqual(new[] { beast.ZonePosition, mech.ZonePosition, 3 }),
                "TTN_087 must enumerate Beast (0), Mech (2), and standalone (3), got: " + string.Join(",", plays.Select(a => a.Position)));
        }

        // 3. Full 7-minion board with 2 friendly Mechs enumerates BOTH Mech host slots.
        {
            var g = Fixture(CardClass.PALADIN);
            Board(g, true, "CS2_182");
            var mech1 = Board(g, true, "GVG_085"); // pos 1
            Board(g, true, "CS2_182");
            Board(g, true, "CS2_182");
            var mech2 = Board(g, true, "GVG_085"); // pos 4
            Board(g, true, "CS2_182");
            Board(g, true, "CS2_182");
            var glow = Entity.FromCard(g.Player1, Cards.FromId("BOT_906"), zone: g.Player1.HandZone);
            g.Player1.UsedMana = 10 - glow.Cost;
            var plays = BeamPlacements(g, glow.Id);
            Check(plays.Select(a => a.Position).SequenceEqual(new[] { mech1.ZonePosition, mech2.ZonePosition }),
                "full-board Magnetic must enumerate both Mech host slots (1, 4), got: " + string.Join(",", plays.Select(a => a.Position)));
        }

        // 4. Magnetic lethal: ready 1/2 Mech + Zilliax (3/2 Rush/Magnetic, cannot go face standalone) vs 4 HP enemy hero.
        {
            var g = Fixture(CardClass.PALADIN);
            g.Player1.Hero.HeroPower.IsExhausted = true;
            g.Player2.Hero.Damage = 26; // 4 HP
            Board(g, true, "CS2_182", false); // pos 0: exhausted non-Mech
            var mech = Board(g, true, "GVG_085", true); // pos 1: ready 1/2 Mech
            var zilliax = Entity.FromCard(g.Player1, Cards.FromId("BOT_548"), zone: g.Player1.HandZone);
            g.Player1.BaseMana = 5; g.Player1.UsedMana = 0;

            var state = View(g);
            var lethal = LethalSolver.Find(state, 500);
            Check(lethal.Outcome == LethalOutcome.Found && lethal.Line.Count >= 2
                && lethal.Line[0].Type == PlayerTaskType.PLAY_CARD && lethal.Line[0].Source == zilliax.Id
                && lethal.Line[0].Position == mech.ZonePosition,
                "LethalSolver must magnetize Zilliax onto ready Mech at pos 1 for lethal: " + lethal.Outcome + " " + string.Join(";", lethal.Line));

            var plan = TurnPlanner.Job(state, NpcCatalog.All[0], DeckPlans.PurePaladin, 71, 3000);
            Run(plan);
            Check(plan.Result.Line.Count >= 2 && plan.Result.Line[0].Source == zilliax.Id
                && plan.Result.Line[0].Position == mech.ZonePosition,
                "TurnPlanner must magnetize Zilliax onto ready Mech for lethal: " + PlannerTests.Describe(plan.Result));

            // Execute on live game to confirm exact lethal.
            var live = g.CloneExact();
            foreach (var step in plan.Result.Line)
                Check(live.Process(step.Resolve(live.Player1.Options())), "apply step " + step);
            Check(live.Player1.PlayState == PlayState.WON, "Magnetic lethal line wins the game");

            // FastFinish.Choose must also find Magnetic lethal before spending the 1-attack face swing.
            var ffGame = g.CloneExact();
            var ffState = View(ffGame);
            var ffStep1 = FastFinish.Choose(ffState, ffState.Actions, out string ffKind1);
            Check(ffKind1 == FastFinish.Mana && ffStep1 != null && ffStep1.Type == PlayerTaskType.PLAY_CARD
                && ffStep1.Source == zilliax.Id && ffStep1.Position == mech.ZonePosition,
                "FastFinish.Choose must magnetize Zilliax before attacking for lethal: " + ffKind1 + " " + ffStep1);
            Check(ffGame.Process(ffStep1.Resolve(ffGame.Player1.Options())), "apply FastFinish Magnetic step");
            var ffState2 = View(ffGame);
            var ffStep2 = FastFinish.Choose(ffState2, ffState2.Actions, out string ffKind2);
            Check(ffKind2 == FastFinish.Attack && ffStep2 != null && ffStep2.Type == PlayerTaskType.MINION_ATTACK
                && ffStep2.Target == ffGame.Player2.Hero.Id,
                "FastFinish.Choose must finish lethal attack after magnetizing: " + ffKind2 + " " + ffStep2);
            Check(ffGame.Process(ffStep2.Resolve(ffGame.Player1.Options())) && ffGame.Player1.PlayState == PlayState.WON,
                "FastFinish Magnetic lethal sequence wins the game");
        }

        // 5. Multi-slot board: BotSearch & BoundedFallbackJob must keep only host slot + 1 standalone (not redundant standalone slots).
        {
            var g = Fixture(CardClass.PALADIN);
            g.Player1.Hero.HeroPower.IsExhausted = true;
            g.Player2.Hero.Damage = 26; // 4 HP
            for (int i = 0; i < 4; i++) Board(g, true, "CS2_182", false); // pos 0..3: non-Mechs
            var mech = Board(g, true, "GVG_085", true); // pos 4: ready 1/2 Mech
            var zilliax = Entity.FromCard(g.Player1, Cards.FromId("BOT_548"), zone: g.Player1.HandZone);
            g.Player1.BaseMana = 5; g.Player1.UsedMana = 0;
            var state = View(g);
            // With narrow width=3, redundant standalone slots 0..3 would crowd out host pos 4 if unfiltered.
            var fb = new BoundedFallbackJob(state, state.Actions, evaluator: new DeckPlanEvaluator(DeckPlans.PurePaladin));
            while (!fb.IsDone) fb.StepNode();
            var zilliaxCompared = fb.Compared.Where(p => p.Key.Source == zilliax.Id).Select(p => p.Key.Position).OrderBy(x => x).ToArray();
            Check(zilliaxCompared.SequenceEqual(new[] { mech.ZonePosition, 5 }),
                "BoundedFallbackJob must compare only host slot (4) and standalone (5), got: " + string.Join(",", zilliaxCompared));
            var bs = BotSearch.Choose(state, new BotBudget(2, 3, 200, 2000));
            Check(bs.Action.Type == PlayerTaskType.PLAY_CARD && bs.Action.Source == zilliax.Id && bs.Action.Position == mech.ZonePosition,
                "BotSearch at narrow width=3 must retain Magnetic host slot 4 for lethal: " + bs.Action);
        }

        // 6. Fallback / BotSearch / FastFinish preserve Magnetic host placement on full board.
        {
            var g = Fixture(CardClass.PALADIN);
            g.Player1.Hero.HeroPower.IsExhausted = true;
            Board(g, true, "CS2_182", false);
            var mech = Board(g, true, "GVG_085", false);
            for (int i = 0; i < 5; i++) Board(g, true, "CS2_182", false); // full 7-minion board
            var glow = Entity.FromCard(g.Player1, Cards.FromId("BOT_906"), zone: g.Player1.HandZone);
            g.Player1.BaseMana = 1; g.Player1.UsedMana = 0;
            var state = View(g);

            var fb = new BoundedFallbackJob(state, state.Actions, evaluator: new DeckPlanEvaluator(DeckPlans.PurePaladin));
            while (!fb.IsDone) fb.StepNode();
            Check(fb.Result.Type == PlayerTaskType.PLAY_CARD && fb.Result.Source == glow.Id && fb.Result.Position == mech.ZonePosition,
                "BoundedFallbackJob magnetizes onto Mech on full board: " + fb.Result);

            var ff = FastFinish.Choose(state, state.Actions, out _);
            Check(ff != null && ff.Source == glow.Id && ff.Position == mech.ZonePosition,
                "FastFinish magnetizes onto Mech on full board: " + ff);

            var bs = BotSearch.Choose(state, new BotBudget(2, 8, 200, 2000));
            Check(bs.Action.Source == glow.Id && bs.Action.Position == mech.ZonePosition,
                "BotSearch magnetizes onto Mech on full board: " + bs.Action);
        }
    }

    // #71: Turn-dependent reply-leaf initiative discount (respecting Taunt, Stealth, Immune, Untouchable)
    // and winning-board position test where the bot attacks instead of self-clearing with Typhoon.
    public static void TestReplyInitiativeDiscountAndWinningBoardAttack()
    {
        var eval = new DeckPlanEvaluator(DeckPlans.DragonWarrior);

        // 1. Turn-dependent discount at reply leaf (answersNext == true) and behind-Taunt / untargetable exclusions.
        double ReplyDiff(int turn, Action<Game> setup)
        {
            var empty = Fixture(CardClass.DRUID, CardClass.DEATHKNIGHT);
            empty.Turn = turn;
            var withEnemy = empty.CloneExact();
            setup(withEnemy);
            double Value(Game game)
            {
                var leaf = View(game);
                var ended = leaf.ForReplyEndTurn();
                var sample = Enumerable.Repeat("CS2_182", ended.Facts.Opponent.Hand.Count(c => c.Unknown)).ToArray();
                var reply = ended.Determinize(sample, 71).ForReply();
                var replyOver = reply.ForReplyEndTurn(); // opponent ended reply -> back to bot's turn (answersNext == true)
                return eval.ReplyValue(replyOver.Facts, leaf.Facts, replyOver.ForReplyHand(leaf.Facts));
            }
            return Value(empty) - Value(withEnemy); // positive = enemy board cost
        }

        double costTurn8 = ReplyDiff(8, g => Board(g, false, "CS2_200"));
        double costTurn18 = ReplyDiff(18, g => Board(g, false, "CS2_200"));
        Check(costTurn18 < costTurn8 - 3.0,
            $"turn 18 exposed enemy Ogre must cost significantly less at reply leaf than turn 8: t8={costTurn8:F2} t18={costTurn18:F2}");

        // Stealth / Immune / Untouchable enemy minion earns zero initiative credit at turn 18.
        double stealthT8 = ReplyDiff(8, g => { var m = Board(g, false, "CS2_200"); m.HasStealth = true; });
        double stealthT18 = ReplyDiff(18, g => { var m = Board(g, false, "CS2_200"); m.HasStealth = true; });
        Check(Math.Abs(stealthT8 - stealthT18) < 1e-6,
            $"Stealth enemy minion must earn zero reply initiative credit: t8={stealthT8:F2} t18={stealthT18:F2}");

        // Non-Taunt Ogre behind an enemy Taunt earns zero credit; only the Taunt itself is attackable.
        double tauntOnlyT8 = ReplyDiff(8, g => Board(g, false, "CS2_179"));
        double tauntPlusOgreT8 = ReplyDiff(8, g => { Board(g, false, "CS2_179"); Board(g, false, "CS2_200"); });
        double tauntOnlyT18 = ReplyDiff(18, g => Board(g, false, "CS2_179"));
        double tauntPlusOgreT18 = ReplyDiff(18, g => { Board(g, false, "CS2_179"); Board(g, false, "CS2_200"); });
        double ogreBehindTauntT8 = tauntPlusOgreT8 - tauntOnlyT8;
        double ogreBehindTauntT18 = tauntPlusOgreT18 - tauntOnlyT18;
        Check(Math.Abs(ogreBehindTauntT18 - ogreBehindTauntT8) < 1e-6,
            $"Ogre behind Taunt at turn 18 must keep full un-discounted cost: t8={ogreBehindTauntT8:F2} t18={ogreBehindTauntT18:F2}");
        Check(tauntOnlyT18 < tauntOnlyT8 - 3.0,
            $"the Taunt minion itself is directly attackable and earns the turn-18 credit: t8={tauntOnlyT8:F2} t18={tauntOnlyT18:F2}");

        // 2. Winning board + symmetric board clear (carved Typhoon Treant) + big rebuild in hand: bot attacks, never self-clears.
        foreach (bool enemyTaunt in new[] { false, true })
        {
            var g = Fixture(CardClass.DRUID, CardClass.DEATHKNIGHT);
            g.Turn = 17;
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
            g.Player2.Hero.Damage = 9; // 21 HP
            // 24-attack ready board
            for (int i = 0; i < 4; i++) Board(g, true, "CS2_200", true); // 4x 6/7 = 24 attack
            if (enemyTaunt)
            {
                var taunt = Board(g, false, "CORE_RLK_506"); // 8/6 Taunt
                taunt.AttackDamage = 8; taunt.BaseHealth = 6; taunt.HasTaunt = true;
            }
            var treant = Entity.FromCard(g.Player1, Cards.FromId("MEND_046t"), zone: g.Player1.HandZone);
            var typhoon = Cards.FromId("EDR_232");
            var carved = PayloadRules.StoreCard(treant, 1, typhoon,
                PayloadPolicy.Copy | PayloadPolicy.Silence | PayloadPolicy.ShowOwner);
            treant[GameTag.TAG_SCRIPT_DATA_NUM_1] = carved.Id;
            // Big rebuild card in hand alongside Typhoon
            var rebuild = (Minion)Entity.FromCard(g.Player1, Cards.FromId("CATA_470t1"), zone: g.Player1.HandZone);
            rebuild.AttackDamage = 7; rebuild.BaseHealth = 7; rebuild.Cost = 8;
            g.AuraUpdate();

            foreach (int seed in new[] { 71, 1, 2, 3, 4 })
            {
                var state = FairBotState.Create(g, 1, seed, DeckStyle.Tempo, SecretOptions);
                var job = TurnPlanner.Job(state, NpcCatalog.All[0], DeckPlans.DragonWarrior, seed, 5000);
                Run(job);
                Check(!job.Result.Line.Any(a => a.Type == PlayerTaskType.PLAY_CARD && a.Source == treant.Id),
                    $"must not self-clear winning board with Typhoon (taunt={enemyTaunt}, seed={seed}): " + PlannerTests.Describe(job.Result));
                Check(job.Result.Line.Any(a => a.Type == PlayerTaskType.MINION_ATTACK),
                    $"must attack with winning board (taunt={enemyTaunt}, seed={seed}): " + PlannerTests.Describe(job.Result));
            }
        }
    }
}
