using System;
using BepInEx;
using HarmonyLib;

namespace SoloStone.Titans
{
    [BepInPlugin(Id, "SoloStone TITANS", "0.2.0")]
    [BepInDependency("solostone.plugin", "0.4.0")]
    [BepInDependency("local.solostone.enginefixes", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "local.solostone.titans";
        private Expansion expansion;
        private Harmony client;

        private void Awake()
        {
            if (!Config.Bind("General", "Enabled", true, "Enable locally scripted TITANS and Fall of Ulduar cards.").Value)
                return;
            try
            {
                expansion = new Expansion();
                expansion.Enable();
                Logger.LogInfo("TITANS: " + expansion.PlayableCount + " collectible effects registered.");
            }
            catch (Exception error)
            {
                if (expansion != null) expansion.Dispose();
                Logger.LogError("TITANS could not load: " + error);
                return;
            }
            if (!Config.Bind("General", "TitanLightSync", true, "Re-reads a Titan's ability lights after an ability was used.").Value) return;
            client = new Harmony(Id + ".client");
            try
            {
                if (!ClientPips.Install(client, this, Logger)) Logger.LogWarning("Titan lights: this client has no matching types; nothing changed.");
            }
            catch (Exception error)
            {
                client.UnpatchSelf();
                Logger.LogWarning("Titan lights could not be patched: " + error.GetBaseException().Message);
            }
        }

        private void OnDestroy()
        {
            if (client != null) client.UnpatchSelf();
            if (expansion != null) expansion.Dispose();
        }
    }
}
