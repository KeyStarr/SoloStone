using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Opponents;
using SoloStoneMods.Duels.Engine;
using SoloStoneMods.Duels.Engine.Ai;
using SoloStoneMods.Duels.Content;

/// <summary>
/// 0.25 in-match AI of virtual opponents (src\Engine\Ai): SoloStone's GoldenPilot with a plan derived from the Duels deck,
/// the skill tier and the personality; DuelsTurnController's guaranteed turn resolution. Headless, real engine, both seats AI.
/// Sizes: DUELS_AI_MATCHES (tournament matches, default 36). Budgets in the tournament are reduced for speed (stated in the
/// report); lethal/fairness tests use the full golden budget. Writes docs\virtual-opponents-tournament.md.
/// </summary>
public static partial class DuelsTests
{
    static readonly Budget FastBudget = new Budget(2400, 900, 200, 3, 2, 30, 6);
    static readonly Budget FullBudget = new Budget(28000, 7000, 500, 8, 3, 160, 16);
    static readonly StringBuilder aiReport = new StringBuilder();

    static void RunOpponentAiTests()
    {
        OppSetup("Standard");
        try
        {
            Run("opponent AI: a brain for every style (plan from the Duels deck, skill tier, personality)", AiBrains, null);
            Run("opponent AI: simple lethal with minion attacks is taken", AiSimpleLethal, null);
            Run("opponent AI: multi-card lethal (minion + burn spell) is taken", AiMultiLethal, null);
            Run("opponent AI: lethal through a Taunt (remove it, then attack)", AiTauntLethal, null);
            Run("opponent AI: removes a threat that would kill it instead of racing", AiRemovesThreat, null);
            Run("opponent AI: fairness - the decision does not change with the opponent's hidden hand", AiFairness, null);
            Run("opponent AI: failure recovery 0.25 - illegal action, no-progress loop, repeated-state loop, search budget overrun and exception each recover through their own path", AiRecovery, null);
            Run("rewind guard 0.25: a Rewind card beside a start-of-game treasure aura resolves (no snapshot exception)", AiRewindGuard, null);
            Run("opponent AI: virtual opponents play complete Duels matches (hero powers, treasures, choices, no freeze)", AiTournament, null);
        }
        finally
        {
            try { WriteAiReport(); } catch (Exception e) { Console.WriteLine("  ai report: " + e.Message); }
            OppTeardown();
        }
    }

    static string FirstCard(params string[] ids)
    {
        foreach (var id in ids) { try { var c = Cards.FromId(id); if (c != null && c.Implemented) return id; } catch (Exception) { } }
        throw new Exception("none of " + string.Join(",", ids) + " exists");
    }

    static DuelsBrain TestBrain(string style, Budget budget)
    {
        var o = new OpponentSetup { Class = "PALADIN", HeroCardId = "HERO_04", Name = "TestPilot", Style = style, Playstyle = "VALUE", RiskTolerance = 0.5,
            AiSkillTier = "elite", Deck = Enumerable.Repeat(filler, 20).ToList() };
        return DuelsNpcFactory.Create(o, "duels-test-" + style, 7, budget, false);
    }

    static void ReadyMinion(Minion m) { m.IsExhausted = false; }

    static AiMatchStats PlayAiTurn(Game g, DuelsBrain brain)
    {
        var c = new DuelsTurnController { StopAfterTurn = g.Turn, KeepTrace = true };
        return c.Play(g, brain, brain);
    }

    static void AiBrains()
    {
        var lines = new List<string>();
        foreach (var st in new[] { "AGGRO", "TEMPO", "MIDRANGE", "CONTROL", "COMBO" })
        {
            var o = oppGen.Generate(OppPlayerRun(700 + st.Length, 3, 1), 5);
            o.Style = st;
            var b = DuelsNpcFactory.Create(o, "duels-brain-" + st, 3, null, true);
            Check(b.Plan != null && b.Plan.CardRoles.Count > 0, st + ": no card roles derived");
            Check(b.Entry.Tags.Archetype == DuelsNpcFactory.ArchetypeFor(st), st + ": archetype mapping");
            Check(b.Profile.DisplayName == o.Name && b.Profile.PlanId == b.Plan.Id, st + ": profile");
            Check(b.Pilot != null, st + ": pilot");
            lines.Add(b.Describe());
        }
        foreach (var d in new[] { "Casual", "Standard", "Competitive" })
            foreach (var tier in OpponentGenerator.VirtualSettings.Modes[d].SkillTiers)
                Check(DuelsNpcFactory.Skills.Find(tier) != null, "SoloStone skill tier missing: " + tier);
        aiReport.AppendLine("## Brains").AppendLine().AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
    }

