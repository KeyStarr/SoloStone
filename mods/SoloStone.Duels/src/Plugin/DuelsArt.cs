using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// Original Duels UI art from the installed client, loaded through the client's own AssetLoader by asset reference
    /// ("name:guid"). The guids come from the client's bundles (tools\tex_guids.py; docs\02-ui-reuse.md). Every load is
    /// logged once with its size; a missing asset leaves that element plain instead of failing the screen.
    /// </summary>
    internal static class DuelsArt
    {
        // Textures (Texture2D) and materials (Material → mainTexture) that survived in the client bundles.
        private static readonly Dictionary<string, string> Textures = new Dictionary<string, string>
        {
            { "background", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_background },
            { "keyart", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_keyart },
            { "hearts", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_hearts },
            { "modeIcon", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_modeIcon },
            { "blackEmpireEvent", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_blackEmpireEvent },
            { "divot", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_divot },
            { "popupFrame", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_popupFrame },
            { "stickyNotes", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_stickyNotes },
            { "vaultFree", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_vaultFree },
            { "lobbyFramePhone", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_lobbyFramePhone },
            { "heroTrayPhone", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_heroTrayPhone }
        };
        private static readonly Dictionary<string, string> Materials = new Dictionary<string, string>
        {
            { "keyartMaterial", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_keyartMaterial },
            { "lobbyFrame", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_lobbyFrame },
            { "crawlMaterial", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_crawlMaterial },
            { "heroTray", SoloStoneMods.Duels.LocalClientBindings.DuelsArt_heroTray }
        };

        private static readonly Dictionary<string, Texture> loaded = new Dictionary<string, Texture>(StringComparer.Ordinal);
        private static readonly HashSet<string> tried = new HashSet<string>(StringComparer.Ordinal);
        internal static readonly List<string> Report = new List<string>();

        internal static Texture Get(string key)
        {
            Texture t;
            if (loaded.TryGetValue(key, out t)) return t;
            if (!tried.Add(key)) return null;
            try
            {
                string reference;
                if (Textures.TryGetValue(key, out reference)) t = LoadTexture(reference);
                else if (Materials.TryGetValue(key, out reference))
                {
                    var m = LoadMaterial(reference);
                    t = m == null ? null : m.mainTexture;
                }
                else return null;
                string line = "art " + key + " " + (t == null ? "NOT LOADED (" + reference + ")" : "loaded " + t.width + "x" + t.height + " " + t.name);
                Report.Add(line);
                DuelsPlugin.Log(line);
            }
            catch (Exception error)
            {
                string line = "art " + key + " failed: " + error.GetBaseException().Message;
                Report.Add(line);
                DuelsPlugin.Warn(line);
                t = null;
            }
            if (t != null) loaded[key] = t;
            return t;
        }

        private static object Loader()
        {
            var get = typeof(AssetLoader).GetMethod("Get", BindingFlags.Public | BindingFlags.Static);
            return get == null ? null : get.Invoke(null, null);
        }

        private static MethodInfo Find(object loader, string name)
        {
            return loader.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == name && m.GetParameters().Length == 2 && m.ReturnType != typeof(bool));
        }

        private static object Reference(MethodInfo method, string reference)
        {
            var type = method.GetParameters()[0].ParameterType;   // AssetReference: implicit conversion from string
            var implicitOp = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == "op_Implicit" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string));
            if (implicitOp != null) return implicitOp.Invoke(null, new object[] { reference });
            var fromString = type.GetMethod("FromAssetString", BindingFlags.Public | BindingFlags.Static);
            return fromString == null ? null : fromString.Invoke(null, new object[] { reference });
        }

        private static Texture LoadTexture(string reference)
        {
            var loader = Loader();
            var method = loader == null ? null : Find(loader, "LoadTexture");
            return method == null ? null : method.Invoke(loader, new[] { Reference(method, reference), (object)false }) as Texture;
        }

        private static Material LoadMaterial(string reference)
        {
            var loader = Loader();
            var method = loader == null ? null : Find(loader, "LoadMaterial");
            return method == null ? null : method.Invoke(loader, new[] { Reference(method, reference), (object)false }) as Material;
        }
    }
}
