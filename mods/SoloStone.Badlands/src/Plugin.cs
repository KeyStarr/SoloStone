using System;
using BepInEx;

namespace SoloStone.Badlands
{
    [BepInPlugin(Id, "SoloStone Showdown in the Badlands", Version)]
    [BepInDependency("solostone.plugin", "0.4.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "local.solostone.badlands";
        public const string Version = "0.2.2";
        private Expansion expansion;

        private void Awake()
        {
            if (!Config.Bind("General", "Enabled", true,
                "Register Showdown in the Badlands and Delve into Deepholm cards (engine definitions, scripts, Quickdraw, Excavate). " +
                "Disabling restores the previous behaviour after a restart.").Value)
            {
                Logger.LogInfo("Badlands disabled by config.");
                return;
            }
            if (Config.Bind("Diagnostics", "Log", false,
                "Write one BepInEx log line per Badlands event (glow/counter changes, Discover owner and offers, Titan generation, " +
                "T.N.T. targets, Rider attack, deferred effects). Lightweight; off by default.").Value)
                Diag.Sink = line => Logger.LogInfo(line);
            try
            {
                expansion = Expansion.Enable();
                Logger.LogInfo("Badlands " + Version + ": " + expansion.Summary());
            }
            catch (Exception error)
            {
                Expansion.Disable();
                expansion = null;
                Logger.LogError("Badlands could not load and was rolled back: " + error);
            }
        }

        private void OnDestroy()
        {
            if (expansion != null) Expansion.Disable();
        }
    }
}
