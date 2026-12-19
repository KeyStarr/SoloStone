using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SoloStone.Badlands
{
    /// <summary>
    /// Hints for SoloStone's own bot (SoloStone.Plugin LocalBot.Score: fallback choice and search branch ordering).
    /// Only tasks whose source is a Badlands/Deepholm definition (or the Deepholm Forge task) are rescored; every other
    /// card keeps SoloStone's score. Duels has its own AI and is not touched.
    /// </summary>
    internal static class AiHints
    {
        internal static bool Installed;
        internal static int Rescored;

        private static readonly HashSet<string> Harmful = new HashSet<string>(StringComparer.Ordinal)
        {
            "DEEP_024", "DEEP_024t", "WW_434", "WW_906", "WW_820", "WW_352", "WW_354", "DEEP_003", "WW_410", "DEEP_009", "WW_403",
            "WW_409", "DEEP_031", "DEEP_011", "WW_378", "WW_325", "WW_377", "WW_365", "WW_348", "WW_413", "WW_380", "WW_393",
            "WW_393t", "WW_009", "DEEP_021", "DEEP_032", "WW_001t5", "WW_001t7", "WW_0700p1", "WW_0700p2", "WW_0700p3",
            "WW_0700p4", "WW_0700p5", "WW_0700p6", "WW_0700p7",
        };
        private static readonly HashSet<string> Helpful = new HashSet<string>(StringComparer.Ordinal)
        {
            "DEEP_018", "WW_810", "WW_027", "WW_823", "WW_395", "WW_395t", "WW_423", "DEEP_025", "WW_001t8", "DEEP_999t1",
        };
        private static readonly HashSet<string> ExcavatePayoff = new HashSet<string>(StringComparer.Ordinal)
        {
            "DEEP_007", "WW_356", "WW_413", "WW_432", "WW_437", "WW_349",
        };

        internal static void Install(Harmony harmony)
        {
            if (Installed) return;
            var bot = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "SoloStone.Plugin")
                .Select(a => a.GetType("LocalBot", false)).FirstOrDefault(t => t != null);
            if (bot == null) return;
            var score = bot.GetMethod("Score", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(PlayerTask) }, null);
            if (score == null) return;
            harmony.Patch(score, postfix: new HarmonyMethod(typeof(AiHints), "Score"));
            Installed = true;
        }

        internal static void Score(PlayerTask task, ref double __result)
        {
            var x = Expansion.Active;
            if (x == null || task == null) return;
            try
            {
                if (task is ForgeTask) { __result = 26; Rescored++; return; }
                var bot = task.Controller;
                string id = task.PlayerTaskType == PlayerTaskType.HERO_POWER && bot != null && bot.Hero.HeroPower != null
                    ? bot.Hero.HeroPower.Card.Id : task.Source != null ? task.Source.Card.Id : null;
                if (id == null || !x.Owns(id)) return;
                if (task.PlayerTaskType != PlayerTaskType.PLAY_CARD && task.PlayerTaskType != PlayerTaskType.HERO_POWER) return;
                double adjust = 0;
                var target = task.Target;
                if (target != null)
                {
                    bool enemy = target.Controller != bot;
                    if (Harmful.Contains(id) && !enemy) adjust -= 600;
                    if (Helpful.Contains(id) && enemy) adjust -= 600;
                    if (Harmful.Contains(id) && enemy) adjust += target is Hero ? 4 : 8 + Math.Min(target.Health, 6);
                }
                var source = task.Source;
                if (source != null && source.Card[Quickdraw.Keyword] != 0 && Quickdraw.Active(source)) adjust += 14;
                if (ExcavatePayoff.Contains(id)) adjust += Excavate.Twice(bot) ? 18 : -6;
                if (id == "WW_0700")
                    adjust += Highlander.StartedWithoutDuplicates(bot) ? 10 + 8 * bot.Opponent.BoardZone.Count : 0;
                if (id == "WW_331t") adjust -= 30; // Snake Oil deals 0: trade it instead
                if (adjust != 0) { __result += adjust; Rescored++; }
            }
            catch { }
        }
    }
}
