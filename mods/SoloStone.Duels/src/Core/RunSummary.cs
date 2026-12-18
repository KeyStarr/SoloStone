using System;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// End-of-run wording (engine- and Unity-free, so it is tested headless). The header and tier lines are the client's
    /// own Duels strings: GLUE_PVPDR_END_OF_RUN_HEADER "{0} |4(Win,Wins)" and GLUE_PVPDR_END_OF_RUN_TIER_0/1/2/MAX_WIN,
    /// chosen by wins (0-2, 3-6, 7-11, maximum). A retired run gets its own wording and no tier line, so a retirement is
    /// never presented as if it had been played to the end.
    /// </summary>
    public static class RunSummary
    {
        public const string TierMax = "GLUE_PVPDR_END_OF_RUN_TIER_MAX_WIN", Tier2 = "GLUE_PVPDR_END_OF_RUN_TIER_2_WIN",
            Tier1 = "GLUE_PVPDR_END_OF_RUN_TIER_1_WIN", Tier0 = "GLUE_PVPDR_END_OF_RUN_TIER_0_WIN";

        /// <summary>enUS text of the tier strings (data\duels_ui_strings_enUS.tsv), used when the client lookup is unavailable.</summary>
        public static string DefaultText(string key)
        {
            switch (key)
            {
                case TierMax: return "Spectacular! You have achieved the maximum number\nof wins. Congratulations!";
                case Tier2: return "That was a fantastic run.  Want to play again?";
                case Tier1: return "You made some great plays out there.\nDo you want to play again?";
                case Tier0: return "You did your best.\nNow get back out there and try again!";
                default: return null;
            }
        }

        public static string WinsHeader(int wins) { return wins + (wins == 1 ? " Win" : " Wins"); }

        public static string Title(RunState run, int maxWins)
        {
            switch (run.EndKindOrDerived(maxWins))
            {
                case RunEndKind.MaxWins: return "Run Complete";
                case RunEndKind.MaxLosses: return "Run Over";
                case RunEndKind.Retired: return "Run Retired";
                default: return run.HeroName;
            }
        }

        public static void EndOfRunText(RunState run, int maxWins, int maxLosses, Func<string, string> glue, out string header, out string body)
        {
            string kind = run.EndKindOrDerived(maxWins);
            string record = run.Wins + (run.Wins == 1 ? " win" : " wins") + ", " + run.Losses + (run.Losses == 1 ? " loss" : " losses");
            if (kind == RunEndKind.Retired)
            {
                header = "Run Retired";
                body = "You retired this run with " + record + ".\nIt has been added to your Duels history.";
                return;
            }
            header = WinsHeader(run.Wins);
            string tier = run.Wins >= maxWins ? TierMax : run.Wins >= 7 ? Tier2 : run.Wins >= 3 ? Tier1 : Tier0;
            string line = null;
            if (glue != null) try { line = glue(tier); } catch (Exception) { line = null; }
            if (string.IsNullOrEmpty(line) || line == tier) line = DefaultText(tier);
            string reason = kind == RunEndKind.MaxWins ? "Run complete: " + maxWins + " wins." : "Run over: " + maxLosses + " losses.";
            body = line + "\n\n" + reason + "  Final record " + run.Wins + "-" + run.Losses + ".";
        }
    }
}
