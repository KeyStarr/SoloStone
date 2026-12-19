using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Opponents
{
    /// <summary>
    /// Offline Duels matchmaking against the virtual population. Inputs are ONLY the player's public run record (wins, losses)
    /// and the difficulty setting - never the player's deck, hand or treasures (no counter-picking) and, since 0.25, never the
    /// opponents already met: every match is an independent seeded draw (run seed + match number). The same class, archetype,
    /// Hero Power or player can come up twice in a row; nothing rotates classes or guarantees variety. Steps: a random sample of
    /// virtual players (weighted only by the difficulty's skill range), each at a record near the player's (the original queue
    /// paired similar records); the best Settings.Finalists by record fit are simulated through their whole run and scored for
    /// deck power against the difficulty's power target; a seeded soft choice picks the opponent.
    /// </summary>
    public sealed class VirtualMatchmaker
    {
        private readonly OpponentSettings settings;
        private readonly VirtualPopulation population;
        private readonly VirtualDeckBuilder builder;
        private readonly VirtualRunSimulator simulator;
        private readonly DeckAnalyzer analyzer;
        private readonly DuelsRules rules;
        public readonly List<string> Log = new List<string>();
        public MatchCandidate LastChoice;
        public List<MatchCandidate> LastCandidates = new List<MatchCandidate>();

        public VirtualMatchmaker(OpponentSettings settings, VirtualPopulation population, VirtualDeckBuilder builder, VirtualRunSimulator simulator,
            DeckAnalyzer analyzer, DuelsRules rules)
        { this.settings = settings; this.population = population; this.builder = builder; this.simulator = simulator; this.analyzer = analyzer; this.rules = rules; }

        public OpponentSettings Settings { get { return settings; } }
        public VirtualPopulation Population { get { return population; } }
        public VirtualDeckBuilder Builder { get { return builder; } }
        public VirtualRunSimulator Simulator { get { return simulator; } }
        public DeckAnalyzer Analyzer { get { return analyzer; } }

        /// <summary>The opponent for match matchNumber of this run (deterministic for the run seed and match number only).</summary>
        public VirtualRun Choose(RunState run, int matchNumber)
        {
            var mode = settings.Mode;
            var rng = DuelsRandom.For(run.Seed, "matchmaking", matchNumber);
            // ---- 1. sample players (independent of earlier opponents) ------------------------------------------------------
            int want = Math.Max(settings.Finalists, Math.Min(settings.CandidatesPerMatch, population.Players.Count));
            var players = rng.WeightedDistinct(population.Players, p => SkillFit(p, mode) + 0.02, want);
            // ---- 2. skeletons: record + starting deck (cheap) ------------------------------------------------------------
            var candidates = new List<MatchCandidate>();
            foreach (var p in players)
            {
                var prng = DuelsRandom.For(run.Seed, "virtual-player:" + p.Id, matchNumber);
                int w = NearRecord(run.Wins, rules.MaxWins - 1, prng), l = NearRecord(run.Losses, rules.MaxLosses - 1, prng);
                VirtualRun vr;
                try { vr = builder.Build(p, mode, prng, null, null); }
                catch (Exception e) { Log.Add("skip " + p.Id + ": " + e.GetBaseException().Message); continue; }
                vr.Wins = w; vr.Losses = l;
                var c = new MatchCandidate { Run = vr };
                c.Record = RecordScore(run.Wins, run.Losses, w, l);
                c.Difficulty = SkillFit(p, mode);
                candidates.Add(c);
            }
            if (candidates.Count == 0) throw new InvalidOperationException("no virtual opponent could be built");
            // ---- 3. finalists: full simulated runs and deck power ----------------------------------------------------------
            // (candidates keep the random sample order; record fit ranks them, ties stay random)
            var finalists = candidates.Select((c, i) => new { c, i })
                .OrderByDescending(x => settings.WeightRecord * x.c.Record + settings.WeightDifficulty * x.c.Difficulty).ThenBy(x => x.i)
                .Select(x => x.c).Take(settings.Finalists).ToList();
            foreach (var c in finalists)
            {
                simulator.Advance(c.Run, c.Run.Wins, c.Run.Losses, mode);
                c.Run.Power = analyzer.Power(c.Run);
            }
            var ranked = finalists.OrderBy(c => c.Run.Power.Score).ToList();
            for (int i = 0; i < ranked.Count; i++)
            {
                double r = ranked.Count == 1 ? 0.5 : (double)i / (ranked.Count - 1);
                ranked[i].Power = Math.Max(0, 1 - Math.Abs(r - mode.PowerTarget) * 1.4) * Math.Max(0.5, ranked[i].Run.Power.Confidence);
            }
            foreach (var c in finalists)
                c.Total = settings.WeightRecord * c.Record + settings.WeightPower * c.Power + settings.WeightDifficulty * c.Difficulty;
            double best = finalists.Max(c => c.Total);
            var chosen = rng.WeightedDistinct(finalists, c => Math.Exp((c.Total - best) / 0.08), 1)[0];
            LastChoice = chosen; LastCandidates = finalists;
            Log.Add("matchmaking " + matchNumber + " at " + run.Wins + "-" + run.Losses + " (" + mode.Name + ", independent draw): " + string.Join(" | ", finalists.Select(c =>
                c.Run.Player.DisplayName + " " + c.Run.Wins + "-" + c.Run.Losses + " " + c.Run.Class + " " + (c.Run.Archetype == null ? "-" : c.Run.Archetype.Name) + " power " + c.Run.HeroPowerId
                + " " + c.Explain() + " " + c.Run.Power.Score.ToString("0", CultureInfo.InvariantCulture)).ToArray()) + " -> " + chosen.Run.Player.DisplayName);
            return chosen.Run;
        }

        /// <summary>Same record 1.0; one step away in wins -0.35, in losses -0.25.</summary>
        public static double RecordScore(int pw, int pl, int w, int l)
        {
            return Math.Max(0, 1 - 0.35 * Math.Abs(pw - w) - 0.25 * Math.Abs(pl - l));
        }

        private static int NearRecord(int value, int max, DuelsRandom rng)
        {
            double r = rng.NextDouble();
            int v = r < 0.6 ? value : r < 0.8 ? value - 1 : value + 1;
            return Math.Max(0, Math.Min(max, v));
        }

        /// <summary>1 inside the difficulty's SkillRating range, falling off 400 points outside it.</summary>
        public static double SkillFit(VirtualPlayer p, DifficultyProfile mode)
        {
            int d = p.SkillRating < mode.SkillRatingMin ? mode.SkillRatingMin - p.SkillRating : p.SkillRating > mode.SkillRatingMax ? p.SkillRating - mode.SkillRatingMax : 0;
            return Math.Max(0.05, 1 - d / 400.0);
        }
    }
}
