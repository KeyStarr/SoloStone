using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.Badlands
{
    /// <summary>
    /// Server sub-spells named by the cards' OWN client CardDefs (m_SubSpellEffectDefs / effect defs read from the installed
    /// client bundles). Same row shape as SoloStone.Duels' DuelsFx: SUB_SPELL_START
    /// with source and targets, a META TARGET row, the gameplay rows, SUB_SPELL_END. No guessed or look-alike prefab is used.
    /// </summary>
    internal static class Visuals
    {
        // Kobold Miner (WW_001) CardDef m_SubSpellEffectDefs[0].
        internal const string ExcavateCommon = LocalEffects.ExcavateCommon;
        // Therazane (DEEP_036) CardDef m_SubSpellEffectDefs[0..1].
        internal const string TherazaneDeathrattle = LocalEffects.TherazaneDeathrattle;
        internal const string TherazaneHandBuff = LocalEffects.TherazaneHandBuff;

        /// <summary>One prefab for every tier: its state machine reads the player's CURRENT_EXCAVATE_TIER (Excavate.Publish).</summary>
        internal static readonly string[] ExcavateTier = { ExcavateCommon, ExcavateCommon, ExcavateCommon, ExcavateCommon };

        internal static int Played;

        internal static void SubSpell(Game g, IEntity source, string prefab, IEnumerable<IEntity> targets, Action body)
        {
            if (g == null || !g.History || source == null || string.IsNullOrEmpty(prefab)) { body(); return; }
            var ids = (targets ?? new IEntity[0]).Where(t => t != null).Select(t => t.Id).ToList();
            g.PowerHistory.Add(new PowerHistorySubSpellStart { Source = source.Id, SpellPrefabGuid = prefab, Targets = new List<int>(ids) });
            if (ids.Count > 0) g.PowerHistory.Add(new PowerHistoryMetaData { Type = MetaDataType.TARGET, Data = 0, Info = new List<int>(ids) });
            Played++;
            Diag.Log("sub-spell " + prefab.Split(':')[0] + " source #" + source.Id + " targets " + string.Join(",", ids.Select(i => i.ToString()).ToArray()));
            try { body(); }
            finally { g.PowerHistory.Add(new PowerHistorySubSpellEnd()); }
        }
    }
}
