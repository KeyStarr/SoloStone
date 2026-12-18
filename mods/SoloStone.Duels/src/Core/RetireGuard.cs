using System;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>The only actions that may retire a run (RunManager.Abandon refuses anything else).</summary>
    public static class RetireOrigin
    {
        /// <summary>The play mat's own Retire button, confirmed in its confirmation popup, both by real input.</summary>
        public const string RetireButton = "player-confirmed:retire-button";
        /// <summary>The plugin screen's "Retire run" button, confirmed with "Yes, retire".</summary>
        public const string PluginScreen = "player-confirmed:plugin-screen";
        /// <summary>Automated tests on their own save folder.</summary>
        public const string Test = "test";

        public static bool IsValid(string origin) { return origin == RetireButton || origin == PluginScreen || origin == Test; }
    }

    /// <summary>
    /// 0.6 root-cause fix for runs that ended without the player retiring them. The client's play mat writes "retired"
    /// (game-save subkey 662) only in AdventureDungeonCrawlDisplay.OnRetirePopupResponse, which first navigates Back and
    /// then saves; it treats EVERY answer except CANCEL as "retire" (OK too), and 0.5 retired the run on any such save
    /// with no check of who answered. Logs of 2026-11-13 15:00 (2-1), 15:43 (unattended test) and 17:23 (1-0) all show
    /// exactly "Back ... saved 662=1 ... retired".
    /// Now a retirement needs, in this order: a real click on the Retire button (input seen that frame), then CONFIRM in its
    /// popup by real input; only then is the next 662 save accepted, once, for that run. Everything else (OK, a programmatic
    /// answer, Back, a scene change, an idle screen) leaves the run as it is.
    /// </summary>
    public sealed class RetireGuard
    {
        private string buttonRun, armedRun;
        private float buttonAt;
        public string LastDecision = "";

        /// <summary>The Retire button's click event. True when it came with real player input.</summary>
        public bool ButtonPressed(string runId, bool runOver, bool realInput, float now)
        {
            if (runOver || string.IsNullOrEmpty(runId) || !realInput) { buttonRun = null; LastDecision = "Retire button event without player input or on a finished run: ignored"; return false; }
            buttonRun = runId; buttonAt = now;
            LastDecision = "Retire button pressed";
            return true;
        }

        /// <summary>The confirmation popup's answer. True (let the client save "retired") only for CONFIRM by real input after
        /// a real Retire click on the same run within the popup's lifetime (2 minutes).</summary>
        public bool PopupAnswered(string runId, bool runOver, bool confirm, bool realInput, float now)
        {
            bool ok = !runOver && confirm && realInput && buttonRun != null && buttonRun == runId && now - buttonAt <= 120f;
            LastDecision = ok ? "retirement confirmed by the player" : "retire popup answer refused (confirm=" + confirm + ", input=" + realInput
                + ", button=" + (buttonRun == runId) + ", over=" + runOver + ")";
            buttonRun = null;
            armedRun = ok ? runId : null;
            return ok;
        }

        /// <summary>The client's "retired" save. Returns the verified origin once for an armed run, else null (ignore it).</summary>
        public string ConsumeRetiredSave(string runId)
        {
            if (armedRun == null || armedRun != runId) { LastDecision = "\"retired\" save without a confirmed Retire: ignored, run kept"; return null; }
            armedRun = null;
            LastDecision = "retired save accepted (confirmed Retire)";
            return RetireOrigin.RetireButton;
        }

        public void Reset() { buttonRun = null; armedRun = null; }
    }
}
