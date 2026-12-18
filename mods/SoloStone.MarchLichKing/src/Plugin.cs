using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;

namespace SoloStone.MarchLichKing
{
    [BepInPlugin(Id, "SoloStone March of the Lich King", Version)]
    [BepInDependency("solostone.plugin", "0.4.0")]
    [BepInDependency("local.solostone.enginefixes", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "local.solostone.march-lich-king";
        public const string Version = "0.2.0";
        private Expansion expansion;
        private bool loadingClientText = true;

        private void Awake()
        {
            if (!Config.Bind("General", "Enabled", true, "Register the expansion in the offline engine. Restart after changing this option.").Value)
                return;

            bool duels = Config.Bind("Duels", "Enabled", false, "Offer supported expansion cards in SoloStone Duels. Restart after changing this option.").Value;
            try
            {
                expansion = Expansion.Enable(duels);
                if (Config.Bind("Collection", "Enabled", true, "Enable these cards in the offline collection and deck editor.").Value)
                    CollectionBridge.Install(expansion);
                Logger.LogInfo(expansion.Summary());
            }
            catch (Exception error)
            {
                Expansion.Disable();
                expansion = null;
                Logger.LogError("The expansion could not load. Its changes were rolled back. " + error);
            }
        }

        private void Update()
        {
            if (expansion == null || !loadingClientText) return;
            try { loadingClientText = !ClientText.Populate(expansion); }
            catch (Exception error)
            {
                loadingClientText = false;
                Logger.LogWarning("The client card descriptions could not be read for engine tools. " + error.GetBaseException().Message);
            }
        }

        private void OnDestroy()
        {
            if (expansion != null) Expansion.Disable();
        }
    }

    internal static class ClientText
    {
        internal static bool Populate(Expansion expansion)
        {
            var client = AccessTools.TypeByName("GameDbf");
            if (client == null || !(bool)AccessTools.Property(client, "IsLoaded").GetValue(null, null)) return false;

            var loaderType = AccessTools.TypeByName("DefLoader");
            var getLoader = AccessTools.Method(loaderType, "Get", Type.EmptyTypes);
            object loader = getLoader.Invoke(null, null);
            if (loader == null) return false;

            var getEntity = AccessTools.Method(loaderType, "GetEntityDef", new[] { typeof(string) });
            var getText = AccessTools.Method(getEntity.ReturnType, "GetCardTextInHand", Type.EmptyTypes);
            var property = typeof(SabberStoneCore.Model.Card).GetProperty("Text", Expansion.Any);
            foreach (var info in expansion.Records)
            {
                if (!expansion.OwnsDefinition(info.Id)) continue;
                var entity = getEntity.Invoke(loader, new object[] { info.Id });
                if (entity == null) continue;
                string text = (string)getText.Invoke(entity, null);
                if (!string.IsNullOrEmpty(text)) property.SetValue(expansion.Definition(info.Id), text, null);
            }
            return true;
        }
    }
}
