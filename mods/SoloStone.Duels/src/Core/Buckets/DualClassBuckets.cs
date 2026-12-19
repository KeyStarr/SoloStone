using System;
using System.Collections.Generic;
using System.Linq;

namespace SoloStoneMods.Duels.Core.Buckets
{
    /// <summary>
    /// 0.35: dual-class buckets for a hero with two classes (Reno Jackson: Mage + Rogue). The run's classes are ONE eligible set (the
    /// legality, runes, deck conditions, Highlander protection, exclusions, Fabled/Empty rules and weighted randomness are the ordinary
    /// Buckets 2.2 ones - every candidate below goes through the same Gate and Score22). On top, six cross-class templates build buckets
    /// with at least one card of EACH class that share the template's mechanic:
    ///   Rainbow Spell (rainbow_spells), Excavate Expedition (excavate), Secret Tempo (secret), Imbue Development (imbue),
    ///   Combo Control (Combo keyword + cheap spells/removal), Mech Synergy (mech).
    /// A mixed bucket is kept only when its three cards are useful together (average pair synergy >= MinInner) and it passes the quality
    /// floor; it scores the cross-class pair synergy (Parts["crossClass"]). A normal screen of a dual-class run shows at least one mixed
    /// bucket WHEN such a candidate exists (it replaces the weakest non-first bucket); otherwise nothing is forced.
    /// </summary>
    public sealed partial class HybridBucketGenerator
    {
        public static double DualMinInner = 0.20, DualCrossWeight = 0.08;
        public static int DualAttemptsPerTemplate = 6;
        /// <summary>Diagnostics of the last screen: mixed candidates built, and whether the screen got one by the guarantee.</summary>
        public int LastMixedCandidates; public bool LastMixedForced;

        private sealed class DualTemplate { public string Name, Mechanic, Label; public Func<Delta, bool> Fits; }

        private static List<DualTemplate> dualTemplates;
        private static List<DualTemplate> DualTemplates()
        {
            if (dualTemplates != null) return dualTemplates;
            Func<string, Func<Delta, bool>> mech = id => { var m = Mechanics.Get(id); ulong k = m == null ? 0 : m.Mask; return d => (d.K.All & k) != 0; };
            ulong removal = Mechanics.Mask("removal") | Mechanics.Mask("control");
            dualTemplates = new List<DualTemplate>
            {
                new DualTemplate { Name = "Rainbow Spell", Mechanic = "rainbow_spells", Label = "PVPDR_Duels_Buckets_MSpells", Fits = mech("rainbow_spells") },
                new DualTemplate { Name = "Excavate Expedition", Mechanic = "excavate", Label = "PVPDR_Duels_Buckets_NCute", Fits = mech("excavate") },
                new DualTemplate { Name = "Secret Tempo", Mechanic = "secret", Label = "PVPDR_Duels_Buckets_MSecret", Fits = mech("secret") },
                new DualTemplate { Name = "Imbue Development", Mechanic = "imbue", Label = "PVPDR_Duels_Buckets_NCute", Fits = mech("imbue") },
                new DualTemplate { Name = "Combo Control", Mechanic = "combo", Label = "PVPDR_Duels_Buckets_RCombo",
                    Fits = d => d.M.Card.Keywords.Contains("COMBO") || (d.M.Card.Type == "SPELL" && d.M.Card.Cost <= 2 && (d.K.All & removal) != 0) },
                new DualTemplate { Name = "Mech Synergy", Mechanic = "mech", Label = "PVPDR_BucketList_Mechs", Fits = mech("mech") },
            };
            return dualTemplates;
        }

        private static List<string> HeroClassesOf(RunState run) { return run.HeroClasses.Where(c => c != "NEUTRAL").Distinct().ToList(); }

        /// <summary>True for a run whose hero has two or more classes.</summary>
        public static bool IsDualClass(RunState run) { return run != null && HeroClassesOf(run).Count >= 2; }

        /// <summary>A bucket with cards of two or more of the run's classes.</summary>
        public static bool IsMixed(RunState run, Package b)
        {
            if (run == null || b == null) return false;
            var classes = HeroClassesOf(run);
            return b.Cards.Select(m => m.Card.Class).Where(classes.Contains).Distinct().Count() >= 2;
        }

