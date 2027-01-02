using System;
using SabberStoneCore.Enums;

internal static class TypedImpactRulesTests
{
    internal static void Run()
    {
        // Defrost (RLK_101 / LEG_RLK_101) and Chillfallen Baron (RLK_708): Frost mask supports LOCATION (39) too.
        foreach (string card in new[] { "RLK_101", "LEG_RLK_101", "RLK_708" })
        {
            ulong mask = TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", card);
            Check(mask == TypedImpactRules.FrostAndNecroticMask, card + " POWER must use FrostAndNecroticMask");
            Check(TypedImpactRules.SupportsCardType(mask, (int)CardType.HERO), card + " supports HERO");
            Check(TypedImpactRules.SupportsCardType(mask, (int)CardType.MINION), card + " supports MINION");
            Check(TypedImpactRules.SupportsCardType(mask, (int)CardType.SPELL), card + " supports SPELL");
            Check(TypedImpactRules.SupportsCardType(mask, (int)CardType.WEAPON), card + " supports WEAPON");
            Check(TypedImpactRules.SupportsCardType(mask, (int)CardType.HERO_POWER), card + " supports HERO_POWER");
            Check(TypedImpactRules.SupportsCardType(mask, (int)CardType.LOCATION), card + " supports LOCATION (39)");
            Check(!TypedImpactRules.SupportsCardType(mask, (int)CardType.INVALID), card + " rejects INVALID (0)");
            Check(!TypedImpactRules.SupportsCardType(mask, (int)CardType.ENCHANTMENT), card + " rejects ENCHANTMENT");
            Check(!TypedImpactRules.SupportsCardType(mask, 40), card + " rejects BG_QUEST_REWARD (40)");
        }

        // Defrost has no TRIGGER impact; Chillfallen Baron has TRIGGER slot 0.
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.TRIGGER, 0, -1, "", "RLK_101") == 0UL,
            "RLK_101 TRIGGER must stay unknown");
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.TRIGGER, 0, -1, "", "RLK_708") == TypedImpactRules.FrostAndNecroticMask,
            "RLK_708 TRIGGER slot 0 must use FrostAndNecroticMask");

        // Demon Hunter BuffImpact (Core + Wild mirrors): supports HERO/MINION/SPELL/WEAPON/HERO_POWER, NOT LOCATION (39).
        foreach (string card in new[] { "CORE_BT_035", "BT_035", "CORE_BT_491", "BT_491", "BT_175", "TOY_400t3" })
        {
            ulong mask = TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", card);
            Check(mask == TypedImpactRules.DemonHunterMask, card + " POWER must use DemonHunterMask");
            Check(TypedImpactRules.SupportsCardType(mask, (int)CardType.HERO), card + " supports HERO");
            Check(!TypedImpactRules.SupportsCardType(mask, (int)CardType.LOCATION), card + " must reject LOCATION (39)");
            Check(!TypedImpactRules.SupportsCardType(mask, (int)CardType.INVALID), card + " must reject INVALID (0)");
        }

        foreach (string card in new[] { "CORE_BT_351", "BT_351", "TOY_913t2", "DMF_222" })
        {
            ulong mask = TypedImpactRules.SupportedCardTypes((int)BlockType.TRIGGER, 0, -1, "", card);
            Check(mask == TypedImpactRules.DemonHunterMask, card + " TRIGGER slot 0 must use DemonHunterMask");
            Check(TypedImpactRules.SupportedCardTypes((int)BlockType.TRIGGER, 1, -1, "", card) == 0UL,
                card + " TRIGGER slot 1 must not match slot 0");
            Check(TypedImpactRules.SupportedCardTypes((int)BlockType.TRIGGER, -1, -1, "", card) == 0UL,
                card + " negative TRIGGER without explicit EffectCardId must not match");
            Check(TypedImpactRules.SupportedCardTypes((int)BlockType.TRIGGER, -1, -1, card, "OTHER") == TypedImpactRules.DemonHunterMask,
                card + " negative TRIGGER with explicit EffectCardId selects slot 0");
        }

        // Artanis Hero Power supports only HERO/MINION/HERO_POWER (not SPELL/WEAPON/LOCATION).
        ulong artanis = TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", "SC_754p");
        Check(artanis == TypedImpactRules.ArtanisHeroPowerMask, "SC_754p uses ArtanisHeroPowerMask");
        Check(TypedImpactRules.SupportsCardType(artanis, (int)CardType.HERO_POWER), "SC_754p supports HERO_POWER");
        Check(!TypedImpactRules.SupportsCardType(artanis, (int)CardType.SPELL), "SC_754p rejects SPELL");
        Check(!TypedImpactRules.SupportsCardType(artanis, (int)CardType.LOCATION), "SC_754p rejects LOCATION");

        // Slot routing: nonzero EffectIndex or SubOption >= 0 must not hit main Play slot 0.
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 1, -1, "", "RLK_101") == 0UL,
            "AdditionalPlay index 1 must not match main play slot");
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, 0, "", "RLK_101") == 0UL,
            "SubOption 0 must not match main play slot");

        // SubSpell GUID precedence: known GUID classifies directly; unknown subspell GUID never inherits parent card.
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", "JAIL_407",
                "ReuseFX_Frost_DeathKnight_BuffImpact_CardDraw_Super.prefab:2084d102cd356b04ca792130b749cc21")
            == TypedImpactRules.FrostAndNecroticMask, "Frost subspell GUID resolves with path prefix");
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", "TOY_822")
            == TypedImpactRules.FrostAndNecroticMask, "TOY_822 POWER must use FrostAndNecroticMask");
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", "YOG_511") == 0UL,
            "YOG_511 POWER itself is not the subspell and must stay 0");
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", "YOG_511",
                "ReuseFX_Blood_DeathKnight_BuffImpact_Weapon_Super.prefab:2b3f69ec8febd4b4392dc696e31e2942")
            == TypedImpactRules.FrostAndNecroticMask, "YOG_511 weapon-buff subspell GUID must use FrostAndNecroticMask");
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", "TOY_822",
                "ReuseFX_Necrotic_DeathKnight_IdleOnly_Super.prefab:ed0447c7d0044064d9d9f4c72cccdd67")
            == TypedImpactRules.FrostAndNecroticMask, "TOY_822 subspell GUID must use FrostAndNecroticMask");
        Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", "RLK_101", "unknown-subspell-guid") == 0UL,
            "Unknown subspell GUID must never inherit parent card classification");

        // Negative controls: Vanessa (JAIL_407), Arcane Intellect (CS2_023), Living Flame (FIR_929) stay unknown (0).
        foreach (string safe in new[] { "JAIL_407", "CS2_023", "FIR_929" })
        {
            Check(TypedImpactRules.SupportedCardTypes((int)BlockType.POWER, 0, -1, "", safe) == 0UL, safe + " POWER must stay 0");
            Check(TypedImpactRules.SupportedCardTypes((int)BlockType.TRIGGER, 0, -1, "", safe) == 0UL, safe + " TRIGGER must stay 0");
        }

        Console.WriteLine("PASS typed impact rules: masks, 64-bit LOCATION, slot routing, subspell precedence, and negative controls");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("TEST: " + message);
    }
}
