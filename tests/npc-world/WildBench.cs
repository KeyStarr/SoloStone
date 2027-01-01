using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Tasks.PlayerTasks;

// Workstream D (#881): Wild paired seat-swapped A/B (--wild-ab), greedy human-style sparring + blunder mining
// (--wild-sparring), and multi-threaded Swiss Elo calibration (--wild-calibrate).
// C# 7.3 compatible; every game is strictly seeded and deterministic with no shared mutable state across threads.
internal static class WildBench
{
    private const int MaxHalfTurns = 90;
    private const int MaxActionsPerTurn = 40;
    private const int MaxMovesPerGame = 1200;
    private const double MaxGameWallSeconds = 300.0;
    private static readonly object GameInitLock = new object();

    private static int BenchThreads()
    {
        string env = Environment.GetEnvironmentVariable("WILDBENCH_THREADS");
        if (!string.IsNullOrWhiteSpace(env) && int.TryParse(env, out int parsed) && parsed >= 1)
            return parsed;
        return Math.Max(1, Math.Min(8, Environment.ProcessorCount - 1));
    }
    private const string PlaybooksFixId = "archetype-playbooks";

    private static readonly bool HasPlaybooksFlag =
        AiFixes.Registered.Contains(PlaybooksFixId, StringComparer.Ordinal);

    private static readonly HashSet<string> WeaponTutors = new HashSet<string>(StringComparer.Ordinal)
    {
        "LOOT_033", "TRL_124", "ETC_418"
    };

    private static readonly string[] SentinelIds =
    {
        "npc-wild-priest-shadow-pirate", // aggro
        "npc-wild-won-even-shaman",      // tempo / aggressive board
        "npc-wild-paladin-handbuff",     // midrange
        "npc-wild-xl-blood-dk",          // control
        "npc-wild-druid-dragon-ramp"     // ramp / midrange sentinel
    };

    private static readonly string[] SparringOpponentIds =
    {
        "npc-wild-priest-shadow-pirate", // aggro
        "npc-wild-won-even-shaman",      // tempo
        "npc-wild-paladin-handbuff",     // midrange
        "npc-wild-xl-blood-dk"           // control
    };

    private sealed class AbCategorySpec
    {
        public readonly string Name;
        public readonly string[] DeckIds;
        public AbCategorySpec(string name, params string[] deckIds) { Name = name; DeckIds = deckIds; }
    }

    private static readonly AbCategorySpec[] AbCategories =
    {
        new AbCategorySpec("Weapon/Buff",
            "npc-wild-kingsbane-rogue"),
        new AbCategorySpec("Combo/OTK/Spell",
            "npc-wild-casual-waygate-mage",
            "npc-wild-aranna-quest-dh",
            "npc-wild-kaelthas-spell-druid",
            "npc-wild-casual-mill-rogue",
            "npc-wild-demon-seed-warlock",
            "npc-wild-infinite-shudderwock-shaman",
            "npc-wild-holy-wrath-paladin",
            "npc-wild-hostage-waygate-mage"),
        new AbCategorySpec("Discard",
            "npc-wild-warlock-discard",
            "npc-wild-won-discard-warlock"),
        new AbCategorySpec("Face-Clock Aggro",
            "npc-wild-rogue-swordfish-pirate",
            "npc-wild-dh-pirate-aggro",
            "npc-wild-pirate-warrior",
            "npc-wild-warrior-questline-pirate"),
        new AbCategorySpec("Graveyard/Cube/Big",
            "npc-wild-cube-warlock",
            "npc-wild-big-priest",
            "npc-wild-casual-nzoth-rogue",
            "npc-wild-big-shaman"),
        new AbCategorySpec("Linear Sentinels",
            "npc-wild-priest-shadow-pirate",
            "npc-wild-won-even-shaman",
            "npc-wild-paladin-handbuff",
            "npc-wild-xl-blood-dk",
            "npc-wild-druid-dragon-ramp")
    };

    private sealed class BenchContext
    {
        public NpcDeckLibrary Library;
        public Dictionary<string, NpcDeckEntry> DecksById;
        public Dictionary<string, DeckPlan> PlansOnByDeckId;
        public Dictionary<string, DeckPlan> PlansOffByDeckId;
        public Dictionary<string, DeckPlan> PlansOnByPlanId;
        public Dictionary<string, DeckPlan> PlansOffByPlanId;
        public Dictionary<string, LocalDeck> LocalDecksById;
        public Dictionary<string, string> CategoryById;
        public IReadOnlyList<PopulationDeck> Population;
        public SkillCatalog Skills;
        public PersonalityCatalog Personalities;
        public PersonalityArchetype DefaultPersonality;
    }

    private sealed class BlunderHit
    {
        public string Kind;
        public string DeckId;
        public string OpponentId;
        public int Turn;
        public string CardId;
        public string Detail;
    }

    private const string DefaultDumpFilter =
        "kingsbane-rogue,hostage-waygate-mage,warlock-discard,won-discard-warlock,infinite-shudderwock-shaman,big-priest,sparring-greedy-reno-priest";

    private static readonly string[] UnfairOpponentIds =
    {
        "npc-wild-priest-shadow-pirate",
        "npc-wild-won-even-shaman",
        "npc-wild-paladin-handbuff",
        "npc-wild-xl-blood-dk",
        "sparring-sargeras-vona-warlock",
        "sparring-greedy-reno-priest"
    };

    private sealed class SeatSpec
    {
        public NpcDeckEntry Deck;
        public LocalDeck Local;
        public DeckPlan Plan;
        public SkillProfile Skill;
        public AiFixes Fixes;
        public bool UnfairFullInfo;
    }

    private sealed class DumpConfig
    {
        public string OutputPath;
        public string[] Filters;
        public int MaxPerDeck;
        public bool Enabled => !string.IsNullOrEmpty(OutputPath);

        public static DumpConfig FromEnv()
        {
            string path = Environment.GetEnvironmentVariable("WILDBENCH_DUMP_LOSSES");
            if (string.IsNullOrWhiteSpace(path))
                return new DumpConfig { OutputPath = null, Filters = Array.Empty<string>(), MaxPerDeck = 0 };
            string filterEnv = Environment.GetEnvironmentVariable("WILDBENCH_DUMP_FILTER");
            string rawFilter = string.IsNullOrWhiteSpace(filterEnv) ? DefaultDumpFilter : filterEnv;
            var filters = rawFilter.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => s.Length > 0)
                .ToArray();
            int max = 4;
            string maxEnv = Environment.GetEnvironmentVariable("WILDBENCH_DUMP_MAX_PER_DECK");
            if (!string.IsNullOrWhiteSpace(maxEnv) && int.TryParse(maxEnv, out int parsed) && parsed >= 1)
                max = parsed;
            return new DumpConfig { OutputPath = path.Trim(), Filters = filters, MaxPerDeck = max };
        }

