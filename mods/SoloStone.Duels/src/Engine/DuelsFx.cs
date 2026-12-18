using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;
    using IPlayable = SabberStoneCore.Model.Entities.IPlayable;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;

    /// <summary>
    /// Client presentation for Duels cards (0.10). Why Duels effects can look "empty" in the client:
    /// the client plays a POWER block's visual from the CardDef of the block's card (PowerSpellController.GetOrCreateEffect:
    /// own card -> m_PlayEffectDef, or m_SubOptionEffectDefs[SubOption] when the block's SubOption is set; another card's
    /// CardDef when the block names an EffectCardId). Several Duels CardDefs in this client have NO play effect at all
    /// (checked in carddef_base_global bundles: Frost Shards PVPDR_YOP_MageP1, Secret Studies PVPDR_DMF_Magep1, Bring on
    /// Recruits PVPDR_DMF_Paladinp1, Call of Madness PVPDR_YOP_PriestP1, Invigorating Bloom PVPDR_DMF_Druidp1, Harvest Time!
    /// PVPDR_YOP_DruidP1, ...): in retail their visuals were sent by the server as SUB_SPELL rows naming a reusable effect
    /// prefab ("ReuseFX_..."), which SoloStone's engine cannot know for Duels cards. This class emits exactly those rows:
    ///  - SubSpell: SUB_SPELL_START (prefab, source) + META_DATA TARGET + the effect's own rows + SUB_SPELL_END, the shape
    ///    of the retail Power.log (e.g. ReuseFX_Holy_Missile_Smite in 2026-10 logs);
    ///  - SubOption: a nested POWER block of the card with SubOption = n, so the client plays the card's OWN
    ///    m_SubOptionEffectDefs[n] (Wyrm Bolt's Mana Wyrm spawn "ReuseFX_CustomSpawn_Arcane_Hop_Super").
    /// Only prefab GUIDs seen in the user's retail logs or referenced by this client's own CardDefs are used. A card whose
    /// CardDef already has a play effect gets no extra sub-spell for the same action (no duplicate animation).
    /// History rows only: nothing here changes game state.
    /// </summary>
    public static class DuelsFx
    {
        // ---- prefabs (name:guid exactly as in the retail SUB_SPELL_START lines / client CardDefs) ------------------------
        public const string FrostLanceMissile = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_FrostLanceMissile;
        public const string FrostSpawnToHand = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_FrostSpawnToHand;
        public const string HolySpawnToHandHeroPower = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_HolySpawnToHandHeroPower;
        public const string HolyGoldSpawn = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_HolyGoldSpawn;
        public const string ShadowSpiritSpawn = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_ShadowSpiritSpawn;
        public const string EarthSpawn = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_EarthSpawn;
        public const string HandBuffNoMotes = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_HandBuffNoMotes;
        public const string SpawnToDeck = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_SpawnToDeck;
        public const string ShadowBuffImpact = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_ShadowBuffImpact;
        public const string SneakySpawnToHand = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_SneakySpawnToHand;
        public const string PoisonImpact = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_PoisonImpact;
        public const string ShadowDrain = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_ShadowDrain;
        public const string FireSpawnToHand = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_FireSpawnToHand;

        /// <summary>Hero Powers whose presentation is native (no effect needed): a draw, a Discover, a passive trigger.</summary>
        public static readonly string[] NativePresentation = { "PVPDR_DMF_Magep1", "PVPDR_DMF_DemonHunterp1", "PVPDR_DMF_Priestp1", "PVPDR_DMF_Roguep1",
            "PVPDR_DMF_Hunterp1", "PVPDR_YOP_HunterP1",
            "PVPDR_SCH_Warlockp2",     // 0.13: Dark Arts = native choice, discard and draw
            "PVPDR_YOP_ShamanP1",
            "PVPDR_RLK_Sai_HP2" };    // 0.16: Gathering Storm = native draw + the native Corpse counter    // 0.14: Stormcatcher = passive (no use, no effect); earlier: draw, Discover, passive, passive (its start-of-turn card has its own spawn effect); 0.12: Death Games = the minion's own Deathrattle trigger, Savage Instincts = passive (its card has its own spawn effect)

        public static int SubSpells, SubOptionBlocks;

        /// <summary>Runs body inside a SUB_SPELL of this prefab (source: where the effect starts; targets: META TARGET).
        /// Without history the body just runs.</summary>
        public static void SubSpell(Game g, IEntity source, string prefab, IEnumerable<IEntity> targets, Action body)
        {
            if (g == null || !g.History || source == null || string.IsNullOrEmpty(prefab)) { body(); return; }
            var ids = (targets ?? new IEntity[0]).Where(t => t != null).Select(t => t.Id).ToList();
            // Targets are listed in the SUB_SPELL row itself (TargetCount > 0, as the retail drain missile does) AND in a
            // META TARGET row: a missile spell with no listed target can fly to a non-entity object (a board pet).
            g.PowerHistory.Add(new PowerHistorySubSpellStart { Source = source.Id, SpellPrefabGuid = prefab, Targets = new List<int>(ids) });
            if (ids.Count > 0) g.PowerHistory.Add(new PowerHistoryMetaData { Type = MetaDataType.TARGET, Data = 0, Info = ids });
            SubSpells++;
            try { body(); }
            finally { g.PowerHistory.Add(new PowerHistorySubSpellEnd()); }
        }

        // ---- 0.12 (Professor Slate) -----------------------------------------------------------------------------------------
        public const string BeastPawSpawnRandom = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_BeastPawSpawnRandom;
        public const string BeastBuffRoar = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_BeastBuffRoar;
        public const string EarthSandSpawnToHand = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_EarthSandSpawnToHand;
        /// <summary>Named by Slate's Syringe's own client CardDef (m_SubSpellEffectDefs[0]).</summary>
        public const string AbsorbGreen = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_AbsorbGreen;

        // ---- 0.13 (Archwitch Willow), all from the user's retail logs ------------------------------------------------------
        public const string ShadowHandBuff = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_ShadowHandBuff;
        public const string ShadowSpawnToHand = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_ShadowSpawnToHand;
        public const string ShadowFireFloodBothSides = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_ShadowFireFloodBothSides;
        public const string FelRuneCircleSpawn = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_FelRuneCircleSpawn;

        // ---- 0.14 (Instructor Fireheart), all from the user's retail logs (retail_subspells.txt) ---------------------------
        public const string LightningSparks = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_LightningSparks;
        public const string ShadowHopSpawn = SoloStoneMods.Duels.LocalClientBindings.DuelsFx_ShadowHopSpawn;

        /// <summary>A META_DATA TARGET row (no sub-spell): the retail shape of an untargeted damage power (Steady Shot in the
        /// user's 2026-10-28 Power.log: POWER block, META TARGET [enemy hero], then the damage). The card's own CardDef play
        /// effect (Survival Training's arrow) then has its target.</summary>
        public static void MetaTarget(Game g, IEnumerable<IEntity> targets)
        {
            if (g == null || !g.History) return;
            var ids = (targets ?? new IEntity[0]).Where(t => t != null).Select(t => t.Id).ToList();
            if (ids.Count > 0) g.PowerHistory.Add(new PowerHistoryMetaData { Type = MetaDataType.TARGET, Data = 0, Info = ids });
        }

        /// <summary>Runs body inside a nested POWER block of `card` with SubOption = subOption: the client plays that card's
        /// own sub-option effect (CardDef m_SubOptionEffectDefs[subOption]).</summary>
        public static void SubOption(Game g, IPlayable card, int subOption, IEntity target, Action body)
        {
            if (g == null || !g.History || card == null) { body(); return; }
            g.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER, card.Id, "", subOption, target == null ? 0 : target.Id, 0));
            SubOptionBlocks++;
            try { body(); }
            finally { g.PowerHistory.Add(PowerHistoryBuilder.BlockEnd()); }
        }
    }
}