    static void AiSimpleLethal()
    {
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
        string yeti = FirstCard("CS2_182", "CORE_CS2_182");
        ReadyMinion(ToBoard(g.Player1, yeti)); ReadyMinion(ToBoard(g.Player1, yeti));
        g.Player2.Hero.Damage = g.Player2.Hero.BaseHealth - 8;
        var st = PlayAiTurn(g, TestBrain("MIDRANGE", FullBudget));
        Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON, "lethal missed: " + st.Describe() + " | " + string.Join(" ; ", st.Trace.ToArray()));
    }

    static void AiMultiLethal()
    {
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
        string yeti = FirstCard("CS2_182", "CORE_CS2_182"), fireball = FirstCard("CS2_029", "CORE_CS2_029");
        ReadyMinion(ToBoard(g.Player1, yeti));
        ToHand(g.Player1, fireball); ToHand(g.Player1, yeti);
        Mana(g.Player1, 5);
        g.Player2.Hero.Damage = g.Player2.Hero.BaseHealth - 10;
        var st = PlayAiTurn(g, TestBrain("CONTROL", FullBudget));
        Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON, "multi-card lethal missed: " + st.Describe() + " | " + string.Join(" ; ", st.Trace.ToArray()));
    }

    static void AiTauntLethal()
    {
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
        string yeti = FirstCard("CS2_182", "CORE_CS2_182"), fireball = FirstCard("CS2_029", "CORE_CS2_029"), taunt = FirstCard("CS2_179", "CORE_CS2_179");
        ReadyMinion(ToBoard(g.Player1, yeti)); ReadyMinion(ToBoard(g.Player1, yeti));
        ToBoard(g.Player2, taunt);
        ToHand(g.Player1, fireball);
        Mana(g.Player1, 4);
        g.Player2.Hero.Damage = g.Player2.Hero.BaseHealth - 8;
        var st = PlayAiTurn(g, TestBrain("MIDRANGE", FullBudget));
        Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON, "lethal through Taunt missed: " + st.Describe() + " | " + string.Join(" ; ", st.Trace.ToArray()));
    }

    static void AiRemovesThreat()
    {
        int ok = 0, n = 0;
        var notes = new List<string>();
        foreach (var style in new[] { "CONTROL", "MIDRANGE", "TEMPO" })
        {
            var g = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
            string fireball = FirstCard("CS2_029", "CORE_CS2_029"), big = FirstCard("CS2_186", "CORE_CS2_186");   // War Golem 7/7
            var threat = ToBoard(g.Player2, big);
            threat.AttackDamage = 6; threat.BaseHealth = 6;
            ToHand(g.Player1, fireball);
            ToHand(g.Player1, filler);
            Mana(g.Player1, 6);
            g.Player1.Hero.Damage = g.Player1.Hero.BaseHealth - 5;   // 5 health: the 6-attack minion kills next turn
            var st = PlayAiTurn(g, TestBrain(style, FullBudget));
            n++;
            int enemyAttack = g.Player2.BoardZone.Sum(m => m.AttackDamage);
            int myHealth = g.Player1.Hero.Health + g.Player1.Hero.Armor;
            bool blocked = g.Player1.BoardZone.Any(m => m.HasTaunt);
            if (enemyAttack < myHealth || blocked) ok++;
            notes.Add(style + ": enemy attack " + enemyAttack + " vs own health " + myHealth + (blocked ? " (taunt)" : "") + " | " + string.Join(" ; ", st.Trace.ToArray()));
        }
        Check(ok == n, "did not deal with a lethal threat: " + string.Join(" || ", notes.ToArray()));
    }

    static void AiFairness()
    {
        // the same position; only the identity of a card in the OPPONENT's hidden hand differs
        var brain = TestBrain("MIDRANGE", FullBudget);
        string yeti = FirstCard("CS2_182", "CORE_CS2_182"), fireball = FirstCard("CS2_029", "CORE_CS2_029");
        string hiddenA = FirstCard("CS2_032", "CORE_CS2_032"), hiddenB = FirstCard("EX1_312", "CORE_EX1_312");   // Flamestrike vs Twisting Nether
        var actions = new List<string>();
        foreach (var hidden in new[] { hiddenA, hiddenB })
        {
            var g = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
            ReadyMinion(ToBoard(g.Player1, yeti));
            ToHand(g.Player1, fireball); ToHand(g.Player1, yeti);
            Mana(g.Player1, 7);
            ToHand(g.Player2, hidden);
            var d = DuelsTurnController.DecideOnce(g, brain, 1);
            actions.Add(d.Action.ToString());
        }
        Check(actions[0] == actions[1], "the decision depends on the opponent's hidden hand: " + actions[0] + " vs " + actions[1]);
    }

    /// <summary>0.25: deterministic test pilots that misbehave on purpose, each exercising ONE recovery path of DuelsTurnController.
    /// "illegal": returns a card play that is no longer legal (the first card it ever played, forever). "noop": returns the same
    /// legal action every time while the controller's ProcessHook accepts it and changes nothing (an engine that does not
    /// progress). "cycle": every action toggles the hero's Armor up and down through ProcessHook, so the same state comes back
    /// (a loop with no net progress). "budget": reports far more search nodes than allowed. "throw": throws every time.
    /// Otherwise (before the failure condition can apply) each returns a legal action.</summary>
    sealed class BadPilot : IGoldenPilot
    {
        public string Mode;
        private BotAction stale;
        public int Calls;
        public GoldenDecision Decide(FairBotState view, GoldenContext ctx)
        {
            Calls++;
            if (Mode == "throw") throw new InvalidOperationException("test pilot failure");
            var nonEnd = view.Actions.FirstOrDefault(x => x.Type != PlayerTaskType.END_TURN);
            var any = nonEnd ?? view.Actions.First();
            if (Mode == "illegal")
            {
                var play = view.Actions.FirstOrDefault(x => x.Type == PlayerTaskType.PLAY_CARD);
                if (stale == null && play != null) { stale = play; return Forced(play, 0); }
                return Forced(stale ?? any, 0);
            }
            if (Mode == "budget") return Forced(any, 50000000);
            return Forced(any, 0);   // noop / cycle
        }
        static GoldenDecision Forced(BotAction a, int nodes) { return new GoldenDecision(a, 0, nodes, 0, "Forced", null, new KeyValuePair<BotAction, double>[0]); }
        public IReadOnlyList<int> Mulligan(IGoldenMulliganView view, GoldenContext ctx) { return new List<int>(); }
    }

    static void AiRecovery()
    {
        var lines = new List<string>();
        foreach (var mode in new[] { "illegal", "noop", "cycle", "budget", "throw" })
        {
            var a = oppGen.Generate(OppPlayerRun(900, 2, 1), 4);
            var b = oppGen.Generate(OppPlayerRun(901, 2, 1), 4);
            var g = AiGame(AiMatch(a, b, 11), 11);
            var good = DuelsNpcFactory.Create(b, "duels-recovery-good", 3, FastBudget, false);
            var bad = DuelsNpcFactory.Create(a, "duels-recovery-bad", 3, FastBudget, false);
            var pilot = new BadPilot { Mode = mode };
            bad.Pilot = pilot;
            int badId = g.Player1.PlayerId;
            bool up = false;
            var c = new DuelsTurnController { MaxTurns = mode == "noop" || mode == "cycle" ? 12 : 40, MaxActionsPerTurn = 30, MaxNodesPerDecision = 1000000 };
            if (mode == "noop")
                c.ProcessHook = (game, task) => game.CurrentPlayer.PlayerId == badId ? true : game.Process(task);     // accepted, nothing changes
            if (mode == "cycle")
                c.ProcessHook = (game, task) =>
                {
                    if (game.CurrentPlayer.PlayerId != badId) return game.Process(task);
                    var hero = game.CurrentPlayer.Hero;
                    hero.Armor = up ? hero.Armor - 1 : hero.Armor + 1;   // A -> B -> A ...: a change each step, the same state again
                    up = !up;
                    return true;
                };
            var st = c.Play(g, bad, good);
            Check(st.Error.Length == 0, mode + ": " + st.Error);
            Check(st.Completed || st.TurnCap, mode + ": match neither ended nor reached the turn cap");
            Check(pilot.Calls > 0, mode + ": the test pilot was never asked");
            // the intended failure mechanism must have been exercised, and through its own recovery path
            switch (mode)
            {
                case "illegal": Check(st.InvalidActions > 0, "illegal: no illegal action detected"); Check(st.PilotErrors == 0, "illegal: counted as pilot errors (" + st.PilotErrors + ")"); break;
                case "noop": Check(st.NoProgress > 0, "noop: no-progress detection never fired"); break;
                case "cycle": Check(st.RepeatedStates > 0, "cycle: repeated-state detection never fired"); Check(st.NoProgress == 0, "cycle: counted as no-progress"); break;
                case "budget": Check(st.BudgetOverruns > 0, "budget: no budget overrun detected"); Check(st.PilotErrors == 0 && st.InvalidActions == 0, "budget: wrong path"); break;
                case "throw": Check(st.PilotErrors > 0, "throw: no pilot error recorded"); break;
            }
            Check(st.Fallbacks > 0, mode + ": no fallback recorded");
            // turns complete: End Turn is processed instead of the match freezing
            Check(st.TurnsEnded >= Math.Min(st.Turns - 1, 4), mode + ": only " + st.TurnsEnded + " turns ended in " + st.Turns);
            lines.Add(mode + ": " + st.Describe() + "; turns ended " + st.TurnsEnded + "; last fallback " + st.LastFallback);
        }
        aiReport.AppendLine("## Failure recovery").AppendLine().AppendLine("Each test pilot misbehaves in one way on purpose; the test fails if its recovery counter stays 0.").AppendLine()
            .AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
    }

    static void AiRewindGuard()
    {
        Check(DuelsRewindGuard.Installed, "guard not installed: " + DuelsRewindGuard.InstallError);
        Check(DuelsRewindGuard.Target == 3, "guard is on the " + DuelsRewindGuard.Target + "-parameter TryBegin; SoloStone 0.3.0 Game.Process calls TryBegin(Game, PlayerTask, out bool)");
        var rewind = Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Type == CardType.MINION && c[GameTag.REWIND] == 1 && c.Cost <= 6
            && !c.RequiresTarget && !c.RequiresTargetIfAvailable).OrderBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(rewind != null, "no Rewind minion in the engine");
        var g = OpeningGame(1);
        var src = registry.AddPassiveSources(g.Player1, new[] { FinalTreasures2.DragonAffinity }, false);
        Check(src.Count == 1, "passive source");
        AnswerMulligans(g);
        bool snapshotBlocked = false;
        try { g.SaveSnapshot(); } catch (NotSupportedException) { snapshotBlocked = true; }
        var card = ToHand(g.Player1, rewind.Id);
        Mana(g.Player1, 10);
        int before = DuelsRewindGuard.Skipped;
        var task = g.Player1.Options().OfType<PlayCardTask>().FirstOrDefault(t => t.Source == card);
        Check(task != null, "Rewind card not playable");
        Check(g.Process(task), "engine refused the Rewind card");
        Check(card.Zone == g.Player1.BoardZone, "the Rewind minion did not resolve: " + card.Zone);
        Check(!snapshotBlocked || DuelsRewindGuard.Skipped == before + 1, "guard did not handle the blocked snapshot");
        aiReport.AppendLine("## Rewind guard").AppendLine().AppendLine("- " + rewind.Id + " (" + rewind.Name + ") beside Dragon Affinity: snapshot " + (snapshotBlocked ? "blocked by the treasure aura -> Rewind skipped, card resolved" : "possible -> normal Rewind")).AppendLine();
    }

    static MatchSetup AiMatch(OpponentSetup a, OpponentSetup b, long seed)
    {
        int health = Math.Max(a.Health, b.Health);
        a.Health = health; b.Health = health;
        return new MatchSetup { RunId = "ai", MatchNumber = 1, Seed = seed, PlayerHeroCardId = a.HeroCardId, PlayerHeroPowerId = a.HeroPowerId, PlayerHealth = health,
            PlayerDeck = new List<string>(a.Deck), PlayerPassives = new List<string>(a.Passives), PlayerWins = a.SimWins, Opponent = b };
    }

    static Game AiGame(MatchSetup s, int seed)
    {
        var config = new GameConfig { FormatType = FormatType.FT_WILD, StartPlayer = seed % 2 + 1, Shuffle = true, SkipMulligan = false, History = false, Logging = false, RandomSeed = seed };
        MatchConfigurator.Apply(config, s, catalog);
        config.RandomSeed = seed;
        var g = new Game(config);
        g.StartGame();
        registry.ApplyRunUpgrades(g, s.PlayerWins, s.Opponent.Difficulty);
        registry.ActivatePassiveHeroPowers(g);
        registry.AddPassiveSources(g.Player1, s.PlayerPassives);
        registry.AddPassiveSources(g.Player2, s.Opponent.Passives);
        AnswerMulligans(g);
        return g;
    }

    static void AiTournament()
    {
        int matches = EnvInt("DUELS_AI_MATCHES", 16);   // 0.25: bounded smoke tournament (10-20 matches)
        var sw = Stopwatch.StartNew();
        var byStyle = new Dictionary<string, int[]>();      // style -> [wins, games]
        var byPair = new Dictionary<string, int[]>();       // "A vs B" -> [A wins, games]
        var byCat = new Dictionary<string, int[]>();
        int completed = 0, turnCaps = 0, errors = 0, fallbacks = 0, invalid = 0, illegal = 0, overruns = 0, heroPowers = 0, choices = 0, decisions = 0, passivesSeen = 0;
        double maxMs = 0, totalMs = 0; long turns = 0;
        var errorLines = new List<string>();
        var aiTierWins = new Dictionary<string, int[]>();
        var seatStyles = new Dictionary<string, int>(StringComparer.Ordinal); int secondary = 0;
        int from = Math.Max(0, EnvInt("DUELS_AI_FROM", 1) - 1);   // diagnostics: start at match N (1-based)
        bool trace = Environment.GetEnvironmentVariable("DUELS_AI_TRACE") == "1";
        for (int i = from; i < matches; i++)
        {
            int w = (i * 5) % 11, l = i % 3;
            var a = oppGen.Generate(OppPlayerRun(40000 + i, w, l), 1 + w + l);
            var b = oppGen.Generate(OppPlayerRun(60000 + i, w, l), 1 + w + l);
            if (a.VirtualPlayerId == b.VirtualPlayerId) b = oppGen.Generate(OppPlayerRun(80000 + i, w, l), 2 + w + l);
            var setup = AiMatch(a, b, 100 + i);
            Game g;
            try { g = AiGame(setup, 100 + i); }
            catch (Exception e) { errors++; errorLines.Add("setup " + i + ": " + e.GetBaseException().Message); continue; }
            passivesSeen += a.Passives.Count + b.Passives.Count;
            foreach (var o in new[] { a, b }) { int n; seatStyles.TryGetValue(o.Style ?? "-", out n); seatStyles[o.Style ?? "-"] = n + 1; if (o.SecondaryPackage != null) secondary++; }
            var ba = DuelsNpcFactory.Create(a, "duels-t-a" + i, 100 + i, FastBudget, true);
            var bb = DuelsNpcFactory.Create(b, "duels-t-b" + i, 200 + i, FastBudget, true);
            var mt = Stopwatch.StartNew();
            var ctl = new DuelsTurnController { MaxMatchSeconds = 300 };
            if (trace) { Console.WriteLine("     match " + (i + 1) + " decks: A " + string.Join(",", a.Deck.ToArray()) + " passives " + string.Join(",", a.Passives.ToArray())
                + " | B " + string.Join(",", b.Deck.ToArray()) + " passives " + string.Join(",", b.Passives.ToArray())); ctl.Echo = line => { Console.WriteLine("       " + line); Console.Out.Flush(); }; }
            var st = ctl.Play(g, ba, bb);
            Console.WriteLine("     match " + (i + 1) + "/" + matches + ": " + (a.ArchetypeName ?? a.Class) + " vs " + (b.ArchetypeName ?? b.Class) + " -> " + st.Result
                + " turns " + st.Turns + " decisions " + st.Decisions + " in " + N1(mt.Elapsed.TotalSeconds) + " s" + (st.Error.Length > 0 ? " ERROR " + st.Error : ""));
            if (st.Error.Length > 0) { errors++; errorLines.Add("match " + i + " (" + a.ArchetypeName + " vs " + b.ArchetypeName + "): " + st.Error + " last " + st.LastAction); }
            if (st.Completed) completed++; else if (st.TurnCap) turnCaps++;
            fallbacks += st.Fallbacks; invalid += st.EngineRefused; illegal += st.InvalidActions; overruns += st.BudgetOverruns; heroPowers += st.HeroPowers; choices += st.Choices; decisions += st.Decisions;
            maxMs = Math.Max(maxMs, st.MaxDecisionMs); totalMs += st.TotalMs; turns += st.Turns;
            if (!st.Completed) continue;
            bool aWon = g.Player1.PlayState == PlayState.WON, bWon = g.Player2.PlayState == PlayState.WON;
            Tally(byStyle, a.Style, aWon); Tally(byStyle, b.Style, bWon);
            Tally(byCat, a.ArchetypeCategory ?? "none", aWon); Tally(byCat, b.ArchetypeCategory ?? "none", bWon);
            Tally(aiTierWins, a.AiSkillTier ?? "-", aWon); Tally(aiTierWins, b.AiSkillTier ?? "-", bWon);
            string key = string.CompareOrdinal(a.Style, b.Style) <= 0 ? a.Style + " vs " + b.Style : b.Style + " vs " + a.Style;
            bool firstWon = string.CompareOrdinal(a.Style, b.Style) <= 0 ? aWon : bWon;
            if (a.Style != b.Style) Tally(byPair, key, firstWon);
        }
        Check(errors == 0, errors + " errors: " + string.Join(" | ", errorLines.Take(5).ToArray()));
        Check(completed + turnCaps == matches - from && completed >= (matches - from) * 0.9, "completed " + completed + ", turn caps " + turnCaps + " of " + (matches - from));
        Check(heroPowers > 0, "no hero power used");
        Check(invalid <= decisions / 50 + 1, "engine refused " + invalid + " AI actions");
        aiReport.AppendLine("## Tournament (" + matches + " matches, Standard opponents at their simulated records)").AppendLine()
            .AppendLine("- completed " + completed + ", turn cap " + turnCaps + ", errors " + errors + "; decisions " + decisions + " (choices " + choices + "), fallbacks " + fallbacks
                + ", engine-refused actions " + invalid + ", illegal pilot actions " + illegal + ", budget overruns " + overruns + ", hero power uses " + heroPowers + ", opponents' passive treasures in play " + passivesSeen)
            .AppendLine("- mean turns " + N1(turns / (double)Math.Max(1, matches)) + "; slowest decision " + N1(maxMs) + " ms; mean decision " + N1(totalMs / Math.Max(1, decisions)) + " ms; total " + N1(sw.Elapsed.TotalSeconds) + " s")
            .AppendLine("- seats by primary style: " + string.Join(", ", seatStyles.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value).ToArray()) + "; with a secondary package " + secondary)
            .AppendLine("- search budget in this tournament: 2,400 turn nodes (SoloStone's tiers use 28,000-280,000), so absolute play strength here is lower than in the client; skill-tier mistakes on.")
            .AppendLine().AppendLine("| style | wins | games | win rate |").AppendLine("|---|---|---|---|");
        foreach (var kv in byStyle.OrderBy(k => k.Key)) aiReport.AppendLine("| " + kv.Key + " | " + kv.Value[0] + " | " + kv.Value[1] + " | " + Pct((double)kv.Value[0] / kv.Value[1]) + " |");
        aiReport.AppendLine().AppendLine("| matchup (first named) | first wins | games |").AppendLine("|---|---|---|");
        foreach (var kv in byPair.OrderBy(k => k.Key)) aiReport.AppendLine("| " + kv.Key + " | " + kv.Value[0] + " | " + kv.Value[1] + " |");
        aiReport.AppendLine().AppendLine("| archetype category | wins | games |").AppendLine("|---|---|---|");
        foreach (var kv in byCat.OrderBy(k => k.Key)) aiReport.AppendLine("| " + kv.Key + " | " + kv.Value[0] + " | " + kv.Value[1] + " |");
        aiReport.AppendLine().AppendLine("| AI skill tier | wins | games |").AppendLine("|---|---|---|");
        foreach (var kv in aiTierWins.OrderBy(k => k.Key)) aiReport.AppendLine("| " + kv.Key + " | " + kv.Value[0] + " | " + kv.Value[1] + " |");
        aiReport.AppendLine().AppendLine("Small samples: these counts show the system runs; they are not balance conclusions.").AppendLine();
        if (errorLines.Count > 0) aiReport.AppendLine("Errors:").AppendLine(string.Join("\n", errorLines.Select(x => "- " + x).ToArray())).AppendLine();
    }

    static void Tally(Dictionary<string, int[]> d, string key, bool won)
    {
        int[] v; if (!d.TryGetValue(key ?? "-", out v)) d[key ?? "-"] = v = new int[2];
        if (won) v[0]++; v[1]++;
    }

    static void WriteAiReport()
    {
        var path = Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "virtual-opponents-tournament" + ReportTag() + ".md");
        File.WriteAllText(path, "# Virtual opponents - headless AI report\n\nGenerated by tests\\OpponentAiTests.cs on " + DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            + ". Both seats are AI in the real engine; nothing here was checked in the game client.\n\n" + aiReport.ToString().Replace("\r\n", "\n"));
    }
}