        public bool Matches(string deckId)
        {
            if (!Enabled || string.IsNullOrEmpty(deckId)) return false;
            for (int i = 0; i < Filters.Length; i++)
                if (deckId.IndexOf(Filters[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }

    private sealed class GameResult
    {
        public int Winner; // 1 = seatA, 2 = seatB, 0 = draw/unfinished/error
        public int Turns;
        public int Moves;
        public int FallbacksA;
        public int FallbacksB;
        public double GameMs;
        public double[] LatenciesA;
        public double[] LatenciesB;
        public List<BlunderHit> Blunders;
        public string Replay;
        public string Error;
    }

    private sealed class UnfairAbJob
    {
        public int Index;
        public bool UnfairArm;
        public string Category;
        public string TargetId;
        public string OpponentId;
        public int PairIndex;
        public bool TargetIsSeat1;
        public int Seed;
    }

    private sealed class ActiveJobState
    {
        public int JobIndex;
        public string Arm;
        public string DeckA;
        public string DeckB;
        public int Seed;
        public long StartedTicks;
        public long LastProgressTicks;
        public volatile int Turn;
        public volatile int Moves;
        public volatile string Phase;
        public volatile string LastAction;

        public void Touch(string phase, int turn, int moves, string lastAction = null)
        {
            Phase = phase;
            Turn = turn;
            Moves = moves;
            if (lastAction != null) LastAction = lastAction;
            Interlocked.Exchange(ref LastProgressTicks, Stopwatch.GetTimestamp());
        }
    }

    private sealed class Watchdog : IDisposable
    {
        private readonly ConcurrentDictionary<int, ActiveJobState> active = new ConcurrentDictionary<int, ActiveJobState>();
        private readonly Timer timer;

        public Watchdog(int intervalMs = 30000)
        {
            timer = new Timer(Check, null, intervalMs, intervalMs);
        }

        public ActiveJobState Enter(int jobIndex, string arm, string deckA, string deckB, int seed)
        {
            long now = Stopwatch.GetTimestamp();
            var s = new ActiveJobState
            {
                JobIndex = jobIndex,
                Arm = arm,
                DeckA = deckA,
                DeckB = deckB,
                Seed = seed,
                StartedTicks = now,
                LastProgressTicks = now,
                Phase = "Init",
                LastAction = ""
            };
            active[jobIndex] = s;
            return s;
        }

        public void Exit(int jobIndex)
        {
            ActiveJobState removed;
            active.TryRemove(jobIndex, out removed);
        }

        private void Check(object state)
        {
            long now = Stopwatch.GetTimestamp();
            double freq = Stopwatch.Frequency;
            foreach (var kv in active)
            {
                var s = kv.Value;
                long lastTicks = Interlocked.Read(ref s.LastProgressTicks);
                double stalledSec = (now - lastTicks) / freq;
                double totalSec = (now - s.StartedTicks) / freq;
                if (stalledSec >= 60.0 || totalSec >= 180.0)
                {
                    long memMB = GC.GetTotalMemory(false) / (1024 * 1024);
                    int gen2 = GC.CollectionCount(2);
                    Console.Error.WriteLine(string.Format(
                        "WATCHDOG SLOW job={0} arm={1} {2} vs {3} seed={4} turn={5} moves={6} phase={7} stalled={8:0.0}s total={9:0.0}s memMB={10} gen2={11} last={12}",
                        s.JobIndex, s.Arm, s.DeckA, s.DeckB, s.Seed, s.Turn, s.Moves,
                        s.Phase, stalledSec, totalSec, memMB, gen2, s.LastAction));
                    Console.Error.Flush();
                }
            }
        }

        public void Dispose()
        {
            timer.Dispose();
        }
    }

    private sealed class AbJob
    {
        public int Index;
        public bool PlaybooksOn;
        public string Category;
        public string TargetId;
        public string OpponentId;
        public int PairIndex;
        public bool TargetIsSeat1;
        public int Seed;
    }

    private sealed class SparringJob
    {
        public int Index;
        public string NpcId;
        public string SparringId;
        public bool NpcIsSeat1;
        public int Seed;
    }

    private sealed class CalibJob
    {
        public int Index;
        public string DeckA;
        public string DeckB;
        public int Seed;
    }

    private sealed class DeckStats
    {
        public string DeckId;
        public string Category;
        public int Games;
        public int Wins;
        public int Losses;
        public int Draws;
        public int Errors;
        public int Fallbacks;
        public double TotalGameMs;
        public List<double> Latencies = new List<double>();
        public double WinRate => Games == 0 ? 0.5 : (Wins + 0.5 * Draws) / Games;
        public double SecPerGame => Games == 0 ? 0.0 : (TotalGameMs / 1000.0) / Games;
    }

    // =========================================================================
    // Public CLI entry points
    // =========================================================================

    internal static void RunAb(int pairsPerDeck, string skillId, string filter)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Program.Require(pairsPerDeck >= 1, "pairsPerDeck must be >= 1");
        var ctx = LoadContext(null);
        var skill = ResolveSkill(ctx.Skills, skillId);
        if (!HasPlaybooksFlag)
        {
            Console.WriteLine("WARNING: AiFixes.Registered does not contain \"" + PlaybooksFixId
                + "\" yet; OFF arm falls back to new AiFixes().");
        }

        var targets = new List<KeyValuePair<string, string>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cat in AbCategories)
        {
            foreach (var id in cat.DeckIds)
            {
                if (!ctx.DecksById.ContainsKey(id)) continue;
                if (!string.IsNullOrEmpty(filter) && id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (seen.Add(id))
                {
                    targets.Add(new KeyValuePair<string, string>(cat.Name, id));
                    ctx.CategoryById[id] = cat.Name;
                }
            }
        }
        Program.Require(targets.Count > 0, "no Wild A/B target decks matched filter: " + (filter ?? "<none>"));

        var opponents = SparringOpponentIds.Where(id => ctx.DecksById.ContainsKey(id)).ToArray();
        Program.Require(opponents.Length > 0, "no sparring sentinel opponents found in wild-decks-v1.json");

        PrepareDecks(ctx, targets.Select(t => t.Value).Concat(opponents));

        int pairStart = 0;
        string psEnv = Environment.GetEnvironmentVariable("WILDBENCH_PAIR_START");
        if (!string.IsNullOrWhiteSpace(psEnv) && int.TryParse(psEnv, out int psParsed) && psParsed >= 0)
            pairStart = psParsed;
        int pairCount = pairsPerDeck;
        string pcEnv = Environment.GetEnvironmentVariable("WILDBENCH_PAIR_COUNT");
        if (!string.IsNullOrWhiteSpace(pcEnv) && int.TryParse(pcEnv, out int pcParsed) && pcParsed >= 1)
            pairCount = pcParsed;

        var jobs = new List<AbJob>();
        int idx = 0;
        for (int p = pairStart; p < pairStart + pairCount; p++)
        {
            foreach (var target in targets)
            {
                var oppId = opponents[p % opponents.Length];
                if (oppId == target.Value && opponents.Length > 1)
                    oppId = opponents[(p + 1) % opponents.Length];
                int seed = StableSeed.Derive(881001, StableHash(target.Value), StableHash(oppId), p);
                // Seat-swapped pair for both arms using the exact same game seeds.
                for (int swap = 0; swap < 2; swap++)
                {
                    bool targetIsSeat1 = swap == 0;
                    jobs.Add(new AbJob
                    {
                        Index = idx++, PlaybooksOn = true, Category = target.Key,
                        TargetId = target.Value, OpponentId = oppId, PairIndex = p,
                        TargetIsSeat1 = targetIsSeat1, Seed = seed
                    });
                    jobs.Add(new AbJob
                    {
                        Index = idx++, PlaybooksOn = false, Category = target.Key,
                        TargetId = target.Value, OpponentId = oppId, PairIndex = p,
                        TargetIsSeat1 = targetIsSeat1, Seed = seed
                    });
                }
            }
        }

        int threads = BenchThreads();
        Console.WriteLine(string.Format(
            "Wild A/B: targets={0} pairsPerDeck={1} pairRange={2}..{3} games={4} skill={5} playbooksFlag={6} threads={7}",
            targets.Count, pairCount, pairStart, pairStart + pairCount - 1, jobs.Count, skill.Id, HasPlaybooksFlag ? "present" : "missing",
            threads));
        Console.Out.Flush();

        var dump = DumpConfig.FromEnv();
        var fixesOn = MakeFixes(true);
        var fixesOff = MakeFixes(false);
        var results = new GameResult[jobs.Count];
        int done = 0;
        var wall = Stopwatch.StartNew();
        InstallHooks(ctx);
        using (var watchdog = new Watchdog())
        try
        {
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
            {
                var deck1 = ctx.DecksById[job.TargetIsSeat1 ? job.TargetId : job.OpponentId];
                var deck2 = ctx.DecksById[job.TargetIsSeat1 ? job.OpponentId : job.TargetId];
                var targetFixes = job.PlaybooksOn ? fixesOn : fixesOff;
                var oppFixes = fixesOff;
                var f1 = job.TargetIsSeat1 ? targetFixes : oppFixes;
                var f2 = job.TargetIsSeat1 ? oppFixes : targetFixes;
                bool pb1 = job.TargetIsSeat1 && job.PlaybooksOn;
                bool pb2 = !job.TargetIsSeat1 && job.PlaybooksOn;
                string arm = "wild-ab:" + (job.PlaybooksOn ? "ON" : "OFF");
                var state = watchdog.Enter(job.Index, arm, deck1.Id, deck2.Id, job.Seed);
                try
                {
                    bool recordReplay = dump.Enabled && (dump.Matches(job.TargetId) || dump.Matches(job.OpponentId));
                    var r = PlayGame(ctx, deck1, deck2, f1, f2, pb1, pb2, skill, ctx.DefaultPersonality, job.Seed, recordReplay, recordReplay,
                        arm, state);
                    results[job.Index] = r;
                }
                finally
                {
                    watchdog.Exit(job.Index);
                }
                int c = Interlocked.Increment(ref done);
                if (c % 20 == 0 || c == jobs.Count)
                {
                    Console.WriteLine(string.Format("  progress {0}/{1} ({2:0.0}s)", c, jobs.Count, wall.Elapsed.TotalSeconds));
                    Console.Out.Flush();
                }
            });
        }
        finally
        {
            NpcWorldHooks.Reset();
        }
        wall.Stop();

        if (dump.Enabled)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var selectedReplays = new List<string>();
            for (int i = 0; i < jobs.Count; i++)
            {
                var job = jobs[i];
                var r = results[i];
                if (string.IsNullOrEmpty(r.Replay)) continue;
                bool targetLostOrDrew = r.Winner == 0 || (r.Winner == 1) != job.TargetIsSeat1;
                if (job.PlaybooksOn && targetLostOrDrew && dump.Matches(job.TargetId))
                {
                    int cur; counts.TryGetValue(job.TargetId, out cur);
                    if (cur < dump.MaxPerDeck)
                    {
                        counts[job.TargetId] = cur + 1;
                        selectedReplays.Add(r.Replay);
                    }
                }
            }
            WriteReplayDump(dump.OutputPath, selectedReplays);
        }

        var onStats = targets.ToDictionary(t => t.Value, t => new DeckStats { DeckId = t.Value, Category = t.Key }, StringComparer.Ordinal);
        var offStats = targets.ToDictionary(t => t.Value, t => new DeckStats { DeckId = t.Value, Category = t.Key }, StringComparer.Ordinal);
        int totalErrors = 0;
        for (int i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            var r = results[i];
            if (r.Error != null) totalErrors++;
            var s = (job.PlaybooksOn ? onStats : offStats)[job.TargetId];
            RecordTarget(s, r, job.TargetIsSeat1);
        }

        Console.WriteLine();
        Console.WriteLine(string.Format("{0,-38} {1,-17} {2,7} {3,7} {4,7} {5,7} {6,7} {7,6} {8,6}",
            "Deck", "Category", "WR_ON", "WR_OFF", "dElo", "meanMs", "p95Ms", "sec/g", "fbON"));
        Console.WriteLine(new string('-', 111));
        foreach (var target in targets)
        {
            var on = onStats[target.Value];
            var off = offStats[target.Value];
            double dElo = EloFromWinRate(on.WinRate) - EloFromWinRate(off.WinRate);
            Console.WriteLine(string.Format("{0,-38} {1,-17} {2,6:0.0}% {3,6:0.0}% {4,7:+0.0;-0.0;0.0} {5,7:0.0} {6,7:0.0} {7,6:0.0} {8,6}",
                target.Value, target.Key, on.WinRate * 100.0, off.WinRate * 100.0, dElo,
                Mean(on.Latencies), Percentile(on.Latencies, 0.95), on.SecPerGame, on.Fallbacks));
        }

        Console.WriteLine();
        Console.WriteLine("Category Rollups:");
        Console.WriteLine(string.Format("  {0,-20} {1,5} {2,7} {3,7} {4,7} {5,7}", "Category", "Decks", "WR_ON", "WR_OFF", "dElo", "Errors"));
        foreach (var grp in targets.GroupBy(t => t.Key))
        {
            double wOn = grp.Sum(g => onStats[g.Value].Wins + 0.5 * onStats[g.Value].Draws);
            int nOn = grp.Sum(g => onStats[g.Value].Games);
            double wOff = grp.Sum(g => offStats[g.Value].Wins + 0.5 * offStats[g.Value].Draws);
            int nOff = grp.Sum(g => offStats[g.Value].Games);
            int errs = grp.Sum(g => onStats[g.Value].Errors + offStats[g.Value].Errors);
            double pOn = nOn == 0 ? 0.5 : wOn / nOn;
            double pOff = nOff == 0 ? 0.5 : wOff / nOff;
            Console.WriteLine(string.Format("  {0,-20} {1,5} {2,6:0.0}% {3,6:0.0}% {4,7:+0.0;-0.0;0.0} {5,7}",
                grp.Key, grp.Count(), pOn * 100.0, pOff * 100.0, EloFromWinRate(pOn) - EloFromWinRate(pOff), errs));
        }
        Console.WriteLine(string.Format("Done in {0:0.0}s (errors={1}).", wall.Elapsed.TotalSeconds, totalErrors));
    }

    internal static void RunSparring(int gamesPerPair, string skillId, string npcFilter = null)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Program.Require(gamesPerPair >= 1, "gamesPerPair must be >= 1");
        var sparringDecks = BuildSparringDecks(NpcDeckLibrary.Parse(Program.Data("wild-decks-v1.json")));
        var ctx = LoadContext(sparringDecks);
        var skill = ResolveSkill(ctx.Skills, skillId);

        // Tier-1 / Diamond-Legend admitted NPC decks plus the A/B target archetype decks.
        var npcSet = new HashSet<string>(StringComparer.Ordinal);
        bool tier1Only = string.Equals(npcFilter, "tier1", StringComparison.OrdinalIgnoreCase);
        foreach (var d in ctx.Library.Admitted)
        {
            if (tier1Only)
            {
                if (d.Tags.PowerTier <= 1) npcSet.Add(d.Id);
            }
            else if (d.Tags.PowerTier <= 1 || d.Tags.MaxBand >= LadderBand.Diamond && d.Tags.PowerTier <= 2)
                npcSet.Add(d.Id);
        }
        if (!tier1Only)
        {
            foreach (var cat in AbCategories)
                foreach (var id in cat.DeckIds)
                    if (ctx.DecksById.ContainsKey(id)) npcSet.Add(id);
        }
        if (!string.IsNullOrEmpty(npcFilter) && !tier1Only)
            npcSet.RemoveWhere(id => id.IndexOf(npcFilter, StringComparison.OrdinalIgnoreCase) < 0);
        Program.Require(npcSet.Count > 0, "no sparring NPC decks matched filter: " + (npcFilter ?? "<none>"));

        var npcIds = npcSet.OrderBy(id => id, StringComparer.Ordinal).ToArray();
        var sparIds = sparringDecks.Select(d => d.Id).ToArray();
        PrepareDecks(ctx, npcIds.Concat(sparIds));

        var jobs = new List<SparringJob>();
        int idx = 0;
        foreach (var npcId in npcIds)
        {
            foreach (var sparId in sparIds)
            {
                if (npcId == sparId) continue;
                for (int g = 0; g < gamesPerPair; g++)
                {
                    bool npcIsSeat1 = (g % 2) == 0;
                    int seed = StableSeed.Derive(881201, StableHash(npcId), StableHash(sparId), g);
                    jobs.Add(new SparringJob
                    {
                        Index = idx++, NpcId = npcId, SparringId = sparId,
                        NpcIsSeat1 = npcIsSeat1, Seed = seed
                    });
                }
            }
        }

        int threads = BenchThreads();
        Console.WriteLine(string.Format(
            "Wild Sparring: npcs={0} sparring={1} gamesPerPair={2} totalGames={3} skill={4} threads={5}",
            npcIds.Length, sparIds.Length, gamesPerPair, jobs.Count, skill.Id, threads));
        Console.Out.Flush();

