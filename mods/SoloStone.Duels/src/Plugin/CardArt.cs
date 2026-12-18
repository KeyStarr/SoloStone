using System;
using System.Collections.Generic;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// Original card portraits from the installed client (DefLoader → CardDef → GetPortraitTexture). Loaded a few per frame
    /// and cached for the session; handles are kept alive so the client does not unload the textures under the screen.
    /// A failed portrait load leaves the tile text visible. The default premium variant is zero.
    /// </summary>
    internal static class CardArt
    {
        private static readonly Dictionary<string, Texture> textures = new Dictionary<string, Texture>(StringComparer.Ordinal);
        private static readonly HashSet<string> failed = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<object> handles = new List<object>();
        private static readonly Queue<string> queue = new Queue<string>();
        private static readonly HashSet<string> queued = new HashSet<string>(StringComparer.Ordinal);

        internal static Texture Get(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return null;
            Texture t;
            if (textures.TryGetValue(cardId, out t)) return t;
            if (!failed.Contains(cardId) && queued.Add(cardId)) queue.Enqueue(cardId);
            return null;
        }

        /// <summary>Loads up to two queued portraits (called once per frame).</summary>
        internal static void Pump()
        {
            for (int i = 0; i < 2 && queue.Count > 0; i++)
            {
                string id = queue.Dequeue();
                queued.Remove(id);
                try
                {
                    var tex = Load(id);
                    if (tex != null) textures[id] = tex; else failed.Add(id);
                }
                catch (Exception error)
                {
                    failed.Add(id);
                    DuelsPlugin.Warn("portrait " + id + " unavailable: " + error.GetBaseException().Message);
                }
            }
        }

        private static Texture Load(string id)
        {
            var loader = DefLoader.Get();
            if (loader == null) return null;
            var holder = loader.GetCardDef(DuelsPassiveArt.PortraitCardId(id));   // 0.27: a custom passive shows its art donor
            if (holder == null) return null;
            handles.Add(holder);
            if (holder.CardDef == null) return null;
            var handle = holder.CardDef.GetPortraitTexture(TAG_PREMIUM.NORMAL, 0, true, false);
            if (handle == null) return null;
            handles.Add(handle);
            return handle.Asset;
        }
    }
}
