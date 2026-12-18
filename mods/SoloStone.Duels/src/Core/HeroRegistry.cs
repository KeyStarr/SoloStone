using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>One Duels hero as the plugin sees it: client data + what is scripted and verified.</summary>
    public sealed class HeroInfo
    {
        public string HeroCardId;          // PVPDR_Hero_* (also the client portrait: the hero card's own art)
        public string Name;
        public int GuestHeroId;            // client GUEST_HERO row (hero picker portrait, name, class)
        public List<string> Classes = new List<string>();
        public List<string> Powers = new List<string>();
        public List<string> Treasures = new List<string>();
        public int PowersPlayable, TreasuresPlayable;
        public bool HeroScripted;
        /// <summary>Offered in the hero picker: hero scripted and tested, at least one playable power and treasure.</summary>
        public bool Playable;
        /// <summary>The AI may get this hero as an opponent (same rule as Playable: OpponentGenerator).</summary>
        public bool AiSupport;
    }

    /// <summary>
    /// The hero roster in one place (0.7). Everything comes from two sources, so adding a hero needs no UI or match code:
    ///  - client data (data\duels-catalog.json, exported from the client DBF): hero card, name, guest-hero id, the
    ///    final-season Hero Powers and Signature Treasures, and the class (hero card's CLASS tag / multi-class);
    ///  - content (src\Content\*Content.cs registered in ContentRegistry, verified by the headless suite into
    ///    data\duels-content-status.tsv): which of those cards are scripted and passed their test.
    /// The hero picker, Hero Power and Signature Treasure screens, deck rules (class), match setup, opponents and rewards
    /// all read these; nothing names a hero. See docs\11-adding-a-hero.md.
    /// </summary>
    public static class HeroRegistry
    {
        public static List<HeroInfo> Build(DuelsCatalog catalog, IDuelsContent content, Func<string, IList<string>> heroClasses)
        {
            var list = new List<HeroInfo>();
            foreach (var h in catalog.Heroes)
            {
                var info = new HeroInfo
                {
                    HeroCardId = h.HeroCardId, Name = h.Name, GuestHeroId = h.GuestHeroId,
                    Classes = new List<string>(heroClasses(h.HeroCardId)),
                    Powers = new List<string>(h.Powers), Treasures = new List<string>(h.Treasures),
                    PowersPlayable = h.Powers.Count(content.IsPlayable), TreasuresPlayable = h.Treasures.Count(content.IsPlayable),
                    HeroScripted = content.IsPlayable(h.HeroCardId)
                };
                info.Playable = info.HeroScripted && info.PowersPlayable > 0 && info.TreasuresPlayable > 0;
                info.AiSupport = info.Playable;
                list.Add(info);
            }
            return list;
        }

        public static string Tsv(IEnumerable<HeroInfo> heroes)
        {
            var lines = new List<string> { "heroCardId\tname\tguestHeroId\tclasses\tpowers_playable\ttreasures_playable\tplayable\tai\tpowers\ttreasures" };
            foreach (var h in heroes.OrderByDescending(x => x.Playable).ThenBy(x => x.Name, StringComparer.Ordinal))
                lines.Add(h.HeroCardId + "\t" + h.Name + "\t" + h.GuestHeroId + "\t" + string.Join("/", h.Classes.ToArray()) + "\t"
                    + h.PowersPlayable + "/" + h.Powers.Count + "\t" + h.TreasuresPlayable + "/" + h.Treasures.Count + "\t"
                    + (h.Playable ? "yes" : "no") + "\t" + (h.AiSupport ? "yes" : "no") + "\t" + string.Join(",", h.Powers.ToArray()) + "\t" + string.Join(",", h.Treasures.ToArray()));
            return string.Join("\n", lines.ToArray()) + "\n";
        }
    }
}
