// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.src.Loader;

namespace SabberStoneCore.CardSets.Client.Adventures.RumbleRun
{
    internal static partial class RumbleRunCardScripts
    {
        private static readonly HashSet<string> PassiveUpgrades = new HashSet<string>(StringComparer.Ordinal)
        {
            "TRLA_801", "TRLA_802", "TRLA_803", "TRLA_804", "TRLA_805",
            "TRLA_806", "TRLA_807", "TRLA_808", "TRLA_809",
        };

        private static readonly HashSet<string> DrawAtStartOfGame = new HashSet<string>(StringComparer.Ordinal)
        {
            "TRLA_121", // Water Spirit (Druid)
            "TRLA_135", // Fan of Flames (Mage)
            "TRLA_139", // Parading Marshal (Paladin)
            "TRLA_148", // Weaponized Zombie (Priest)
            "TRLA_156", // Deepsea Diver (Shaman)
            "TRLA_164", // Shadowmaw Panther (Hunter)
            "TRLA_172", // Rallying Quilboar (Warrior)
            "TRLA_180", // Leering Bat (Warlock)
            "TRLA_188", // Pesky Rascal (Rogue)
        };

        private static readonly (string Shrine, string Dormant)[] ShrinePairs =
        {
            ("TRLA_104", "TRLA_104t"), ("TRLA_105", "TRLA_105t"), ("TRLA_106", "TRLA_106t"),
            ("TRLA_107", "TRLA_107t"), ("TRLA_108", "TRLA_108t"), ("TRLA_109", "TRLA_109t"),
            ("TRLA_110", "TRLA_110t"), ("TRLA_112", "TRLA_112t"), ("TRLA_113", "TRLA_113t"),
            ("TRLA_114", "TRLA_114t"), ("TRLA_115", "TRLA_115t"), ("TRLA_116", "TRLA_116t"),
            ("TRLA_128", "TRLA_128t"), ("TRLA_129", "TRLA_129t"), ("TRLA_137", "TRLA_137t"),
            ("TRLA_138", "TRLA_138t"), ("TRLA_146", "TRLA_146t"), ("TRLA_147", "TRLA_147t"),
            ("TRLA_154", "TRLA_154t"), ("TRLA_155", "TRLA_155t"), ("TRLA_162", "TRLA_162t"),
            ("TRLA_163", "TRLA_163t"), ("TRLA_170", "TRLA_170t"), ("TRLA_171", "TRLA_171t"),
            ("TRLA_178", "TRLA_178t"), ("TRLA_179", "TRLA_179t"), ("TRLA_186", "TRLA_186t"),
            ("TRLA_187", "TRLA_187t"),
        };

        // All Shrines except Bottled Terror (TRLA_106) reserve trigger slot 0 for the dormant-transition
        // spell (which hides the live actor and disables its collider). Gameplay triggers must use slot 1.
        private static readonly HashSet<string> SlotOneTriggerShrines = new HashSet<string>(StringComparer.Ordinal)
        {
            "TRLA_104", "TRLA_105", "TRLA_107", "TRLA_108", "TRLA_109", "TRLA_110",
            "TRLA_112", "TRLA_113", "TRLA_114", "TRLA_115", "TRLA_116", "TRLA_128",
            "TRLA_129", "TRLA_137", "TRLA_138", "TRLA_146", "TRLA_147", "TRLA_154",
            "TRLA_155", "TRLA_162", "TRLA_163", "TRLA_170", "TRLA_171", "TRLA_178",
            "TRLA_179", "TRLA_186", "TRLA_187",
        };

        internal static void Apply(Action<string, Action<Card>> register)
        {
            ShrineRules.RegisterShrinePairs(ShrinePairs);
            ShrineRules.RegisterDormantEffectIndex("TRLA_106", 1);
            ShrineRules.RegisterUpgradeAttachments(new[]
            {
                ("TRLA_801e2", "TRLA_801e"),  // Sacred Ritual -> Your spells cost (1) less.
                ("TRLA_802e2", "TRLA_802e"),  // Favor of the Gods -> Adjacent minions have Taunt.
                ("TRLA_803e2", "TRLA_803e"),  // Fortified Spirit -> At the start of each turn, restore to full Health.
                ("TRLA_806e",  "TRLA_806e2"), // Wrath of the Loas -> Deathrattle: Destroy all enemy Shrines.
                ("TRLA_807e",  "TRLA_807e2"), // Boon Reaper -> Deathrattle: Draw cards until your hand is full.
                ("TRLA_808e",  "TRLA_808e2"), // Roaring Edifice -> Deathrattle: Cards in your hand cost (2) less.
                ("TRLA_809e",  "TRLA_809e2"), // Windfall Blessing -> Deathrattle: Give all minions in your deck +1/+1.
            });
            ShrineRules.RegisterFastReviveEnchant("TRLA_805e");
            ShrineRules.RegisterEnemyHealConversionEnchant("TRLA_147e");
            ShrineRules.RegisterDoubleArmorCard("TRLA_175");
            ShrineRules.RegisterTripleBattlecryCard("TRLA_154");

            var definitions = new Dictionary<string, CardDef>(StringComparer.Ordinal);
            AddHeroes(definitions);
            AddShrinesA(definitions);
            AddShrinesB(definitions);
            AddTeammatesA(definitions);
            AddTeammatesB(definitions);
            AddUpgrades(definitions);

            foreach (var entry in definitions)
            {
                register(entry.Key, card =>
                {
                    AdventureEffects.Configure(card, entry.Value);
                    if (SlotOneTriggerShrines.Contains(card.Id))
                        Power.RegisterTriggerEffectIndex(card.AssetId, 1);
                    if (card.Type == CardType.HERO_POWER)
                        AdventureHeroPowers.Configure(card);
                    if (PassiveUpgrades.Contains(card.Id))
                    {
                        StartOfGameRules.DeclareLoadoutPower(card, priority: 0);
                        StartOfGameRules.ExcludeFromOpening(card);
                    }
                    if (DrawAtStartOfGame.Contains(card.Id))
                    {
                        // Wiki rule: "Cards that add themselves to your starting hand do so after the mulligan."
                        StartOfGameRules.Declare(card, source =>
                        {
                            if (source.Zone == source.Controller.DeckZone)
                                Generic.Draw(source.Controller, source);
                        }, neverOpening: true);
                    }
                });
            }
        }

        static partial void AddHeroes(IDictionary<string, CardDef> cards);
        static partial void AddShrinesA(IDictionary<string, CardDef> cards);
        static partial void AddShrinesB(IDictionary<string, CardDef> cards);
        static partial void AddTeammatesA(IDictionary<string, CardDef> cards);
        static partial void AddTeammatesB(IDictionary<string, CardDef> cards);
        static partial void AddUpgrades(IDictionary<string, CardDef> cards);
    }
}