        var dump = DumpConfig.FromEnv();
        var fixes = MakeFixes(true);
        var results = new GameResult[jobs.Count];
        int done = 0;
        var wall = Stopwatch.StartNew();
        InstallHooks(ctx);
        using (var watchdog = new Watchdog())
        try
        {
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
            {
                var d1 = ctx.DecksById[job.NpcIsSeat1 ? job.NpcId : job.SparringId];
                var d2 = ctx.DecksById[job.NpcIsSeat1 ? job.SparringId : job.NpcId];
                string arm = "sparring:" + job.SparringId;
                var state = watchdog.Enter(job.Index, arm, d1.Id, d2.Id, job.Seed);
                try
                {
                    bool recordReplay = dump.Enabled && (dump.Matches(job.NpcId) || dump.Matches(job.SparringId)
                        || string.Equals(job.SparringId, "sparring-greedy-reno-priest", StringComparison.Ordinal));
                    var r = PlayGame(ctx, d1, d2, fixes, fixes, true, true, skill, ctx.DefaultPersonality, job.Seed, true, recordReplay,
                        arm, state);
                    results[job.Index] = r;
                }
                finally
                {
                    watchdog.Exit(job.Index);
                }
                int c = Interlocked.Increment(ref done);
                if (c % 25 == 0 || c == jobs.Count)
                {
                    Console.WriteLine(string.Format("  progress {0}/{1} ({2:0.0}s)", c, jobs.Count, wall.Elapsed.TotalSeconds));
                    Console.Out.Flush();
                }
            });
        }
        finally
        {
            NpcWorldHooks.Reset();
        }
        wall.Stop();

        if (dump.Enabled)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var renoSeenNpc = new HashSet<string>(StringComparer.Ordinal);
            int renoDumped = 0;
            var selectedReplays = new List<string>();
            for (int i = 0; i < jobs.Count; i++)
            {
                var job = jobs[i];
                var r = results[i];
                if (string.IsNullOrEmpty(r.Replay)) continue;
                bool npcLostOrDrew = r.Winner == 0 || (r.Winner == 1) != job.NpcIsSeat1;
                if (!npcLostOrDrew) continue;
                if (dump.Matches(job.NpcId))
                {
                    int cur; counts.TryGetValue(job.NpcId, out cur);
                    if (cur < dump.MaxPerDeck)
                    {
                        counts[job.NpcId] = cur + 1;
                        selectedReplays.Add(r.Replay);
                    }
                }
                else if (string.Equals(job.SparringId, "sparring-greedy-reno-priest", StringComparison.Ordinal)
                    && renoDumped < 8 && renoSeenNpc.Add(job.NpcId))
                {
                    renoDumped++;
                    selectedReplays.Add(r.Replay);
                }
            }
            WriteReplayDump(dump.OutputPath, selectedReplays);
        }

        var sparStats = sparIds.ToDictionary(id => id, id => new DeckStats { DeckId = id }, StringComparer.Ordinal);
        var npcStats = npcIds.ToDictionary(id => id, id => new DeckStats { DeckId = id }, StringComparer.Ordinal);
        var allBlunders = new List<BlunderHit>();
        int totalErrors = 0;

        for (int i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            var r = results[i];
            if (r.Error != null) totalErrors++;
            RecordTarget(npcStats[job.NpcId], r, job.NpcIsSeat1);
            RecordTarget(sparStats[job.SparringId], r, !job.NpcIsSeat1);
            if (r.Error == null && r.Blunders != null) allBlunders.AddRange(r.Blunders);
        }

        Console.WriteLine();
        Console.WriteLine("Sparring Deck Win Rates:");
        foreach (var id in sparIds)
        {
            var s = sparStats[id];
            Console.WriteLine(string.Format("  {0,-36} {1,3}-{2,3}-{3,2}  WR={4,5:0.0}%  meanMs={5,5:0.0}  p95Ms={6,5:0.0}  fb={7}",
                id, s.Wins, s.Losses, s.Draws, s.WinRate * 100.0, Mean(s.Latencies), Percentile(s.Latencies, 0.95), s.Fallbacks));
        }

        Console.WriteLine();
        Console.WriteLine("NPC Deck Win Rates vs Sparring (lowest 15 / highest 10):");
        var orderedNpcs = npcStats.Values.OrderBy(s => s.WinRate).ThenBy(s => s.DeckId, StringComparer.Ordinal).ToList();
        var shown = orderedNpcs.Take(15).Concat(orderedNpcs.Skip(Math.Max(15, orderedNpcs.Count - 10))).Distinct().ToList();
        foreach (var s in shown)
        {
            Console.WriteLine(string.Format("  {0,-38} {1,3}-{2,3}-{3,2}  WR={4,5:0.0}%  fb={5}  err={6}",
                s.DeckId, s.Wins, s.Losses, s.Draws, s.WinRate * 100.0, s.Fallbacks, s.Errors));
        }

        Console.WriteLine();
        Console.WriteLine(string.Format("Mined Blunders (total={0}):", allBlunders.Count));
        foreach (var grp in allBlunders.GroupBy(b => b.Kind).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            Console.WriteLine(string.Format("  {0,-24} count={1}", grp.Key, grp.Count()));
            foreach (var ex in grp.Take(3))
                Console.WriteLine(string.Format("    deck={0} vs {1} t{2} card={3} {4}", ex.DeckId, ex.OpponentId, ex.Turn, ex.CardId, ex.Detail));
        }
        Console.WriteLine(string.Format("Done in {0:0.0}s (errors={1}).", wall.Elapsed.TotalSeconds, totalErrors));
    }

    internal static void RunCalibrate(int rounds, string skillId, string outTsv)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Program.Require(rounds >= 1, "rounds must be >= 1");
        var ctx = LoadContext(null);
        var skill = ResolveSkill(ctx.Skills, skillId);
        var deckIds = ctx.Library.Decks.Select(d => d.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        Program.Require(deckIds.Length >= 2, "need at least 2 Wild decks to calibrate");
        PrepareDecks(ctx, deckIds);

        var stats = deckIds.ToDictionary(id => id, id => new DeckStats
        {
            DeckId = id,
            Category = CategoryForDeck(ctx.DecksById[id])
        }, StringComparer.Ordinal);
        var ratings = deckIds.ToDictionary(id => id, _ => 1500.0, StringComparer.Ordinal);
        var played = new HashSet<string>(StringComparer.Ordinal);
        var seatBalance = deckIds.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        var pairWins = new List<KeyValuePair<string, KeyValuePair<string, double>>>();

        Console.WriteLine(string.Format(
            "Wild Calibrate: decks={0} rounds={1} skill={2} threads={3}",
            deckIds.Length, rounds, skill.Id, Environment.ProcessorCount));

        var fixes = MakeFixes(true);
        int totalErrors = 0;
        var wall = Stopwatch.StartNew();
        InstallHooks(ctx);
        try
        {
            for (int round = 0; round < rounds; round++)
            {
                var ordered = deckIds
                    .OrderByDescending(id => ratings[id])
                    .ThenBy(id => StableSeed.Derive(881501, round, StableHash(id)))
                    .ToList();
                var used = new HashSet<string>(StringComparer.Ordinal);
                var jobs = new List<CalibJob>();
                int jobIdx = 0;
                for (int i = 0; i < ordered.Count; i++)
                {
                    var a = ordered[i];
                    if (used.Contains(a)) continue;
                    string b = null;
                    for (int j = i + 1; j < ordered.Count; j++)
                    {
                        if (used.Contains(ordered[j])) continue;
                        if (!played.Contains(PairKey(a, ordered[j]))) { b = ordered[j]; break; }
                    }
                    if (b == null)
                    {
                        for (int j = i + 1; j < ordered.Count; j++)
                            if (!used.Contains(ordered[j])) { b = ordered[j]; break; }
                    }
                    if (b == null) break;
                    used.Add(a); used.Add(b);
                    played.Add(PairKey(a, b));
                    bool aFirst = seatBalance[a] < seatBalance[b]
                        || (seatBalance[a] == seatBalance[b] && ((round + jobIdx) % 2 == 0));
                    string seat1 = aFirst ? a : b;
                    string seat2 = aFirst ? b : a;
                    seatBalance[seat1]++; seatBalance[seat2]--;
                    int seed = StableSeed.Derive(881601, round, StableHash(seat1), StableHash(seat2));
                    jobs.Add(new CalibJob { Index = jobIdx++, DeckA = seat1, DeckB = seat2, Seed = seed });
                }

                var results = new GameResult[jobs.Count];
                using (var watchdog = new Watchdog())
                Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = BenchThreads() }, job =>
                {
                    var state = watchdog.Enter(job.Index, "calibrate:r" + (round + 1), job.DeckA, job.DeckB, job.Seed);
                    try
                    {
                        var r = PlayGame(ctx, ctx.DecksById[job.DeckA], ctx.DecksById[job.DeckB],
                            fixes, fixes, true, true, skill, ctx.DefaultPersonality, job.Seed, false, false, null, state);
                        results[job.Index] = r;
                    }
                    finally
                    {
                        watchdog.Exit(job.Index);
                    }
                });

                int roundErrors = 0;
                for (int i = 0; i < jobs.Count; i++)
                {
                    var job = jobs[i];
                    var r = results[i];
                    RecordTarget(stats[job.DeckA], r, true);
                    RecordTarget(stats[job.DeckB], r, false);
                    if (r.Error != null)
                    {
                        roundErrors++;
                        totalErrors++;
                        Console.WriteLine(string.Format("  ERROR round={0} {1} vs {2} seed={3}: {4}",
                            round + 1, job.DeckA, job.DeckB, job.Seed, r.Error));
                        continue;
                    }
                    double scoreA = r.Winner == 1 ? 1.0 : r.Winner == 2 ? 0.0 : 0.5;
                    pairWins.Add(new KeyValuePair<string, KeyValuePair<string, double>>(
                        job.DeckA, new KeyValuePair<string, double>(job.DeckB, scoreA)));
                }
                FitElo(deckIds, pairWins, ratings);
                Console.WriteLine(string.Format("  round {0}/{1}: games={2} errors={3} ({4:0.0}s)",
                    round + 1, rounds, jobs.Count, roundErrors, wall.Elapsed.TotalSeconds));
            }
        }
        finally
        {
            NpcWorldHooks.Reset();
        }
        wall.Stop();

        var ranked = deckIds.OrderByDescending(id => ratings[id]).ThenBy(id => id, StringComparer.Ordinal).ToList();
        Console.WriteLine();
        Console.WriteLine("Top 15:");
        PrintCalibrationRows(ctx, ranked.Take(15), stats, ratings);
        Console.WriteLine();
        Console.WriteLine("Bottom 15:");
        PrintCalibrationRows(ctx, ranked.Skip(Math.Max(0, ranked.Count - 15)), stats, ratings);
        Console.WriteLine();
        Console.WriteLine("Category Averages:");
        foreach (var grp in ranked.GroupBy(id => stats[id].Category).OrderByDescending(g => g.Average(id => ratings[id])))
        {
            Console.WriteLine(string.Format("  {0,-12} count={1,3}  avgElo={2,6:0.0}  avgWR={3,5:0.0}%",
                grp.Key, grp.Count(), grp.Average(id => ratings[id]), grp.Average(id => stats[id].WinRate * 100.0)));
        }

        Console.WriteLine(string.Format("Done in {0:0.0}s (errors={1}).", wall.Elapsed.TotalSeconds, totalErrors));
        if (totalErrors > 0)
            throw new InvalidOperationException("Wild calibration failed with " + totalErrors + " simulation error(s).");

        if (!string.IsNullOrEmpty(outTsv))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(outTsv));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var w = new StreamWriter(outTsv))
            {
                w.WriteLine("deckId\tarchetype\tadmission\tcurrentPowerTier\tgames\twins\tdraws\twr\telo\tmeanMs\tp95Ms\tfallbacks");
                foreach (var id in ranked)
                {
                    var d = ctx.DecksById[id];
                    var s = stats[id];
                    w.WriteLine(string.Join("\t",
                        id, d.Tags.Archetype, d.Admission, d.Tags.PowerTier,
                        s.Games, s.Wins, s.Draws, s.WinRate.ToString("0.0000"),
                        ratings[id].ToString("0.0"), Mean(s.Latencies).ToString("0.0"),
                        Percentile(s.Latencies, 0.95).ToString("0.0"), s.Fallbacks));
                }
            }
            Console.WriteLine("Wrote calibration TSV: " + outTsv);
        }
    }

    internal static void RunUnfairAb(int pairsPerDeck, string skillId, string filter)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Program.Require(pairsPerDeck >= 1, "pairsPerDeck must be >= 1");
        var sparringDecks = BuildSparringDecks(NpcDeckLibrary.Parse(Program.Data("wild-decks-v1.json")));
        var ctx = LoadContext(sparringDecks);
        var hardSkill = ResolveSkill(ctx.Skills, skillId);
        var unfairSkill = BuildUnfairSkill(hardSkill, ctx.Skills);

        var targets = new List<KeyValuePair<string, string>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cat in AbCategories)
        {
            foreach (var id in cat.DeckIds)
            {
                if (!ctx.DecksById.ContainsKey(id)) continue;
                if (!string.IsNullOrEmpty(filter) && id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (seen.Add(id))
                {
                    targets.Add(new KeyValuePair<string, string>(cat.Name, id));
                    ctx.CategoryById[id] = cat.Name;
                }
            }
        }
        Program.Require(targets.Count > 0, "no Unfair A/B target decks matched filter: " + (filter ?? "<none>"));

        var opponents = UnfairOpponentIds.Where(id => ctx.DecksById.ContainsKey(id)).ToArray();
        Program.Require(opponents.Length > 0, "no Unfair A/B opponents found");

        PrepareDecks(ctx, targets.Select(t => t.Value).Concat(opponents));

        var jobs = new List<UnfairAbJob>();
        int idx = 0;
        for (int p = 0; p < pairsPerDeck; p++)
        {
            foreach (var target in targets)
            {
                var oppId = opponents[p % opponents.Length];
                if (oppId == target.Value && opponents.Length > 1)
                    oppId = opponents[(p + 1) % opponents.Length];
                int seed = StableSeed.Derive(882001, StableHash(target.Value), StableHash(oppId), p);
                for (int swap = 0; swap < 2; swap++)
                {
                    bool targetIsSeat1 = swap == 0;
                    jobs.Add(new UnfairAbJob
                    {
                        Index = idx++, UnfairArm = true, Category = target.Key,
                        TargetId = target.Value, OpponentId = oppId, PairIndex = p,
                        TargetIsSeat1 = targetIsSeat1, Seed = seed
                    });
                    jobs.Add(new UnfairAbJob
                    {
                        Index = idx++, UnfairArm = false, Category = target.Key,
                        TargetId = target.Value, OpponentId = oppId, PairIndex = p,
                        TargetIsSeat1 = targetIsSeat1, Seed = seed
                    });
                }
            }
        }

        int threads = BenchThreads();
        Console.WriteLine(string.Format(
            "Wild Unfair A/B: targets={0} opponents={1} pairsPerDeck={2} games={3} baseSkill={4} unfairSkill={5} threads={6}",
            targets.Count, opponents.Length, pairsPerDeck, jobs.Count, hardSkill.Id, unfairSkill.Id, threads));
        Console.Out.Flush();

        var dump = DumpConfig.FromEnv();
        var fixesOn = MakeFixes(true);
        var results = new GameResult[jobs.Count];
        int done = 0;
        var wall = Stopwatch.StartNew();
        InstallHooks(ctx);
        using (var watchdog = new Watchdog())
        try
        {
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
            {
                var targetEntry = ctx.DecksById[job.TargetId];
                var oppEntry = ctx.DecksById[job.OpponentId];

                var targetSeat = new SeatSpec
                {
                    Deck = targetEntry, Local = ctx.LocalDecksById[job.TargetId],
                    Plan = ctx.PlansOnByDeckId[job.TargetId],
                    Skill = job.UnfairArm ? unfairSkill : hardSkill,
                    Fixes = fixesOn,
                    UnfairFullInfo = job.UnfairArm
                };

                var oppSeat = new SeatSpec
                {
                    Deck = oppEntry, Local = ctx.LocalDecksById[job.OpponentId],
                    Plan = ctx.PlansOnByDeckId[job.OpponentId],
                    Skill = hardSkill, Fixes = fixesOn, UnfairFullInfo = false
                };

                var s1 = job.TargetIsSeat1 ? targetSeat : oppSeat;
                var s2 = job.TargetIsSeat1 ? oppSeat : targetSeat;
                string arm = "unfair-ab:" + (job.UnfairArm ? "UNFAIR" : "HARD");
                var state = watchdog.Enter(job.Index, arm, s1.Deck.Id, s2.Deck.Id, job.Seed);
                try
                {
                    bool recordReplay = dump.Enabled && dump.Matches(job.TargetId);
                    var r = PlayGameSeats(s1, s2, ctx.DefaultPersonality, job.Seed, recordReplay, recordReplay,
                        arm, state);
                    results[job.Index] = r;
                }
                finally
                {
                    watchdog.Exit(job.Index);
                }
                int c = Interlocked.Increment(ref done);
                if (c % 20 == 0 || c == jobs.Count)
                {
                    Console.WriteLine(string.Format("  progress {0}/{1} ({2:0.0}s)", c, jobs.Count, wall.Elapsed.TotalSeconds));
                    Console.Out.Flush();
                }
            });
        }
        finally
        {
            NpcWorldHooks.Reset();
        }
        wall.Stop();

        if (dump.Enabled)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var selectedReplays = new List<string>();
            for (int i = 0; i < jobs.Count; i++)
            {
                var job = jobs[i];
                var r = results[i];
                if (string.IsNullOrEmpty(r.Replay)) continue;
                bool targetLostOrDrew = r.Winner == 0 || (r.Winner == 1) != job.TargetIsSeat1;
                if (job.UnfairArm && targetLostOrDrew && dump.Matches(job.TargetId))
                {
                    int cur; counts.TryGetValue(job.TargetId, out cur);
                    if (cur < dump.MaxPerDeck)
                    {
                        counts[job.TargetId] = cur + 1;
                        selectedReplays.Add(r.Replay);
                    }
                }
            }
            WriteReplayDump(dump.OutputPath, selectedReplays);
        }

        var unfairStats = targets.ToDictionary(t => t.Value, t => new DeckStats { DeckId = t.Value, Category = t.Key }, StringComparer.Ordinal);
        var hardStats = targets.ToDictionary(t => t.Value, t => new DeckStats { DeckId = t.Value, Category = t.Key }, StringComparer.Ordinal);
        var allUnfairLat = new List<double>();
        var allHardLat = new List<double>();
        int totalErrors = 0;
        for (int i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            var r = results[i];
            if (r.Error != null) totalErrors++;
            var s = (job.UnfairArm ? unfairStats : hardStats)[job.TargetId];
            RecordTarget(s, r, job.TargetIsSeat1);
            var lats = job.TargetIsSeat1 ? r.LatenciesA : r.LatenciesB;
            if (r.Error == null && lats != null && lats.Length > 0)
                (job.UnfairArm ? allUnfairLat : allHardLat).AddRange(lats);
        }

        Console.WriteLine();
        Console.WriteLine(string.Format("{0,-38} {1,-17} {2,7} {3,7} {4,7} {5,7} {6,7} {7,7} {8,7} {9,6} {10,6}",
            "Deck", "Category", "WR_UNF", "WR_HARD", "dElo", "avgMs", "p50Ms", "p95Ms", "maxMs", "sec/g", "fbUNF"));
        Console.WriteLine(new string('-', 127));
        foreach (var target in targets)
        {
            var uf = unfairStats[target.Value];
            var hd = hardStats[target.Value];
            double dElo = EloFromWinRate(uf.WinRate) - EloFromWinRate(hd.WinRate);
            double maxMs = uf.Latencies.Count == 0 ? 0.0 : uf.Latencies.Max();
            Console.WriteLine(string.Format("{0,-38} {1,-17} {2,6:0.0}% {3,6:0.0}% {4,7:+0.0;-0.0;0.0} {5,7:0.0} {6,7:0.0} {7,7:0.0} {8,7:0.0} {9,6:0.0} {10,6}",
                target.Value, target.Key, uf.WinRate * 100.0, hd.WinRate * 100.0, dElo,
                Mean(uf.Latencies), Percentile(uf.Latencies, 0.50), Percentile(uf.Latencies, 0.95), maxMs, uf.SecPerGame, uf.Fallbacks));
        }

        Console.WriteLine();
        Console.WriteLine("Think-Time Latency Summary (whole-turn ms/turn):");
        Console.WriteLine(string.Format("  Unfair ({0}): n={1} avg={2:0.0} p50={3:0.0} p95={4:0.0} max={5:0.0}",
            unfairSkill.Id, allUnfairLat.Count, Mean(allUnfairLat), Percentile(allUnfairLat, 0.50), Percentile(allUnfairLat, 0.95),
            allUnfairLat.Count == 0 ? 0.0 : allUnfairLat.Max()));
        Console.WriteLine(string.Format("  Hard   ({0}): n={1} avg={2:0.0} p50={3:0.0} p95={4:0.0} max={5:0.0}",
            hardSkill.Id, allHardLat.Count, Mean(allHardLat), Percentile(allHardLat, 0.50), Percentile(allHardLat, 0.95),
            allHardLat.Count == 0 ? 0.0 : allHardLat.Max()));

        Console.WriteLine();
        Console.WriteLine("Category Rollups:");
        Console.WriteLine(string.Format("  {0,-20} {1,5} {2,7} {3,7} {4,7} {5,7}", "Category", "Decks", "WR_UNF", "WR_HARD", "dElo", "Errors"));
        foreach (var grp in targets.GroupBy(t => t.Key))
        {
            double wUf = grp.Sum(g => unfairStats[g.Value].Wins + 0.5 * unfairStats[g.Value].Draws);
            int nUf = grp.Sum(g => unfairStats[g.Value].Games);
            double wHd = grp.Sum(g => hardStats[g.Value].Wins + 0.5 * hardStats[g.Value].Draws);
            int nHd = grp.Sum(g => hardStats[g.Value].Games);
            int errs = grp.Sum(g => unfairStats[g.Value].Errors + hardStats[g.Value].Errors);
            double pUf = nUf == 0 ? 0.5 : wUf / nUf;
            double pHd = nHd == 0 ? 0.5 : wHd / nHd;
            Console.WriteLine(string.Format("  {0,-20} {1,5} {2,6:0.0}% {3,6:0.0}% {4,7:+0.0;-0.0;0.0} {5,7}",
                grp.Key, grp.Count(), pUf * 100.0, pHd * 100.0, EloFromWinRate(pUf) - EloFromWinRate(pHd), errs));
        }
        Console.WriteLine(string.Format("Done in {0:0.0}s (errors={1}).", wall.Elapsed.TotalSeconds, totalErrors));
    }

    private static SkillProfile BuildUnfairSkill(SkillProfile baseSkill, SkillCatalog skills) =>
        NpcDifficultyShaper.UnfairSkill(baseSkill, skills);

    // =========================================================================
    // Headless game runner + blunder mining
    // =========================================================================

    private static GameResult PlayGame(BenchContext ctx, NpcDeckEntry deckA, NpcDeckEntry deckB,
        AiFixes fixesA, AiFixes fixesB, bool playbooksA, bool playbooksB,
        SkillProfile skill, PersonalityArchetype personality, int seed, bool trackBlunders,
        bool recordReplay = false, string modeLabel = null, ActiveJobState watch = null)
    {
        var seatA = new SeatSpec
        {
            Deck = deckA,
            Local = ctx.LocalDecksById[deckA.Id],
            Plan = (playbooksA ? ctx.PlansOnByDeckId : ctx.PlansOffByDeckId)[deckA.Id],
            Skill = skill,
            Fixes = fixesA,
            UnfairFullInfo = false
        };
        var seatB = new SeatSpec
        {
            Deck = deckB,
            Local = ctx.LocalDecksById[deckB.Id],
            Plan = (playbooksB ? ctx.PlansOnByDeckId : ctx.PlansOffByDeckId)[deckB.Id],
            Skill = skill,
            Fixes = fixesB,
            UnfairFullInfo = false
        };
        return PlayGameSeats(seatA, seatB, personality, seed, trackBlunders, recordReplay, modeLabel, watch);
    }

    private static GameResult PlayGameSeats(SeatSpec seatSpecA, SeatSpec seatSpecB,
        PersonalityArchetype personality, int seed, bool trackBlunders,
        bool recordReplay = false, string modeLabel = null, ActiveJobState watch = null)
    {
        var result = new GameResult();
        var gameWatch = Stopwatch.StartNew();
        var latA = new List<double>();
        var latB = new List<double>();
        var blunders = trackBlunders ? new List<BlunderHit>() : null;
        var replay = recordReplay ? new StringBuilder(4096) : null;
        var deckA = seatSpecA.Deck;
        var deckB = seatSpecB.Deck;
        try
        {
            var specArr = new[] { seatSpecA, seatSpecB };
            var decks = new[] { deckA, deckB };
            var plans = new[] { seatSpecA.Plan, seatSpecB.Plan };
            var styles = new[] { NpcDeckLibrary.StyleFor(deckA.Tags.Archetype), NpcDeckLibrary.StyleFor(deckB.Tags.Archetype) };
            var profiles = new NpcProfile[2];
            var pilots = new GoldenPilot[2];
            for (int i = 0; i < 2; i++)
            {
                var sp = specArr[i];
                var pers = personality.ToPersonality(sp.Skill.ReplyBlendScale);
                var prof = new NpcProfile(
                    decks[i].Id + ".p" + (i + 1), 1, decks[i].Name, decks[i].Id, null, 0,
                    pers, sp.Skill.Budget, decks[i].EffectivePlanId,
                    fixes: sp.Fixes.ForSoftmax(sp.Skill.Temperature));
                if (sp.UnfairFullInfo) prof = prof.WithUnfairFullInfo(true);
                profiles[i] = prof;
                pilots[i] = new GoldenPilot(profiles[i], plans[i]);
            }

            if (replay != null)
            {
                replay.AppendLine(string.Format("=== GAME mode={0} seat1={1} seat2={2} seed={3} unfair1={4} unfair2={5} ===",
                    modeLabel ?? "bench", deckA.Id, deckB.Id, seed,
                    seatSpecA.UnfairFullInfo ? 1 : 0, seatSpecB.UnfairFullInfo ? 1 : 0));
            }

            Game game;
            if (watch != null) watch.Touch("GameInitLock", 0, 0);
            var initWatch = Stopwatch.StartNew();
            lock (GameInitLock)
            {
                if (watch != null) watch.Touch("Build:P1", 0, 0);
                var localA = seatSpecA.Local;
                var localB = seatSpecB.Local;
                var cardsA = localA.Build();
                if (watch != null) watch.Touch("Build:P2", 0, 0);
                var cardsB = localB.Build();
                if (watch != null) watch.Touch("NewGame", 0, 0);
                game = new Game(new GameConfig
                {
                    FormatType = FormatType.FT_WILD,
                    PoolFormat = GenerationFormat.Wild,
                    Player1HeroClass = LocalDecks.HeroClass(deckA.Hero),
                    Player2HeroClass = LocalDecks.HeroClass(deckB.Hero),
                    Player1Deck = cardsA,
                    Player2Deck = cardsB,
                    Player1Sideboards = localA.Sideboards.Count > 0 ? localA.Sideboards : null,
                    Player2Sideboards = localB.Sideboards.Count > 0 ? localB.Sideboards : null,
                    StartPlayer = 1,
                    Shuffle = true,
                    RandomSeed = seed,
                    SkipMulligan = false,
                    History = true,
                    Logging = false,
                    EnableCorpses = true
                });
                if (watch != null) watch.Touch("StartGame", 0, 0);
                game.StartGame();
            }
            initWatch.Stop();
            if (initWatch.ElapsedMilliseconds > 1000)
            {
                Console.Error.WriteLine(string.Format(
                    "SLOW INIT {0} vs {1} seed={2} ms={3} memMB={4} gen2={5}",
                    deckA.Id, deckB.Id, seed, initWatch.ElapsedMilliseconds,
                    GC.GetTotalMemory(false) / (1024 * 1024), GC.CollectionCount(2)));
                Console.Error.Flush();
            }
            var seats = new[] { game.Player1, game.Player2 };
            for (int i = 0; i < 2; i++)
            {
                if (watch != null) watch.Touch("Mulligan:P" + (i + 1), 0, 0);
                var seat = seats[i];
                var offered = seat.Choice.Choices.Select(id => new MulliganCard(id, game.IdEntityDic[id].Card.Id, game.IdEntityDic[id].Card.Cost)).ToArray();
                var view = new MulliganView(offered, seat != game.FirstPlayer, decks[i].ExpandedCardIds(), seat.Opponent.Hero.Card.Class);
                var kept = BotDriver.Mulligan(view, new DeckPlanMulligan(plans[i])).ToList();
                if (replay != null)
                {
                    var keptSet = new HashSet<int>(kept);
                    string offStr = string.Join(",", offered.Select(c => c.CardId + "(" + c.Cost + ")"));
                    string keepStr = string.Join(",", offered.Where(c => keptSet.Contains(c.EntityId)).Select(c => c.CardId));
                    replay.AppendLine(string.Format("  MULL P{0} ({1}) coin={2} offered=[{3}] kept=[{4}]",
                        i + 1, decks[i].Id, seat != game.FirstPlayer ? 1 : 0, offStr, keepStr));
                }
                if (watch != null) watch.Touch("MulliganProcess:P" + (i + 1), 0, 0);
                if (!game.Process(ChooseTask.Mulligan(seat, kept)))
                    throw new InvalidOperationException("mulligan rejected for seat " + (i + 1));
            }
            if (watch != null) watch.Touch("MainBegin", 0, 0);
            if (game.Step == Step.BEGIN_MULLIGAN) game.MainBegin();

            var indices = new int[2];
            int lastTurn = -1;
            int lastReplayTurn = -1;
            int lastReplaySeat = -1;
            int actionsThisTurn = 0;
            int activeTurn = -1;
            double seat0TurnMs = 0.0, seat1TurnMs = 0.0;
            bool seat0Acted = false, seat1Acted = false;
            Action flushTurnLatency = () =>
            {
                if (seat0Acted) latA.Add(seat0TurnMs);
                if (seat1Acted) latB.Add(seat1TurnMs);
                activeTurn = -1;
                seat0TurnMs = 0.0; seat1TurnMs = 0.0;
                seat0Acted = false; seat1Acted = false;
            };
            while (game.State != State.COMPLETE && game.Turn <= MaxHalfTurns && result.Moves < MaxMovesPerGame)
            {
                if (gameWatch.Elapsed.TotalSeconds > MaxGameWallSeconds)
                {
                    result.Error = "Timeout: exceeded " + MaxGameWallSeconds + "s wall time at turn " + game.Turn + " moves " + result.Moves;
                    break;
                }
                var pending = game.GetPendingDecisions().FirstOrDefault(d => d.Kind != DecisionKind.Options);
                var seat = pending == null ? game.CurrentPlayer : seats.Single(s => s.Id == pending.ControllerId);
                int i = seat == seats[0] ? 0 : 1;
                if (game.Turn != lastTurn) { lastTurn = game.Turn; actionsThisTurn = 0; }
                if (pending == null && actionsThisTurn >= MaxActionsPerTurn)
                {
                    if (watch != null) watch.Touch("EndTurnCap:P" + (i + 1), game.Turn, result.Moves);
                    if (!game.Process(EndTurnTask.Any(seat))) break;
                    result.Moves++;
                    continue;
                }

                if (watch != null) watch.Touch((pending != null ? "DecideChoice:P" : "Decide:P") + (i + 1), game.Turn, result.Moves);
                FairBotState capturedView = null;
                var decWatch = Stopwatch.StartNew();
                var decision = BotDriver.Decide(game, seat.PlayerId, styles[i], v =>
                {
                    capturedView = v;
                    var gd = pilots[i].Decide(v, new GoldenContext(game.Turn, indices[i], unchecked(997 * game.Turn + indices[i] * 31), profiles[i]));
                    return gd.ToPilotDecision();
                }, ref indices[i], pilots[i].Options);
                decWatch.Stop();

                if (game.Turn != activeTurn)
                {
                    flushTurnLatency();
                    activeTurn = game.Turn;
                }
                if (i == 0) { seat0TurnMs += decWatch.Elapsed.TotalMilliseconds; seat0Acted = true; }
                else { seat1TurnMs += decWatch.Elapsed.TotalMilliseconds; seat1Acted = true; }

                if (decision.Trace.FallbackReason != null)
                {
                    if (i == 0) result.FallbacksA++;
                    else result.FallbacksB++;
                }

                int blunderBefore = blunders != null ? blunders.Count : 0;
                if (trackBlunders && capturedView != null && pending == null)
                    InspectBlunders(capturedView, decision.Task, decks[i], decks[1 - i].Id, blunders);

                if (replay != null && capturedView != null)
                {
                    var f = capturedView.Facts;
                    if (f.Turn != lastReplayTurn || i != lastReplaySeat)
                    {
                        lastReplayTurn = f.Turn;
                        lastReplaySeat = i;
                        replay.AppendLine(FormatTurnSnapshot(f, i + 1, decks[i].Id));
                    }
                    string actionStr = FormatFairAction(f, decision.Task, decision.Trace.FallbackReason);
                    if (blunders != null && blunders.Count > blunderBefore)
                    {
                        var tags = new List<string>();
                        for (int bi = blunderBefore; bi < blunders.Count; bi++)
                            tags.Add(blunders[bi].Kind + (string.IsNullOrEmpty(blunders[bi].Detail) ? "" : ":" + blunders[bi].Detail));
                        actionStr += " [BLUNDER=" + string.Join("|", tags) + "]";
                    }
                    replay.AppendLine("    " + actionStr);
                }

                if (watch != null)
                {
                    string act = decision.Task != null ? decision.Task.PlayerTaskType.ToString() : "NULL";
                    if (decision.Task != null && decision.Task.Source != null && decision.Task.Source.Card != null)
                        act += ":" + decision.Task.Source.Card.Id;
                    watch.Touch((pending != null ? "Answer:P" : "Process:P") + (i + 1), game.Turn, result.Moves, act);
                }
                if (decision.Task is ChooseTask choice && pending != null)
                {
                    string error;
                    if (!game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, choice.Choices), out error))
                        throw new InvalidOperationException("choice rejected: " + error);
                }
                else
                {
                    if (!game.Process(decision.Task))
                        throw new InvalidOperationException("action rejected: " + decision.Task.PlayerTaskType);
                }
                result.Moves++;
                if (pending == null) actionsThisTurn++;
            }
            flushTurnLatency();

            result.Turns = game.Turn;
            if (game.State == State.COMPLETE)
            {
                if (seats[0].PlayState == PlayState.WON) result.Winner = 1;
                else if (seats[1].PlayState == PlayState.WON) result.Winner = 2;
                else result.Winner = 0;
            }
            else
            {
                result.Winner = 0;
            }
            if (replay != null)
            {
                replay.AppendLine(string.Format("  RESULT winner={0} turns={1} moves={2} fb1={3} fb2={4}",
                    result.Winner == 0 ? "DRAW" : ("P" + result.Winner), result.Turns, result.Moves,
                    result.FallbacksA, result.FallbacksB));
            }
        }
        catch (Exception ex)
        {
            result.Error = ex.GetType().Name + ": " + ex.Message;
            result.Winner = 0;
            if (replay != null)
                replay.AppendLine("  RESULT ERROR " + result.Error);
        }
        gameWatch.Stop();
        result.GameMs = gameWatch.Elapsed.TotalMilliseconds;
        result.LatenciesA = latA.ToArray();
        result.LatenciesB = latB.ToArray();
        result.Blunders = blunders;
        result.Replay = replay != null ? replay.ToString() : null;
        return result;
    }

    // Strictly uses projected FairFacts; never reads authoritative Game state.
    private static string FormatTurnSnapshot(FairFacts f, int seatNum, string deckId)
    {
        var own = f.Own;
        var opp = f.Opponent;
        string wep = own.Weapon != null ? own.Weapon.CardId + ":" + own.Weapon.Attack + "/" + own.Weapon.Durability : "none";
        string ownBoard = string.Join(",", own.Board.Select(m => (m.CardId ?? "?") + "(" + m.Attack + "/" + m.Health + ")"));
        string oppBoard = string.Join(",", opp.Board.Select(m => (m.CardId ?? "?") + "(" + m.Attack + "/" + m.Health + ")"));
        string hand = string.Join(",", own.Hand.Select(c => c.Unknown ? "?" : (c.CardId + "(" + c.Cost + ")")));
        string quests = string.Join(",", own.Quests.Select(q => (q.CardId ?? "?") + ":" + (q.Tags.ContainsKey(GameTag.QUEST_PROGRESS) ? q.Tags[GameTag.QUEST_PROGRESS] : 0)));
        return string.Format("  T{0} P{1} ({2}) mana={3}/{4} hp={5}+{6} oppHp={7}+{8} wep={9} ownBoard=[{10}] oppBoard=[{11}] hand=[{12}] quests=[{13}]",
            f.Turn, seatNum, deckId, own.Mana, own.BaseMana, own.Hero.Health, own.Hero.Armor,
            opp.Hero.Health, opp.Hero.Armor, wep, ownBoard, oppBoard, hand, quests);
    }

    private static string FormatFairAction(FairFacts f, PlayerTask task, string fallbackReason)
    {
        if (task == null) return "NULL" + (fallbackReason != null ? " [FB=" + fallbackReason + "]" : "");
        string fb = fallbackReason != null ? " [FB=" + fallbackReason + "]" : "";
        switch (task.PlayerTaskType)
        {
            case PlayerTaskType.PLAY_CARD:
            {
                int srcId = task.Source != null ? task.Source.Id : -1;
                var card = f.Own.Hand.FirstOrDefault(c => c.EntityId == srcId);
                string cardLabel = card != null ? (card.Unknown ? "?" : card.CardId + "(" + card.Cost + ")") : ("ent" + srcId);
                string tgt = task.Target != null ? " -> " + DescribeFairEntity(f, task.Target.Id) : "";
                return "PLAY " + cardLabel + tgt + fb;
            }
            case PlayerTaskType.MINION_ATTACK:
            {
                string src = task.Source != null ? DescribeFairEntity(f, task.Source.Id) : "?";
                string tgt = task.Target != null ? DescribeFairEntity(f, task.Target.Id) : "?";
                return "ATK " + src + " -> " + tgt + fb;
            }
            case PlayerTaskType.HERO_ATTACK:
            {
                string tgt = task.Target != null ? DescribeFairEntity(f, task.Target.Id) : "?";
                return "ATK HERO -> " + tgt + fb;
            }
            case PlayerTaskType.HERO_POWER:
            {
                string tgt = task.Target != null ? " -> " + DescribeFairEntity(f, task.Target.Id) : "";
                return "HP" + tgt + fb;
            }
            case PlayerTaskType.CHOOSE:
            {
                if (task is ChooseTask ct && ct.Choices != null)
                {
                    var parts = ct.Choices.Select(id => DescribeFairEntity(f, id));
                    return "CHOOSE [" + string.Join(",", parts) + "]" + fb;
                }
                return "CHOOSE" + fb;
            }
            case PlayerTaskType.END_TURN:
                return "END_TURN" + fb;
            default:
                return task.PlayerTaskType.ToString() + fb;
        }
    }

    private static string DescribeFairEntity(FairFacts f, int entityId)
    {
        if (entityId == f.Own.Hero.EntityId) return "OWN_HERO";
        if (entityId == f.Opponent.Hero.EntityId) return "HERO";
        var ownM = f.Own.Board.FirstOrDefault(m => m.EntityId == entityId);
        if (ownM != null) return (ownM.CardId ?? "?") + "(" + ownM.Attack + "/" + ownM.Health + ")";
        var oppM = f.Opponent.Board.FirstOrDefault(m => m.EntityId == entityId);
        if (oppM != null) return (oppM.CardId ?? "?") + "(" + oppM.Attack + "/" + oppM.Health + ")";
        var handC = f.Own.Hand.FirstOrDefault(c => c.EntityId == entityId);
        if (handC != null) return handC.Unknown ? "?" : handC.CardId;
        return "ent" + entityId;
    }

    private static void WriteReplayDump(string outputPath, List<string> replays)
    {
        if (string.IsNullOrEmpty(outputPath)) return;
        var dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using (var w = new StreamWriter(outputPath, append: false, Encoding.UTF8))
        {
            w.WriteLine("# WildBench lost-game replay dump (" + replays.Count + " game(s))");
            for (int i = 0; i < replays.Count; i++)
            {
                w.Write(replays[i]);
                w.WriteLine();
            }
        }
        Console.WriteLine("Wrote lost-game replay dump: " + outputPath + " (" + replays.Count + " game(s))");
    }

    // Strictly inspects the pilot's own projected FairBotState; never reads authoritative Game state.
    private static void InspectBlunders(FairBotState view, PlayerTask task, NpcDeckEntry deck, string oppId, List<BlunderHit> hits)
    {
        if (task == null) return;
        var facts = view.Facts;
        var own = facts.Own;
        var opp = facts.Opponent;
        int turn = facts.Turn;

        if (task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source != null)
        {
            string cardId = task.Source.Card.Id;
            int cost = task.Source.Cost;
            var projected = view.FingerprintGame;
            var bot = projected.Player1.PlayerId == own.PlayerId ? projected.Player1 : projected.Player2;

            // 1. premature-shudderwock
            if (cardId == "GIL_820" && !DeckPlaybook.IsShudderReady(own.PlayedCardIds))
                hits.Add(new BlunderHit { Kind = "premature-shudderwock", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = cardId, Detail = "prerequisites not met" });

            // 2. unordered-holy-wrath
            if (cardId == "EX1_365" && own.DeckCount > 2 && !own.DeckOrderedHighToLow)
                hits.Add(new BlunderHit { Kind = "unordered-holy-wrath", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = cardId, Detail = "deck=" + own.DeckCount });

            // 3. empty-time-warp
            if (cardId == "UNG_028t")
            {
                int ownBoardAtk = own.Board.Sum(m => m.Attack);
                if (ownBoardAtk < 4 && opp.Hero.Health > 10)
                    hits.Add(new BlunderHit { Kind = "empty-time-warp", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = cardId, Detail = "atk=" + ownBoardAtk + " oppHp=" + opp.Hero.Health });
            }

            // 4. premature-reno
            if (cardId == "WW_0700")
            {
                int ownLife = own.Hero.Health + own.Hero.Armor;
                int removable = 0;
                for (int mi = 0; mi < opp.Board.Count; mi++)
                    if (!opp.Board[mi].Untouchable) removable++;
                if (removable <= 1 && ownLife > 16)
                    hits.Add(new BlunderHit { Kind = "premature-reno", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = cardId, Detail = "removable=" + removable + " life=" + ownLife });
            }

            // 5. premature-dirty-rat
            if ((cardId == "CFM_790" || cardId == "CORE_CFM_790") && turn <= 3)
            {
                bool hasClear = own.Hand.Any(c =>
                {
                    if (c.EntityId == task.Source.Id || c.Unknown || c.CardId == null) return false;
                    var cls = CardRoleClassifier.Classify(c.CardId);
                    return (cls.Roles & CardRole.Removal) != 0 && cls.Cost <= Math.Max(3, own.MaxMana + 1);
                });
                if (!hasClear)
                    hits.Add(new BlunderHit { Kind = "premature-dirty-rat", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = cardId, Detail = "no clear in hand" });
            }

            // 6. premature-zola (exempt known high-value cheap targets like Zephrys ULD_003, Brann LOE_077, Dirty Rat CFM_790)
            if (cardId == "LOOT_516" || cardId == "CORE_LOOT_516")
            {
                if (!own.Board.Any(m => m.Cost >= 4 || (m.CardId != null && DeckPlaybook.KnownHighValueBounceTargets.Contains(m.CardId))))
                    hits.Add(new BlunderHit { Kind = "premature-zola", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = cardId, Detail = "no high-value target" });
            }

            // 8. res-pool-pollute
            if (deck.Id == "npc-wild-big-priest" && task.Source.Card.Type == CardType.MINION && cost <= 3)
            {
                hits.Add(new BlunderHit { Kind = "res-pool-pollute", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = cardId, Detail = "cost=" + cost });
            }
        }
        else if (task.PlayerTaskType == PlayerTaskType.MINION_ATTACK || task.PlayerTaskType == PlayerTaskType.HERO_ATTACK)
        {
            int oppLife = opp.Hero.Health + opp.Hero.Armor;

            // 7. kingsbane-break
            if (task.PlayerTaskType == PlayerTaskType.HERO_ATTACK && own.Weapon != null
                && own.Weapon.CardId == "LOOT_542" && own.Weapon.Durability == 1)
            {
                int readyAtk = own.Board.Where(m => !m.Exhausted && !m.Frozen && !m.CantAttack && !m.CantAttackHeroes).Sum(m => m.Attack)
                    + own.Weapon.Attack;
                bool hasTutor = own.Hand.Any(c => !c.Unknown && c.CardId != null && WeaponTutors.Contains(c.CardId));
                if (readyAtk < oppLife && !hasTutor)
                    hits.Add(new BlunderHit { Kind = "kingsbane-break", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = "LOOT_542", Detail = "atk=" + readyAtk + " oppLife=" + oppLife });
            }

            // 9. missed-face-trade (exempt Solid Alibi / unrevealed Secrets like Ice Block)
            if (deck.Tags.Archetype == DeckArchetype.Aggro && !opp.HeroDamageCappedToOne && facts.OpponentSecretCount == 0
                && task.Target != null && task.Target.Id != opp.Hero.EntityId)
            {
                var target = opp.Board.FirstOrDefault(m => m.EntityId == task.Target.Id);
                if (target != null && !target.Taunt)
                {
                    int readyBoardAtk = own.Board.Where(m => !m.Exhausted && !m.Frozen && !m.CantAttack && !m.CantAttackHeroes).Sum(m => m.Attack);
                    int heroAtk = own.Weapon != null && !own.Hero.Exhausted && !own.Hero.Frozen && !own.Hero.CantAttack ? own.Hero.Attack : 0;
                    int manaLeft = own.Mana;
                    int burnDmg = 0;
                    foreach (var h in own.Hand.OrderBy(c => c.Cost))
                    {
                        if (h.Unknown || h.CardId == null || h.Cost > manaLeft) continue;
                        var cls = CardRoleClassifier.Classify(h.CardId);
                        if (CardRoleClassifier.IsFaceBurn(cls) && cls.Damage > 0)
                        {
                            burnDmg += cls.Damage;
                            manaLeft -= h.Cost;
                        }
                    }
                    int reachable = readyBoardAtk + heroAtk + burnDmg;
                    if (reachable >= oppLife)
                        hits.Add(new BlunderHit { Kind = "missed-face-trade", DeckId = deck.Id, OpponentId = oppId, Turn = turn, CardId = target.CardId ?? "?", Detail = "reach=" + reachable + " oppLife=" + oppLife });
                }
            }
        }
    }

    // =========================================================================
    // Greedy human-style Wild sparring decks (all verified 30-card Wild-legal)
    // =========================================================================

    private static List<NpcDeckEntry> BuildSparringDecks(NpcDeckLibrary wild)
    {
        NpcDeckEntry CloneOrBuild(string id, string preferredLibId, string name, string cardClass, string hero,
            DeckArchetype arch, params string[] cardSpecs)
        {
            var existing = preferredLibId != null ? wild.Find(preferredLibId) : null;
            if (existing != null)
            {
                return new NpcDeckEntry(id, 1, name, existing.Class, existing.Hero, "sparring", "admitted",
                    null, existing.Tags, new NpcDeckSource("sparring", "", "", "", ""), existing.Cards, existing.Sideboards);
            }
            var cards = cardSpecs.Select(spec =>
            {
                var parts = spec.Split('x');
                return new NpcDeckCard(parts[0], parts.Length > 1 ? int.Parse(parts[1]) : 1);
            }).ToArray();
            return new NpcDeckEntry(id, 1, name, cardClass, hero, "sparring", "admitted",
                null, new NpcDeckTags(arch, 1, 3, 2, 3, LadderBand.Diamond, LadderBand.Legend),
                new NpcDeckSource("sparring", "", "", "", ""), cards, new NpcDeckSideboard[0]);
        }

        var list = new List<NpcDeckEntry>
        {
            // 1. Sargeras + Bloodreaver Gul'dan + Party Planner Vona + Tamsin's Phylactery (30-card singleton Reno control)
            CloneOrBuild("sparring-sargeras-vona-warlock", null, "Sparring Sargeras Vona Warlock",
                "WARLOCK", "HERO_07", DeckArchetype.Control,
                "TTN_960x1", "ICC_831x1", "VAC_945x1", "AV_317x1", "ICC_041x1", "ULD_717x1",
                "CORE_LOOT_368x1", "LOOT_161x1", "LOOT_420x1", "LOOT_014x1", "FP1_022x1",
                "WW_0700x1", "LOE_011x1", "ULD_003x1", "CFM_790x1", "WC_030x1", "FP1_030x1",
                "LOOT_516x1", "CORE_CS2_062x1", "LOOT_043x1", "SCH_514x1", "AV_316x1",
                "CORE_EX1_312x1", "TSC_908x1", "LOE_077x1", "RLK_222x1", "YOG_516x1",
                "VAC_951x1", "WORK_007x1", "LOOT_017x1"),

            // 2. Greedy Reno Priest (30-card singleton disruption/value pile)
            CloneOrBuild("sparring-greedy-reno-priest", null, "Sparring Greedy Reno Priest",
                "PRIEST", "HERO_09", DeckArchetype.Control,
                "WW_0700x1", "LOE_011x1", "ULD_003x1", "WC_030x1", "CFM_790x1", "FP1_030x1",
                "LOOT_516x1", "REV_238x1", "TSC_908x1", "LOE_077x1", "RLK_222x1", "YOG_516x1",
                "ICC_830x1", "CS3_028x1", "CS3_013x1", "SW_448x1", "CFM_020x1", "LOOT_008x1",
                "TTN_429x1", "CORE_EX1_197x1", "UNG_029x1", "VAC_419x1", "AV_324x1", "NX2_019x1",
                "REV_290x1", "REV_253x1", "YOP_032x1", "YOP_006x1", "TRL_258x1", "BG31_BOBx1"),

            // 3. Shadow Pirate Aggro (cloned from library)
            CloneOrBuild("sparring-shadow-pirate-aggro", "npc-wild-priest-shadow-pirate", "Sparring Shadow Pirate Aggro",
                "PRIEST", "HERO_09", DeckArchetype.Aggro),

            // 4. Infinite Shudderwock Shaman
            CloneOrBuild("sparring-infinite-shudderwock", "npc-wild-infinite-shudderwock-shaman", "Sparring Infinite Shudderwock",
                "SHAMAN", "HERO_02", DeckArchetype.Control,
                "GIL_820x1", "LOE_077x1", "LOOT_516x1", "LOOT_358x1", "WC_030x1", "CFM_790x2",
                "FP1_030x1", "CFM_668x2", "DED_509x2", "TSC_908x1", "RLK_222x1", "CORE_EX1_259x2",
                "CORE_EX1_246x2", "CORE_LOOT_373x2", "CFM_696x2", "LOE_016x1", "GIL_622x2",
                "BOT_548x1", "TOY_501x1", "TTN_800x1", "YOP_032x1", "AV_266x1"),

            // 5. Holy Wrath Control Paladin (pinned EX1_365 carries REQ_MINION_TARGET, so it acts as high-cost minion removal/tempo rather than face OTK)
            CloneOrBuild("sparring-holy-wrath-otk", "npc-wild-holy-wrath-paladin", "Sparring Holy Wrath Control",
                "PALADIN", "HERO_04", DeckArchetype.Control,
                "EX1_365x2", "MAW_016x2", "SCH_428x1", "EX1_620x2", "TTN_858x1", "CORE_EX1_619x2",
                "CORE_CS2_093x2", "LOOT_093x2", "AV_206x1", "BOT_909x2", "BOT_911x2", "TSC_908x1",
                "CFM_790x2", "FP1_030x1", "VAC_460x2", "VAC_330x2", "BOT_312x2", "GVG_057x1"),

            // 6. Demon Seed Warlock
            CloneOrBuild("sparring-demon-seed", "npc-wild-demon-seed-warlock", "Sparring Demon Seed",
                "WARLOCK", "HERO_07", DeckArchetype.Combo,
                "SW_091x1", "SCH_514x2", "LOOT_014x2", "CORE_EX1_319x2", "OG_241x2", "BOT_445x2",
                "UNG_809x2", "ICC_041x2", "DAL_606x2", "BT_307x2", "DAL_773x2", "CORE_CS2_062x2",
                "LOOT_043x2", "EX1_620x2", "AV_316x1", "DAL_422x1", "RLK_222x1")
        };

        return list;
    }

    // =========================================================================
    // Context, hooks, stats, Elo
    // =========================================================================

    private static BenchContext LoadContext(IEnumerable<NpcDeckEntry> extraDecks)
    {
        var library = NpcDeckLibrary.Parse(Program.Data("wild-decks-v1.json"));
        var skills = SkillCatalog.Parse(Program.Data("skills-v1.json"));
        var personalities = PersonalityCatalog.Parse(Program.Data("personalities-v1.json"));
        var decksById = library.Decks.ToDictionary(d => d.Id, d => d, StringComparer.Ordinal);
        if (extraDecks != null)
        {
            foreach (var d in extraDecks)
                decksById[d.Id] = d;
        }
        var population = library.Population();
        return new BenchContext
        {
            Library = library,
            DecksById = decksById,
            PlansOnByDeckId = new Dictionary<string, DeckPlan>(StringComparer.Ordinal),
            PlansOffByDeckId = new Dictionary<string, DeckPlan>(StringComparer.Ordinal),
            PlansOnByPlanId = new Dictionary<string, DeckPlan>(StringComparer.Ordinal),
            PlansOffByPlanId = new Dictionary<string, DeckPlan>(StringComparer.Ordinal),
            LocalDecksById = new Dictionary<string, LocalDeck>(StringComparer.Ordinal),
            CategoryById = new Dictionary<string, string>(StringComparer.Ordinal),
            Population = population,
            Skills = skills,
            Personalities = personalities,
            DefaultPersonality = personalities.Find("pro") ?? personalities.Archetypes[0]
        };
    }

    private static void PrepareDecks(BenchContext ctx, IEnumerable<string> ids)
    {
        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            var entry = ctx.DecksById[id];
            if (!ctx.PlansOnByDeckId.ContainsKey(id))
            {
                var planOn = AutoDeckPlan.Derive(entry, true);
                var planOff = AutoDeckPlan.Derive(entry, false);
                ctx.PlansOnByDeckId[id] = planOn;
                ctx.PlansOffByDeckId[id] = planOff;
                ctx.PlansOnByPlanId[entry.EffectivePlanId] = planOn;
                ctx.PlansOffByPlanId[entry.EffectivePlanId] = planOff;
            }
            if (!ctx.LocalDecksById.ContainsKey(id))
            {
                var local = BuildLocalDeck(entry);
                // Validate up front single-threaded so broken sparring/library decks fail immediately.
                var built = local.Build();
                int expectedCount = entry.Cards.Sum(c => c.Count);
                Program.Require(built.Count == expectedCount,
                    "deck " + id + " built " + built.Count + " cards, expected " + expectedCount);
                ctx.LocalDecksById[id] = local;
            }
        }
    }

    private static LocalDeck BuildLocalDeck(NpcDeckEntry entry)
    {
        var local = new LocalDeck(entry.Id, entry.Name, entry.Hero, entry.Name,
            "WildBench deck " + entry.Id, NpcDeckLibrary.StyleFor(entry.Tags.Archetype), new string[0],
            entry.ExpandedCardIds().ToArray(), entry.Source?.Url, classic: false, wild: true, drafted: false);
        if (entry.Sideboards.Count != 0)
        {
            local.WithSideboards(entry.Sideboards.Select(board => new LocalSideboard
            {
                Source = board.Owner,
                Cards = board.Cards.SelectMany(c => Enumerable.Repeat(c.Id, c.Count)).ToList()
            }), complete: true, allowInactive: true);
        }
        return local;
    }

    private static void InstallHooks(BenchContext ctx)
    {
        NpcWorldHooks.Reset();
        var planMapOn = ctx.PlansOnByPlanId;
        var planMapOff = ctx.PlansOffByPlanId;
        var pop = ctx.Population;
        NpcWorldHooks.PlanForId = id => planMapOn.TryGetValue(id, out var p) ? p : (planMapOff.TryGetValue(id, out var pf) ? pf : null);
        NpcWorldHooks.Population = () => pop;
    }

    private static AiFixes MakeFixes(bool playbooksOn)
    {
        if (playbooksOn || !HasPlaybooksFlag) return new AiFixes();
        return new AiFixes(new[] { PlaybooksFixId });
    }

    private static SkillProfile ResolveSkill(SkillCatalog catalog, string id)
    {
        if (string.Equals(id, "fast", StringComparison.OrdinalIgnoreCase))
        {
            var master = catalog.Find("master");
            Program.Require(master != null, "unknown base skill tier: master");
            var mb = master.Budget;
            var fastBudget = new Budget(10000, 2500, 500, 4, 3, 100, 12,
                mb.Dedupe, mb.TurnSearchSeconds, mb.TurnWallSeconds, mb.Brain);
            return new SkillProfile("fast", master.Tier, master.RatingMin, master.RatingMax,
                fastBudget, 0, 1, master.ReplyBlendScale, new MistakeRule[0], 0)
                { PersonalityStyle = master.PersonalityStyle };
        }
        var skill = catalog.Find(id);
        Program.Require(skill != null, "unknown skill tier: " + id);
        return skill;
    }

    private static void RecordTarget(DeckStats s, GameResult r, bool targetIsSeat1)
    {
        if (r.Error != null)
        {
            s.Errors++;
            return;
        }
        s.Games++;
        s.TotalGameMs += r.GameMs;
        if (r.Winner == 0) s.Draws++;
        else if ((r.Winner == 1) == targetIsSeat1) s.Wins++;
        else s.Losses++;
        s.Fallbacks += targetIsSeat1 ? r.FallbacksA : r.FallbacksB;
        var lats = targetIsSeat1 ? r.LatenciesA : r.LatenciesB;
        if (lats != null && lats.Length > 0) s.Latencies.AddRange(lats);
    }

    private static string CategoryForDeck(NpcDeckEntry d)
    {
        foreach (var cat in AbCategories)
            if (cat.DeckIds.Contains(d.Id, StringComparer.Ordinal)) return cat.Name;
        return d.Tags.Archetype.ToString();
    }

    private static void FitElo(string[] deckIds, List<KeyValuePair<string, KeyValuePair<string, double>>> games,
        Dictionary<string, double> ratings)
    {
        // Regularized Bradley-Terry / logistic Elo MLE with a 0.5-draw prior against 1500.
        const double ln10Over400 = 0.005756462732485114;
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        int n = deckIds.Length;
        var r = new double[n];
        for (int i = 0; i < n; i++) { index[deckIds[i]] = i; r[i] = ratings[deckIds[i]]; }

        var actual = new double[n];
        var edges = new List<KeyValuePair<int, int>>(games.Count);
        foreach (var g in games)
        {
            int a = index[g.Key];
            int b = index[g.Value.Key];
            double s = g.Value.Value;
            actual[a] += s;
            actual[b] += 1.0 - s;
            edges.Add(new KeyValuePair<int, int>(a, b));
        }

        var exp = new double[n];
        var hess = new double[n];
        for (int iter = 0; iter < 150; iter++)
        {
            Array.Clear(exp, 0, n);
            Array.Clear(hess, 0, n);
            for (int i = 0; i < n; i++)
            {
                double p0 = 1.0 / (1.0 + Math.Pow(10.0, (1500.0 - r[i]) / 400.0));
                exp[i] += p0;
                hess[i] += p0 * (1.0 - p0);
            }
            for (int k = 0; k < edges.Count; k++)
            {
                int a = edges[k].Key;
                int b = edges[k].Value;
                double p = 1.0 / (1.0 + Math.Pow(10.0, (r[b] - r[a]) / 400.0));
                double w = p * (1.0 - p);
                exp[a] += p; exp[b] += 1.0 - p;
                hess[a] += w; hess[b] += w;
            }
            double maxStep = 0;
            for (int i = 0; i < n; i++)
            {
                double grad = actual[i] + 0.5 - exp[i];
                double denom = Math.Max(0.25, hess[i]) * ln10Over400;
                double step = Math.Max(-80.0, Math.Min(80.0, grad / denom));
                r[i] += step;
                if (Math.Abs(step) > maxStep) maxStep = Math.Abs(step);
            }
            double mean = r.Average();
            for (int i = 0; i < n; i++) r[i] += 1500.0 - mean;
            if (maxStep < 0.05) break;
        }
        for (int i = 0; i < n; i++) ratings[deckIds[i]] = r[i];
    }

    private static void PrintCalibrationRows(BenchContext ctx, IEnumerable<string> ids,
        Dictionary<string, DeckStats> stats, Dictionary<string, double> ratings)
    {
        foreach (var id in ids)
        {
            var d = ctx.DecksById[id];
            var s = stats[id];
            Console.WriteLine(string.Format("  {0,-40} {1,-8} {2,-8} T{3}  {4,2}-{5,2}-{6,2}  WR={7,5:0.0}%  Elo={8,6:0.0}  p95={9,5:0.0}ms  fb={10}",
                id, d.Tags.Archetype, d.Admission, d.Tags.PowerTier, s.Wins, s.Losses, s.Draws,
                s.WinRate * 100.0, ratings[id], Percentile(s.Latencies, 0.95), s.Fallbacks));
        }
    }

    // =========================================================================
    // Offline coordinate optimizer (--wild-tune) over PlaybookWeights.Active
    // =========================================================================

    private static readonly string[] TuneTargetIds =
    {
        "npc-wild-kingsbane-rogue",
        "npc-wild-hostage-waygate-mage",
        "npc-wild-infinite-shudderwock-shaman",
        "npc-wild-warlock-discard",
        "npc-wild-won-discard-warlock",
        "npc-wild-big-priest"
    };

    private static readonly string[] TuneSentinelIds =
    {
        "npc-wild-priest-shadow-pirate",
        "npc-wild-xl-blood-dk"
    };

    private static readonly string[] TuneOpponents =
    {
        "npc-wild-priest-shadow-pirate",
        "npc-wild-paladin-handbuff",
        "npc-wild-xl-blood-dk"
    };

    private sealed class TuneParam
    {
        public readonly string Name;
        public readonly Func<PlaybookWeights, double> Get;
        public readonly Action<PlaybookWeights, double> Set;
        public readonly double Step;
        public readonly double Min;
        public readonly double Max;
        public TuneParam(string name, Func<PlaybookWeights, double> get, Action<PlaybookWeights, double> set, double step, double min, double max)
        { Name = name; Get = get; Set = set; Step = step; Min = min; Max = max; }
    }

    internal static void RunTune(int maxSteps, string skillId)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var sw = Stopwatch.StartNew();
        var ctx = LoadContext(null);
        var skill = ResolveSkill(ctx.Skills, string.IsNullOrEmpty(skillId) ? "fast" : skillId);
        var fixesOn = MakeFixes(true);
        var targets = TuneTargetIds.Where(id => ctx.DecksById.ContainsKey(id)).ToArray();
        var sentinels = TuneSentinelIds.Where(id => ctx.DecksById.ContainsKey(id)).ToArray();
        var opps = TuneOpponents.Where(id => ctx.DecksById.ContainsKey(id)).ToArray();
        PrepareDecks(ctx, targets.Concat(sentinels).Concat(opps).Distinct());
        InstallHooks(ctx);
        try
        {

        // Compact coordinate grid covering the key replay-sensitive parameters.
        var parameters = new[]
        {
            new TuneParam("DefenderHoldDampen", w => w.DefenderHoldDampen, (w, v) => w.DefenderHoldDampen = v, 0.15, 0.1, 0.8),
            new TuneParam("AggressorFaceBoost", w => w.AggressorFaceBoost, (w, v) => w.AggressorFaceBoost = v, 2.5, 2.0, 12.0),
            new TuneParam("ComboDisruptionBoost", w => w.ComboDisruptionBoost, (w, v) => w.ComboDisruptionBoost = v, 3.0, 2.0, 14.0),
            new TuneParam("KingsbaneAtkScale", w => w.KingsbaneAtkScale, (w, v) => w.KingsbaneAtkScale = v, 0.6, 1.4, 4.0),
            new TuneParam("ShudderHoldBonus", w => w.ShudderHoldBonus, (w, v) => w.ShudderHoldBonus = v, 4.0, 8.0, 24.0),
            new TuneParam("DirtyRatEarlyNoClearHold", w => w.DirtyRatEarlyNoClearHold, (w, v) => w.DirtyRatEarlyNoClearHold = v, 6.0, 16.0, 40.0),
            new TuneParam("BonewebBoardPenalty", w => w.BonewebBoardPenalty, (w, v) => w.BonewebBoardPenalty = v, 4.0, 6.0, 20.0),
            new TuneParam("SolidAlibiSaveBonus", w => w.SolidAlibiSaveBonus, (w, v) => w.SolidAlibiSaveBonus = v, 6.0, 8.0, 28.0),
            new TuneParam("TwoTurnComboLethalBonus", w => w.TwoTurnComboLethalBonus, (w, v) => w.TwoTurnComboLethalBonus = v, 8.0, 14.0, 44.0)
        };

        Func<PlaybookWeights, (double targetScore, double sentinelScore, int errors)> eval = candidate =>
        {
            var prev = PlaybookWeights.Active;
            PlaybookWeights.Active = candidate;
            try
            {
                var jobs = new List<(string id, bool isSent, int pair, int seat)>();
                foreach (var tid in targets)
                    for (int p = 0; p < opps.Length; p++)
                    { jobs.Add((tid, false, p, 0)); jobs.Add((tid, false, p, 1)); }
                foreach (var sid in sentinels)
                    for (int p = 0; p < opps.Length; p++)
                    { jobs.Add((sid, true, p, 0)); jobs.Add((sid, true, p, 1)); }

                var scores = new double[jobs.Count];
                int errors = 0;
                int threads = BenchThreads();
                Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = threads }, j =>
                {
                    var job = jobs[j];
                    var d = ctx.DecksById[job.id];
                    var opp = ctx.DecksById[opps[job.pair]];
                    int seed = StableHash("tune:" + job.id + ":" + opp.Id + ":" + job.pair);
                    var r = job.seat == 0
                        ? PlayGame(ctx, d, opp, fixesOn, fixesOn, true, true, skill, ctx.DefaultPersonality, seed, false)
                        : PlayGame(ctx, opp, d, fixesOn, fixesOn, true, true, skill, ctx.DefaultPersonality, seed, false);
                    if (r.Error != null)
                    {
                        Interlocked.Increment(ref errors);
                        scores[j] = 0.0;
                    }
                    else
                    {
                        scores[j] = r.Winner == (job.seat == 0 ? 1 : 2) ? 1.0
                            : r.Winner == 0 ? 0.5 : 0.0;
                    }
                });

                double tw = 0, tc = 0, swSum = 0, sc = 0;
                for (int j = 0; j < jobs.Count; j++)
                {
                    if (jobs[j].isSent) { swSum += scores[j]; sc++; }
                    else { tw += scores[j]; tc++; }
                }
                return (tc > 0 ? tw / tc : 0, sc > 0 ? swSum / sc : 0, errors);
            }
            finally
            {
                PlaybookWeights.Active = prev;
            }
        };

        var best = PlaybookWeights.Default.Clone();
        var baseRes = eval(best);
        if (baseRes.errors > 0)
            throw new InvalidOperationException("WildTune baseline encountered " + baseRes.errors + " error(s)/timeout(s); aborting tuning.");
        double bestTarget = baseRes.targetScore;
        double baseSentinel = baseRes.sentinelScore;
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "Wild Tune: targets={0} sentinels={1} opps={2} skill={3} steps={4} baseline targetWR={5:0.0}% sentinelWR={6:0.0}% ({7:0.0}s)",
            targets.Length, sentinels.Length, opps.Length, skill.Id, maxSteps,
            bestTarget * 100.0, baseSentinel * 100.0, sw.Elapsed.TotalSeconds));
        Console.Out.Flush();

        int evals = 0;
        for (int i = 0; i < parameters.Length && evals < maxSteps; i++)
        {
            var prm = parameters[i];
            double orig = prm.Get(best);
            foreach (double dir in new[] { -1.0, 1.0 })
            {
                if (evals >= maxSteps) break;
                double val = Math.Max(prm.Min, Math.Min(prm.Max, orig + dir * prm.Step));
                if (Math.Abs(val - orig) < 1e-6) continue;
                var cand = best.Clone();
                prm.Set(cand, val);
                evals++;
                var res = eval(cand);
                bool accepted = res.errors == 0 && res.targetScore > bestTarget + 0.01 && res.sentinelScore >= baseSentinel - 0.02;
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "  [{0}/{1}] {2}={3:0.##} (was {4:0.##}) -> targetWR={5:0.0}% sentinelWR={6:0.0}% err={7} {8} ({9:0.0}s)",
                    evals, maxSteps, prm.Name, val, orig, res.targetScore * 100.0, res.sentinelScore * 100.0, res.errors,
                    accepted ? "ACCEPT" : "reject", sw.Elapsed.TotalSeconds));
                Console.Out.Flush();
                if (accepted)
                {
                    best = cand;
                    bestTarget = res.targetScore;
                    orig = val;
                    break;
                }
            }
        }

        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "Wild Tune DONE: best targetWR={0:0.0}% (base {1:0.0}%) elapsed={2:0.0}s",
            bestTarget * 100.0, baseRes.targetScore * 100.0, sw.Elapsed.TotalSeconds));
        foreach (var prm in parameters)
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0} = {1:0.##}", prm.Name, prm.Get(best)));
        Console.Out.Flush();
        }
        finally
        {
            NpcWorldHooks.Reset();
        }
    }

    private static double EloFromWinRate(double p)
    {
        if (p < 0.005) p = 0.005;
        if (p > 0.995) p = 0.995;
        return 400.0 * Math.Log10(p / (1.0 - p));
    }

    private static double Mean(List<double> values) => values.Count == 0 ? 0 : values.Average();

    private static double Percentile(List<double> values, double q)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(v => v).ToArray();
        int idx = (int)Math.Ceiling(q * sorted.Length) - 1;
        if (idx < 0) idx = 0;
        if (idx >= sorted.Length) idx = sorted.Length - 1;
        return sorted[idx];
    }

    private static string PairKey(string a, string b) =>
        string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;

    private static int StableHash(string text)
    {
        unchecked
        {
            int h = (int)2166136261;
            foreach (char ch in text) { h ^= ch; h *= 16777619; }
            return h;
        }
    }
}
