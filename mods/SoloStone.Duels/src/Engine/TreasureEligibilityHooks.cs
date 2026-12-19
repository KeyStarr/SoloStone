using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Engine
{
    /// <summary>
    /// 0.26: the engine side of TreasureEligibility - mechanics of Hero Powers and treasures (EnginePool.MechanicsOf), the size of a
    /// self-starter's generation pool for the run's classes, and Hero Power / class capabilities (Imbue: the class has an engine
    /// Imbue Blessing, ImbueRules.Blessing).
    /// </summary>
    public static class TreasureEligibilityHooks
    {
        public static void Install(CardPool pool)
        {
            TreasureEligibility.MechanicsOfId = id => EnginePool.MechanicsOfId(id);
            TreasureEligibility.SelfPoolSize = (key, classes) => PoolSize(pool, key, classes);
            TreasureEligibility.HeroPowerSupports = (capability, run) => Supports(capability, run);
            // 0.31: cards outside the pool (treasures, Fabled companions) for the deck conditions, from the engine card itself
            var known = new Dictionary<string, PoolCard>(StringComparer.Ordinal);
            DeckConditions.CardInfo = id =>
            {
                lock (known)
                {
                    PoolCard c;
                    if (known.TryGetValue(id, out c)) return c;
                    var e = EngineCards.Get(id);
                    c = e == null ? null : EnginePool.Describe(e, false);
                    known[id] = c;
                    return c;
                }
            };
            EngineBuildProfiles.Install();   // 0.30: engine reading of Hero Powers / treasures for build-aware virtual opponents
            SoloStoneMods.Duels.Core.Opponents.BuildSynergy.CardName = id => { var c = EngineCards.Get(id); return c == null ? null : c.Name; };
        }

        /// <summary>Cards a self-starter can generate for these classes (Duels-eligible, class or neutral as the pool says).</summary>
        public static int PoolSize(CardPool pool, string key, IList<string> classes)
        {
            var eligible = pool.Eligible(classes ?? new string[0]);
            switch (key)
            {
                case "colossal": return eligible.Count(c => c.Mechanics.Contains("colossal") && c.Class != "NEUTRAL");
                case "location": return eligible.Count(c => c.Type == "LOCATION" && c.Class != "NEUTRAL");
                case "secret": return eligible.Count(c => c.Mechanics.Contains("secret"));
                case "legendary_weapon": return pool.All.Count(c => c.Collectible && c.Implemented && c.IsLegendary && c.Type == "WEAPON");
                case "legendary_minion": return eligible.Count(c => c.IsLegendary && c.Type == "MINION");
                case "darkgift_minion": return eligible.Count(c => c.Type == "MINION");
                case "assemble": return pool.All.Count(c => c.Collectible && c.Implemented && c.Mechanics.Contains("assemble"));
                case "map": return MapCards(pool).Count;
                case "fabled_any": return SoloStoneMods.Duels.Content.CustomActiveTreasures.FabledLegendaries().Count;
                case "rulebreaker":
                {
                    int n = 0;
                    foreach (var cls in classes ?? new string[0]) { CardClass cc; if (Enum.TryParse(cls, out cc)) n = Math.Max(n, SoloStoneMods.Duels.Content.CustomActiveTreasures.Rulebreakers(cc).Count); }
                    return n;
                }
                case "oldgod": return SoloStoneMods.Duels.Content.CustomActiveTreasures.OldGods.Count(id => { var c = SabberStoneCore.Model.Cards.FromId(id); return c != null && c.Implemented; });
                case "dragon_le5": return pool.All.Count(c => c.Collectible && c.Implemented && c.Type == "MINION" && c.Cost <= 5 && (c.Races.Contains("DRAGON") || c.Races.Contains("ALL")));
                default: return 0;
            }
        }

        /// <summary>0.26.1 Heart of the Lost City: the Lost City of Un'Goro cards whose NAME is a Map (Crypt, Cultist, Hive,
        /// Mountain, Odd, Submerged Map) - Map is part of the card name, not a keyword.</summary>
        public static List<string> MapCards(CardPool pool)
        {
            return pool.All.Where(c => c.Collectible && c.Implemented && c.Set == "THE_LOST_CITY" && (c.Name ?? "").EndsWith(" Map", StringComparison.Ordinal))
                .Select(c => c.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
        }

        public static bool Supports(string capability, DuelsRunState run)
        {
            switch (capability)
            {
                case "imbue":
                    foreach (var cls in run.HeroClasses)
                    {
                        CardClass cc;
                        if (Enum.TryParse(cls, out cc) && ImbueRules.Blessing(cc) != null) return true;
                    }
                    return false;
                case "herald":   // 0.28 Herald's Warhorn: the class has a Herald Soldier
                    foreach (var cls in run.HeroClasses)
                    {
                        CardClass cc;
                        if (Enum.TryParse(cls, out cc) && SabberStoneCore.Actions.HeraldRules.Soldier(cc) != null) return true;
                    }
                    return false;
                default: return false;
            }
        }
    }
}
