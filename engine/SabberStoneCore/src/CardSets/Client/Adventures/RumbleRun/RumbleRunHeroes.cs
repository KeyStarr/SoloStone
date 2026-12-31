// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Generic;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks.SimpleTasks;

namespace SabberStoneCore.CardSets.Client.Adventures.RumbleRun
{
    internal static partial class RumbleRunCardScripts
    {
        static partial void AddHeroes(IDictionary<string, CardDef> cards)
        {
            // 9 Opposing Troll Champions (TRLA_200h - TRLA_208h)
            foreach (var id in new[]
            {
                "TRLA_200h", // War Master Voone (Warrior)
                "TRLA_201h", // Zentimo (Shaman)
                "TRLA_202h", // Captain Hooktusk (Rogue)
                "TRLA_203h", // High Priest Thekal (Paladin)
                "TRLA_204h", // Zul'jin (Hunter)
                "TRLA_205h", // Wardruid Loti (Druid)
                "TRLA_206h", // High Priestess Jeklik (Warlock)
                "TRLA_207h", // Hex Lord Malacrass (Mage)
                "TRLA_208h", // Princess Talanji (Priest)
            })
                cards.Add(id, AdventureEffects.EngineOnly);

            // 10 Rikkar Player Heroes (Neutral default + 9 class variants)
            foreach (var id in new[]
            {
                "TRLA_209h",
                "TRLA_209h_Druid",
                "TRLA_209h_Hunter",
                "TRLA_209h_Mage",
                "TRLA_209h_Paladin",
                "TRLA_209h_Priest",
                "TRLA_209h_Rogue",
                "TRLA_209h_Shaman",
                "TRLA_209h_Warlock",
                "TRLA_209h_Warrior",
            })
                cards.Add(id, AdventureEffects.EngineOnly);

            // [TRLA_065p] Steady Throw (Zul'jin boss Hero Power): Deal 2 damage to the enemy hero.
            // (With Steamwheedle Sniper / Dwarven Sharpshooter active, allows targeting minions as Steady Shot does.)
            cards.Add("TRLA_065p", new CardDef(new Power
            {
                PowerTask = new DamageTask(2, EntityType.OP_HERO)
            }));

            // [TRLA_107] Tribal Shrine (0/1 Taunt neutral fallback Shrine) + Dormant token
            cards.Add("TRLA_107", AdventureEffects.EngineOnly);
            cards.Add("TRLA_107t", AdventureEffects.EngineOnly);

            // Register all 27 Dormant Shrine tokens as plain untouchable tokens (countdown & revival handled by ShrineRules).
            foreach (var dormantId in ShrineRules.DormantToShrine.Keys)
                if (!cards.ContainsKey(dormantId))
                    cards.Add(dormantId, AdventureEffects.EngineOnly);
        }
    }
}
