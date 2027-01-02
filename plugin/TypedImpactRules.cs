using System;
using SabberStoneCore.Enums;

// Pure impact-target support rules for client PlayMaker SpellCardTypeAction branches that have no INVALID exit
// (audited against Hearthstone 37.2.0.258741; see #989 and draw-spell-impact-evidence.md).
// Returns a 64-bit CARDTYPE bitmask (LOCATION = 39 requires ulong) for confirmed vulnerable effects,
// or 0 for unknown/spawn effects so native inference (e.g. Vanessa spawn-to-hand, SpawnToDeckSpell) stays untouched.
internal static class TypedImpactRules
{
    internal const ulong HeroOrMinionMask = (1UL << 3) | (1UL << 4);
    internal const ulong ArtanisHeroPowerMask = HeroOrMinionMask | (1UL << 10);
    // Demon Hunter BuffImpact child FSMs map Minion/Hero/Weapon/HeroPower/Spell, with NO Location event.
    internal const ulong DemonHunterMask = ArtanisHeroPowerMask | (1UL << 5) | (1UL << 7);
    // Frost / Necrotic Death Knight BuffImpact child FSMs also map Location -> Minion.
    internal const ulong FrostAndNecroticMask = DemonHunterMask | (1UL << 39);

    internal static bool SupportsCardType(ulong mask, int cardType)
    {
        if (mask == 0)
            return cardType is not (0 or 1 or 2 or 6 or 45);
        return cardType >= 0 && cardType < 64 && (mask & (1UL << cardType)) != 0;
    }

    internal static string NormalizeGuid(string prefabPath)
    {
        if (string.IsNullOrEmpty(prefabPath)) return "";
        int colon = prefabPath.LastIndexOf(':');
        string guid = colon >= 0 ? prefabPath.Substring(colon + 1) : prefabPath;
        return guid.Trim().ToLowerInvariant();
    }

    internal static ulong SupportedCardTypes(
        int blockType,
        int effectIndex,
        int subOption,
        string explicitEffectCardId,
        string sourceCardId,
        string subSpellPrefabGuid = null)
    {
        // Emitted subspell GUID takes precedence and never inherits parent card classification.
        if (subSpellPrefabGuid != null)
        {
            return NormalizeGuid(subSpellPrefabGuid) switch
            {
                "2084d102cd356b04ca792130b749cc21" => FrostAndNecroticMask,
                "826a514f97c88fd47bc3fb4b526660d2" => FrostAndNecroticMask,
                "edb60c2d98d0a3f4eb308a8c563e8fec" => FrostAndNecroticMask,
                "ed0447c7d0044064d9d9f4c72cccdd67" => FrostAndNecroticMask,
                "2b3f69ec8febd4b4392dc696e31e2942" => FrostAndNecroticMask,
                "4694fc2ee619cd54c9352938dbf84940" => DemonHunterMask,
                "7d6b21e193de5cc44a280f817f088120" => DemonHunterMask,
                "299873da0c1faae468c2a1f5b89ae46a" => DemonHunterMask,
                "7bfbb2c1c2a44a4499676dd9107c78be" => DemonHunterMask,
                "ff14b79149435c440964a225f0db0711" => ArtanisHeroPowerMask,
                "dd91fddac70379b4285f9dfdaf72a55a" => HeroOrMinionMask,
                _ => 0UL
            };
        }

        string card = string.IsNullOrEmpty(explicitEffectCardId) ? (sourceCardId ?? "") : explicitEffectCardId;
        if (string.IsNullOrEmpty(card)) return 0UL;

        if (blockType == (int)BlockType.POWER)
        {
            // PowerSpellController.GetOrCreateEffect selects m_PlayEffectDef when subOption < 0 && effectIndex <= 0.
            if (subOption >= 0 || effectIndex > 0) return 0UL;
            return card switch
            {
                "RLK_101" or "LEG_RLK_101" or "RLK_708"
                    or "CORE_EDR_002" or "GDB_475" or "YOG_513" or "TOY_822" => FrostAndNecroticMask,
                "CORE_BT_035" or "BT_035" or "CORE_BT_491" or "BT_491"
                    or "BT_142" or "BT_175" or "BT_175t" or "TOY_400t3" or "TOY_400t3t"
                    or "BT_496" or "BT_512"
                    or "BAR_891" or "BAR_891t" or "BAR_891t2" or "DMF_219"
                    or "HERO_10bp" or "HERO_10bp2" or "PVPDR_SCH_DemonHunterp1"
                    or "GDB_902" or "JAM_017" => DemonHunterMask,
                "SC_754p" => ArtanisHeroPowerMask,
                "LOOTA_BOSS_11p" or "LOOTA_BOSS_30p" => HeroOrMinionMask,
                _ => 0UL
            };
        }

        if (blockType == (int)BlockType.TRIGGER)
        {
            // TriggerSpellController.InitEffect selects slot 0 when effectIndex == 0, or when effectIndex < 0
            // with an explicit non-empty EffectCardId.
            bool slot0 = effectIndex == 0 || (effectIndex < 0 && !string.IsNullOrEmpty(explicitEffectCardId));
            if (!slot0) return 0UL;
            return card switch
            {
                "RLK_708" => FrostAndNecroticMask,
                "CORE_BT_351" or "BT_351" or "TOY_913t2" or "DMF_222" => DemonHunterMask,
                _ => 0UL
            };
        }

        return 0UL;
    }
}
