using System;
using System.Collections.Generic;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// 0.20: Quel'Delar, the two-part Active Treasure (Active Pool 1: Blade of Quel'Delar PVPDR_SCH_Active24, Hilt of
    /// Quel'Delar LOOTA_842b). As in the Dungeon Run it comes from: when the run holds both parts, they are forged into
    /// Quel'Delar (PVPDR_SCH_Active25: "Start of Game: Draw This. After your hero attacks, deal 4 damage to all enemies.") -
    /// one Blade and one Hilt leave the run's treasures and one Quel'Delar takes their place. Applied when the second part
    /// is chosen (and idempotent: a saved run that already holds Quel'Delar is not changed again, so loading never adds a copy).
    /// </summary>
    public static class QuelDelar
    {
        public const string Blade = "PVPDR_SCH_Active24", Hilt = "LOOTA_842b", Sword = "PVPDR_SCH_Active25";

        /// <summary>Forges Blade + Hilt in the run's Active Treasures. Returns true when it forged one.</summary>
        public static bool Assemble(List<string> activeTreasures)
        {
            if (activeTreasures == null) return false;
            int b = activeTreasures.IndexOf(Blade), h = activeTreasures.IndexOf(Hilt);
            if (b < 0 || h < 0) return false;
            int at = Math.Min(b, h);
            activeTreasures.RemoveAt(Math.Max(b, h));
            activeTreasures.RemoveAt(at);
            activeTreasures.Insert(at, Sword);
            return true;
        }
    }
}