        private void DualCandidates(Ctx x, DeckReport rep, Prepared p, Action<Package> add)
        {
            LastMixedCandidates = 0;
            var classes = HeroClassesOf(x.Run);
            if (classes.Count < 2) return;
            foreach (var t in DualTemplates())
            {
                // the template needs cards of its mechanic in at least two classes of the run
                var byClass = classes.Where(cls => p.Cards.Any(d => !x.Absent[d.Index] && d.M.Card.Class == cls && t.Fits(d))).ToList();
                if (byClass.Count < 2) continue;
                for (int attempt = 0; attempt < DualAttemptsPerTemplate; attempt++)
                {
                    var order = byClass.OrderBy(k => x.Rng.NextDouble()).Take(2).ToList();
                    var c = new List<Delta>(3);
                    var first = Draw(x, p, rep, c, d => d.M.Card.Class == order[0] && t.Fits(d), 0.24); if (first == null) break; c.Add(first);
                    var second = Draw(x, p, rep, c, d => d.M.Card.Class == order[1] && t.Fits(d), 0.24); if (second == null) break; c.Add(second);
                    var third = Draw(x, p, rep, c, d => t.Fits(d) || Pair22(p, rep, x.Specific, c[0], d) + Pair22(p, rep, x.Specific, c[1], d) >= 2 * DualMinInner, 0.26);
                    if (third == null) continue;
                    c.Add(third);
                    if (Gate(x, rep, c) != null) { LastGated++; continue; }
                    double inner = (Pair22(p, rep, x.Specific, c[0], c[1]) + Pair22(p, rep, x.Specific, c[0], c[2]) + Pair22(p, rep, x.Specific, c[1], c[2])) / 3.0;
                    if (inner < DualMinInner) continue;   // never a weak split: the three cards must work together
                    var cross = new List<double>();
                    for (int i = 0; i < 3; i++) for (int j = i + 1; j < 3; j++)
                        if (c[i].M.Card.Class != c[j].M.Card.Class && classes.Contains(c[i].M.Card.Class) && classes.Contains(c[j].M.Card.Class)) cross.Add(Pair22(p, rep, x.Specific, c[i], c[j]));
                    var b = new Package { Kind = Bridge, Category = CategoryOf(Bridge), Template = "22:dual:" + t.Mechanic, Archetype = "~dual:" + t.Mechanic, Title = t.Name, Label = t.Label };
                    foreach (var d in c) b.Cards.Add(d.M);
                    b.SlotRoles.Add("class:" + order[0] + ":" + t.Mechanic); b.SlotRoles.Add("class:" + order[1] + ":" + t.Mechanic); b.SlotRoles.Add("flex");
                    Score22(x, rep, p, b, c);
                    double crossSyn = cross.Count == 0 ? 0 : cross.Average();
                    b.Parts["crossClass"] = crossSyn;
                    b.Parts["mixed"] = 1;
                    b.Score += DualCrossWeight * Math.Max(0, crossSyn);
                    LastMixedCandidates++;
                    add(b);
                    break;
                }
            }
        }

        /// <summary>The guarantee: a dual-class screen without a mixed bucket gets the best mixed candidate that passes the quality floor
        /// and shares no card with the other buckets, in place of the weakest bucket after the first (never the plan bucket).</summary>
        private void EnsureMixed(Ctx x, List<Package> all, List<Package> chosen)
        {
            LastMixedForced = false;
            if (!IsDualClass(x.Run) || chosen.Count < 2 || chosen.Any(b => IsMixed(x.Run, b))) return;
            var weakest = chosen.Skip(1).Where(b => !b.Parts.ContainsKey("plan")).OrderBy(b => b.Score).FirstOrDefault();   // never the guaranteed plan bucket
            if (weakest == null) return;
            var rest = chosen.Where(b => b != weakest).ToList();
            var best = all.Where(b => b.Parts.ContainsKey("mixed") && b.Score >= S22.MinQuality && !rest.Contains(b)
                    && !b.Cards.Any(m => rest.Any(q => q.Cards.Contains(m))) && !(b.Archetype != null && rest.Any(q => q.Archetype == b.Archetype)))
                .OrderByDescending(b => b.Score).FirstOrDefault();
            if (best == null) return;
            int at = chosen.IndexOf(weakest);
            foreach (var m in weakest.Cards) x.Used.Remove(m.Id);
            best.Parts["rank"] = 0; best.Parts["choice"] = at; best.Role = best.Kind;
            chosen[at] = best;
            foreach (var m in best.Cards) x.Used.Add(m.Id);
            LastMixedForced = true;
        }
    }
}
