using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// 0.35.1: the Duels hero the client's dungeon-crawl screens must use.
    ///
    /// ROOT CAUSE of "Reno shows Mozaki" (client 37.0, Assembly-CSharp): AdventureDungeonCrawlDisplay.InitializeFromGameSaveData sets
    /// IDungeonCrawlData.SelectedHeroCardDbId from the saved HERO only when the adventure saves heroes by id (m_saveHeroDataUsingHeroId);
    /// for Duels it falls back to the saved CLASS (subkey 239) and AdventureUtils.GetHeroCardIdFromClassForDungeonCrawl, which returns
    /// the FIRST guest hero of that class. PlayerHeroData.UpdateHeroDataFromClass (portrait) uses the same function. Every hero before
    /// Reno was the only playable Duels hero of its class, so the class lookup happened to be right; Reno (Mage) shares Mage with Mozaki,
    /// who comes first: the play mat showed Mozaki's portrait and Hero Powers. Clicking one was then rejected by the run ("not offered"
    /// to a Reno run) and swallowed, so every click did nothing - the "input lock".
    ///
    /// Fix: while the run has a hero, the class lookup returns that hero when its class set contains the requested class.
    /// </summary>
    public static class HeroSelection
    {
        /// <summary>The hero card id the client's class lookup should return, or null to keep the client's own answer.
        /// classes: the run hero's deck classes (engine CardClass names); className: the class the client asks for.</summary>
        public static string HeroForClass(string runHeroCardId, IList<string> classes, string className)
        {
            if (string.IsNullOrEmpty(runHeroCardId) || classes == null || string.IsNullOrEmpty(className)) return null;
            return classes.Any(c => string.Equals(c, className, StringComparison.OrdinalIgnoreCase)) ? runHeroCardId : null;
        }

        /// <summary>True when a Hero Power list (card ids) the client built holds none of the run hero's powers: the screen would
        /// show another hero's options, which the run must refuse.</summary>
        public static bool WrongHeroPowers(IEnumerable<string> shown, IEnumerable<string> heroPowers)
        {
            var mine = new HashSet<string>(heroPowers ?? new string[0], StringComparer.Ordinal);
            var list = (shown ?? new string[0]).Where(x => x != null).ToList();
            return mine.Count > 0 && !list.Any(mine.Contains);
        }
    }
}
