using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>
    /// 0.27: the 40 custom passive treasures show an existing Battlegrounds illustration instead of their host card's art.
    /// A custom treasure lives on an unused Duels host card (data\custom-treasures.json); data\custom-treasure-art.tsv maps
    /// each host to its art donor (resolved by exact English name in the client's CARD table; texture GUID, ART id and
    /// perceptual hash checked against every collectible card, every original Duels treasure and the other donors).
    ///
    /// Only the portrait texture is swapped, the way SoloStone shows Nefarian's Creation with its dragon's art
    /// (NativeCreationPortrait): after Actor.UpdatePortraitTexture has set the host's own portrait, and in the history tile's
    /// init info before HistoryCard.LoadTile reads it. Name, text, frame, card type, effects and sounds stay the host's
    /// (the original Duels passive treasure frame). The donor's CardDef only lends its portrait texture; no client asset is
    /// changed. Host cards exist only in Duels, so no other mode can show them. Every hook is optional: a client change
    /// leaves the host art and logs one warning.
    /// </summary>
    internal static class DuelsPassiveArt
    {
        internal sealed class Assignment { public string Design, Name, Host, Donor, DonorName, Portrait; public int DonorDbf; }
        internal static readonly Dictionary<string, Assignment> ByHost = new Dictionary<string, Assignment>(StringComparer.Ordinal);
        private static readonly Dictionary<int, Texture> textures = new Dictionary<int, Texture>();
        private static readonly HashSet<int> failed = new HashSet<int>();
        private static readonly List<object> leases = new List<object>();
        private static FieldInfo tileEntity, tilePortrait;
        internal static int Swapped, TileSwapped;
        internal static string InstallError;

        /// <summary>Tab-separated: design, treasure, host, donorCardId, donorDbf, donorName, portraitRef (header line first).</summary>
        internal static int Load(string tsv)
        {
            ByHost.Clear();
            if (string.IsNullOrEmpty(tsv)) return 0;
            foreach (var line in tsv.Replace("\r", "").Split('\n').Skip(1))
            {
                var p = line.Split('\t');
                if (p.Length < 7 || p[2].Length == 0 || p[3].Length == 0) continue;
                int dbf; if (!int.TryParse(p[4], out dbf) || dbf <= 0) continue;
                ByHost[p[2]] = new Assignment { Design = p[0], Name = p[1], Host = p[2], Donor = p[3], DonorDbf = dbf, DonorName = p[5], Portrait = p[6] };
            }
            return ByHost.Count;
        }

        /// <summary>The card whose portrait a Duels tile or actor shows for this card id (the donor for a custom host).</summary>
        internal static string PortraitCardId(string cardId)
        {
            Assignment a;
            return cardId != null && ByHost.TryGetValue(cardId, out a) ? a.Donor : cardId;
        }

        internal static void Install(Harmony harmony)
        {
            var errors = new List<string>();
            try
            {
                using (var s = typeof(DuelsPassiveArt).Assembly.GetManifestResourceStream("custom-treasure-art.tsv"))
                    if (s != null) using (var r = new StreamReader(s)) Load(r.ReadToEnd());
                var folder = DuelsPlugin.Instance == null ? null : DuelsPlugin.Instance.Folder;
                var over = folder == null ? null : Path.Combine(folder, "custom-treasure-art.tsv");
                if (over != null && File.Exists(over)) Load(File.ReadAllText(over));
            }
            catch (Exception e) { errors.Add("art table: " + e.GetBaseException().Message); }
            try
            {
                var update = AccessTools.Method(typeof(Actor), "UpdatePortraitTexture");
                if (update == null) errors.Add("Actor.UpdatePortraitTexture missing");
                else harmony.Patch(update, postfix: DuelsPlugin.Patch(typeof(DuelsPassiveArt), "AfterPortrait"));
            }
            catch (Exception e) { errors.Add("actor: " + e.GetBaseException().Message); }
            try
            {
                var card = AccessTools.TypeByName("HistoryCard");
                var load = card == null ? null : AccessTools.Method(card, "LoadTile");
                if (load == null) errors.Add("HistoryCard.LoadTile missing");
                else
                {
                    var info = load.GetParameters().Single().ParameterType;
                    tileEntity = AccessTools.Field(info, "m_entity");
                    tilePortrait = AccessTools.Field(info, "m_portraitTexture");
                    if (tileEntity == null || tilePortrait == null) errors.Add(info.Name + ".m_entity / m_portraitTexture missing");
                    else harmony.Patch(load, prefix: DuelsPlugin.Patch(typeof(DuelsPassiveArt), "BeforeTile"));
                }
            }
            catch (Exception e) { errors.Add("history tile: " + e.GetBaseException().Message); }
            InstallError = errors.Count == 0 ? null : string.Join("; ", errors.ToArray());
            DuelsPlugin.Log("custom passive artwork: " + ByHost.Count + " illustrations" + (InstallError == null ? "" : " (" + InstallError + ")"));
        }

        private static void AfterPortrait(Actor __instance)
        {
            try
            {
                if (__instance == null || ByHost.Count == 0) return;
                string id = null;
                var entity = __instance.GetEntity();
                if (entity != null) id = entity.GetCardId();
                if (id == null) { var def = __instance.GetEntityDef(); if (def != null) id = def.GetCardId(); }
                Assignment a;
                if (id == null || !ByHost.TryGetValue(id, out a)) return;
                var texture = PortraitOf(a);
                if (texture == null) return;
                __instance.SetPortraitTexture(texture);
                Swapped++;
            }
            catch (Exception e) { Warn(0, e); }
        }

        private static void BeforeTile(object __0)
        {
            try
            {
                if (__0 == null || ByHost.Count == 0) return;
                var entity = tileEntity.GetValue(__0) as Entity;
                Assignment a;
                if (entity == null || !ByHost.TryGetValue(entity.GetCardId() ?? "", out a)) return;
                var texture = PortraitOf(a);
                if (texture == null) return;
                tilePortrait.SetValue(__0, texture);
                TileSwapped++;
            }
            catch (Exception e) { Warn(0, e); }
        }

        /// <summary>The donor's normal portrait texture through its own CardDef (DefLoader), cached for the session.</summary>
        internal static Texture PortraitOf(Assignment a)
        {
            Texture known;
            if (textures.TryGetValue(a.DonorDbf, out known)) { if (known != null) return known; textures.Remove(a.DonorDbf); }
            if (failed.Contains(a.DonorDbf)) return null;
            try
            {
                var loader = DefLoader.Get();
                var holder = loader == null ? null : loader.GetCardDef(a.Donor);
                if (holder == null || holder.CardDef == null) throw new InvalidOperationException("CardDef of " + a.Donor + " unavailable");
                leases.Add(holder);
                var handle = holder.CardDef.GetPortraitTexture(TAG_PREMIUM.NORMAL, 0, true, false);
                if (handle == null) throw new InvalidOperationException(a.Donor + " has no portrait handle");
                leases.Add(handle);
                var texture = handle.Asset;
                if (texture == null) throw new InvalidOperationException(a.Donor + " has no portrait texture");
                textures[a.DonorDbf] = texture;
                DuelsPlugin.Log("custom passive artwork: " + a.Name + " uses " + a.DonorName + " (" + a.Donor + ", " + texture.name + " " + texture.width + "x" + texture.height + ")");
                return texture;
            }
            catch (Exception e) { failed.Add(a.DonorDbf); Warn(a.DonorDbf, e); return null; }
        }

        // ---- 0.28: the custom ACTIVE treasures' Mana cost outside a match ------------------------------------------------------
        // Reward offers, the deck tray and tooltips show a card from the client's EntityDef (its own card data), i.e. the host's
        // original cost. The hosts exist only in Duels, so their cached EntityDef gets the custom cost once (inside a match the
        // engine sends the cost itself).
        private static bool costsApplied;
        internal static int CostsSet;
        internal static void ApplyCosts()
        {
            if (costsApplied) return;
            try
            {
                var loader = DefLoader.Get();
                if (loader == null || !loader.HasLoadedEntityDefs() || SoloStoneMods.Duels.Content.CustomActiveTreasures.Costs.Count == 0) return;   // until both are loaded
                foreach (var kv in SoloStoneMods.Duels.Content.CustomActiveTreasures.Costs)
                {
                    var def = loader.GetEntityDef(kv.Key);
                    if (def == null) continue;
                    def.SetTag(GAME_TAG.COST, kv.Value);
                    CostsSet++;
                }
                costsApplied = true;
                DuelsPlugin.Log("custom active treasures: client cost set on " + CostsSet + " cards");
            }
            catch (Exception e) { costsApplied = true; DuelsPlugin.Warn("custom active treasure costs (client): " + e.GetBaseException().Message); }
        }

        private static readonly HashSet<int> warned = new HashSet<int>();
        private static void Warn(int key, Exception e)
        {
            if (warned.Add(key)) DuelsPlugin.Warn("custom passive artwork" + (key == 0 ? "" : " " + key) + ": " + e.GetBaseException().Message + " (the host art stays)");
        }
    }
}
