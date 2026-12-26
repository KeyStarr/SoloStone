using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    /// <summary>
    /// 0.35: "your class" for Duels treasures in a match. A dual-class Duels hero (Reno Jackson: Mage + Rogue) owns BOTH classes as
    /// one set (client MULTIPLE_CLASSES, the same set the deck builder and buckets use); every other hero has its engine class.
    /// The engine's own cards keep the engine's HeroClass (Reno = Mage), e.g. Excavate's class treasure and Imbue's default.
    /// </summary>
    public static class DuelsClasses
    {
        private static readonly CardClass[] Reno = { CardClass.MAGE, CardClass.ROGUE };

        public static IList<CardClass> Of(Controller c)
        {
            if (c == null) return new CardClass[0];
            return RenoImbue.IsReno(c) ? Reno : new[] { c.HeroClass };
        }

        public static bool Has(Controller c, CardClass cls) { return cls != CardClass.NEUTRAL && Of(c).Contains(cls); }

        /// <summary>One of the controller's classes at random (engine tasks that take a single class, e.g. DiscoverTask).</summary>
        public static CardClass Pick(SabberStoneCore.Model.Game g, Controller c)
        {
            var all = Of(c);
            return all.Count == 0 ? CardClass.NEUTRAL : all.Count == 1 ? all[0] : all[SoloStoneMods.Duels.Content.TaskRunner.Next(g, all.Count)];
        }
    }
}
