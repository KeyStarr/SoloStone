using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One end-of-run chest reward (since 0.29 granted for real through DuelsRewardLedger).</summary>
    public sealed class SimulatedReward
    {
        public string Kind;     // Gold, Dust, Pack
        public int Amount;
    }

    /// <summary>
    /// The Duels end-of-run sequence (reference A 1:41:23-1:41:40), as an explicit state machine so the presentation can
    /// be driven by completion callbacks, survives repeated clicks and never touches the run:
    ///   Overview (back on the run play mat after the match's own "click to continue")
    ///   -> Vault (12 wins: wait for the Casual vault's native entrance to reveal the final count)
    ///   -> Life  (3 losses: the last heart breaks)
    ///   -> Chests (reward chests drop in and are opened; simulated offline rewards)
    ///   -> Results (final wins, result message, hero; New Run / Back to Duels) -> Done.
    /// A retirement shows no dial turn and no lost life (nothing is fabricated). The run is archived BEFORE the sequence
    /// starts, so an interrupted presentation can never revive the run or change it; rewards are visual only, so nothing
    /// can be granted twice. Steps advance only from the step they complete (duplicate callbacks are ignored).
    /// </summary>
    public sealed class EndSequence
    {
        public const string Overview = "Overview", Vault = "Vault", Life = "Life", Chests = "Chests", Results = "Results", Done = "Done";

        public string RunId;
        public string EndKind;
        public int Wins, Losses;
        public string Step = Overview;
        public List<string> Steps = new List<string>();
        public List<SimulatedReward> Rewards = new List<SimulatedReward>();
        public List<string> Skipped = new List<string>();   // decorative steps that failed or timed out (never fatal)
        public string StartedUtc, FinishedUtc;
        public bool Interrupted;

        public static EndSequence For(RunState run, int maxWins)
        {
            var s = new EndSequence { RunId = run.RunId, EndKind = run.EndKindOrDerived(maxWins), Wins = run.Wins, Losses = run.Losses, StartedUtc = RunState.Now() };
            s.Steps.Add(Overview);
            if (s.EndKind == RunEndKind.MaxWins) s.Steps.Add(Vault);
            if (s.EndKind == RunEndKind.MaxLosses) s.Steps.Add(Life);
            s.Steps.Add(Chests);
            s.Steps.Add(Results);
            s.Steps.Add(Done);
            s.Rewards = SimulatedRewards.For(run, maxWins);
            return s;
        }

        public bool IsDone { get { return Step == Done; } }

        /// <summary>Marks 'completed' finished and moves to the next step. Ignored (false) unless it is the current step.</summary>
        public bool Complete(string completed)
        {
            if (completed != Step || IsDone) return false;
            int i = Steps.IndexOf(Step);
            Step = i < 0 || i + 1 >= Steps.Count ? Done : Steps[i + 1];
            if (IsDone) FinishedUtc = RunState.Now();
            return true;
        }

        /// <summary>A decorative step failed or timed out: record it and continue (the run is never affected).</summary>
        public bool Skip(string step, string why)
        {
            if (step != Step || IsDone) return false;
            Skipped.Add(step + ": " + why);
            return Complete(step);
        }

        /// <summary>Next launch after the game closed mid-sequence: the run is already archived; just close the record.</summary>
        public void MarkInterrupted()
        {
            if (IsDone) return;
            Interrupted = true;
            Skipped.Add(Step + ": game closed during the presentation");
            Step = Done;
            FinishedUtc = RunState.Now();
        }
    }

    /// <summary>
    /// Offline chest contents. The original Duels end-of-run chests (reward chest 80) were server data and are not in this
    /// client's REWARD_CHEST table any more; the only reference (video A 1:41:32) is a 12-win run with five chests. The
    /// counts for lower records are an ASSUMPTION (more wins, more chests) kept in this one table so real Duels rewards can
    /// replace it later. Deterministic per run id. Visual only.
    /// </summary>
    public static class SimulatedRewards
    {
        public static int ChestCount(int wins, int maxWins)
        {
            if (wins >= maxWins) return 5;
            if (wins >= 7) return 4;
            if (wins >= 3) return 3;
            return 2;
        }

        /// <summary>
        /// 0.29.3 progressive ladder (user request: no Gold/Dust per match; the end-of-run prize grows with every win).
        /// Index = final wins 0..12. Sized on SoloStone's economy (a won Casual match pays about 40-80 gold, a loss about a
        /// third, a pack costs 100): roughly what the run's matches paid before (about 50 per win plus a base), rising faster
        /// late, with 12 wins clearly the best. Configurable (Rewards.LadderGold / Rewards.LadderDust).
        /// </summary>
        public static int[] LadderGold = { 50, 100, 150, 200, 260, 320, 390, 460, 540, 620, 710, 800, 1000 };
        public static int[] LadderDust = { 0, 5, 10, 20, 30, 40, 55, 70, 85, 100, 120, 140, 200 };

        public static int GoldFor(int wins) { return LadderGold[Math.Max(0, Math.Min(LadderGold.Length - 1, wins))]; }
        public static int DustFor(int wins) { return LadderDust[Math.Max(0, Math.Min(LadderDust.Length - 1, wins))]; }

        /// <summary>Parses "50,100,..." (13 non-negative, non-decreasing numbers); null when invalid.</summary>
        public static int[] ParseLadder(string text)
        {
            try
            {
                var v = (text ?? "").Split(',').Select(s => int.Parse(s.Trim())).ToArray();
                if (v.Length != 13 || v.Any(x => x < 0)) return null;
                for (int i = 1; i < v.Length; i++) if (v[i] < v[i - 1]) return null;
                return v;
            }
            catch { return null; }
        }

        /// <summary>The chest contents for the final record: the ladder's Gold and Dust, split over the chests the record earns
        /// (ChestCount keeps the original chest presentation). The items always sum to exactly the ladder values: what the
        /// chests show is what is granted. Deterministic (no random amounts any more).</summary>
        public static List<SimulatedReward> For(RunState run, int maxWins)
        {
            int count = ChestCount(run.Wins, maxWins);
            int gold = GoldFor(run.Wins), dust = DustFor(run.Wins);
            int dustChests = dust > 0 ? Math.Max(1, count / 2) : 0, goldChests = count - dustChests;
            var list = new List<SimulatedReward>();
            for (int i = 0; i < goldChests; i++) list.Add(new SimulatedReward { Kind = "Gold", Amount = gold / goldChests + (i < gold % goldChests ? 1 : 0) });
            for (int i = 0; i < dustChests; i++) list.Add(new SimulatedReward { Kind = "Dust", Amount = dust / dustChests + (i < dust % dustChests ? 1 : 0) });
            return list.Where(r => r.Amount > 0).ToList();
        }
    }
}
