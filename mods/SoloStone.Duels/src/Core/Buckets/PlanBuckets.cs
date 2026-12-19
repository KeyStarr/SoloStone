using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Buckets
{
    /// <summary>
    /// 0.35.1: committed narrow packages keep getting support (generalises the Leyline Mage report: Leyline cards "rarely or never"
    /// came, because Buckets 2.2 had no Leyline mechanic at all; with it, Leylines join DeckReport like every other package).
    /// A narrow package is a Package mechanic whose payoffs need enablers, or one with few cards in the run's legal pool (Leyline,
    /// Excavate, Herald, Imbue, Plague, Food Chain, Rewind, Magnetic ...). The deck is COMMITTED to it when the DeckReport counts it
    /// among the deck's main mechanics with at least two enablers, or with an enabler and a payoff. A screen that has no bucket with two
    /// or more cards of such a package gets the best candidate that has, if one passes the quality floor, in place of the weakest
    /// bucket after the first; nothing is forced when the legal pool has none (the guarantee never lowers the floor).
    /// </summary>
    public sealed partial class HybridBucketGenerator
    {
        public static int NarrowPoolCards = 30;
        public string LastPlanGuarantee = "";

        private List<Mechanic> CommittedPackages(Ctx x, DeckReport rep, Prepared p)
        {
            var result = new List<Mechanic>();
            foreach (var id in rep.Main)
            {
                var m = Mechanics.Get(id);
                if (m == null || !m.Package) continue;
                int inPool = p.Cards.Count(d => (d.K.All & m.Mask) != 0);
                bool narrow = m.PayoffNeedsEnabler || inPool <= NarrowPoolCards;
                if (!narrow || inPool < 2) continue;
                int en = rep.Enablers[m.Bit], pay = rep.Payoffs[m.Bit];
                if (en >= 2 || (en >= 1 && pay >= 1)) result.Add(m);
            }
            return result;
        }

        private static int Touching(Package b, Mechanic m, Func<string, CardMechanics> mech)
        {
            return b.Cards.Count(c => (mech(c.Id).All & m.Mask) != 0);
        }

        private void EnsurePlan(Ctx x, DeckReport rep, Prepared p, List<Package> all, List<Package> chosen)
        {
            LastPlanGuarantee = "";
            if (chosen.Count < 2) return;
            foreach (var m in CommittedPackages(x, rep, p))
            {
                if (chosen.Any(b => Touching(b, m, MechanicsOf) >= 2)) continue;
                var weakest = chosen.Skip(1).Where(b => !b.Parts.ContainsKey("plan")).OrderBy(b => b.Score).FirstOrDefault();
                if (weakest == null) return;
                var rest = chosen.Where(b => b != weakest).ToList();
                var best = all.Where(b => Touching(b, m, MechanicsOf) >= 2 && b.Score >= S22.MinQuality && !rest.Contains(b)
                        && !b.Cards.Any(c => rest.Any(q => q.Cards.Contains(c))) && !(b.Archetype != null && rest.Any(q => q.Archetype == b.Archetype)))
                    .OrderByDescending(b => b.Score).FirstOrDefault();
                if (best == null) { LastPlanGuarantee += m.Id + ": no candidate above the floor; "; continue; }
                int at = chosen.IndexOf(weakest);
                foreach (var c in weakest.Cards) x.Used.Remove(c.Id);
                best.Parts["plan"] = 1; best.Parts["choice"] = at; best.Role = best.Kind;
                chosen[at] = best;
                foreach (var c in best.Cards) x.Used.Add(c.Id);
                LastPlanGuarantee += m.Id + ": guaranteed; ";
                return;   // one guaranteed plan bucket per screen; the others stay free
            }
        }
    }
}
