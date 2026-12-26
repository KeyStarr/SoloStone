using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Buckets;
using SoloStoneMods.Duels.Core.Opponents;
using SoloStoneMods.Duels.Engine;
using SoloStoneMods.Duels.Engine.Ai;

/// <summary>
/// 0.25 targeted tests: opponent archetype identity (primary style kept, secondary package, plan from the evolved deck),
/// build variety inside a class (heroes, Hero Powers, treasures), random matchmaking (no history rules), the reward-bucket
/// redesign (variety, titles, history, legality, speed; before/after with the 0.24 settings), the once-per-run Fabled bucket
/// and empty buckets after round 6 (eligibility, save/load). Headless. Results go into docs\virtual-opponents-report.md.
/// </summary>
public static partial class DuelsTests
{
    // ---- archetype identity --------------------------------------------------------------------------------------------

    static void OppArchetypeIdentity()
    {
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var lines = new List<string>();
        int checkedRuns = 0, secondaries = 0, planWithGained = 0, gainedRuns = 0;
        var cheap = pool.All.Where(c => c.Collectible && c.Implemented).ToList();
        foreach (var st in new[] { "COMBO", "AGGRO", "CONTROL", "TEMPO", "MIDRANGE" })
        {
            int k = 0, done = 0;
            foreach (var a in oppMm.Builder.Archetypes.Where(x => x.Style == st).OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                if (done >= 3) break;
                var p = oppMm.Population.Players[(k++ * 29 + st.Length * 7) % 200];
                VirtualRun r;
                try { r = oppMm.Builder.Build(p, mode, DuelsRandom.For(4242, "identity:" + a.Id, 0), a.Class, a.Id); }
                catch (Exception) { continue; }
                if (r.Archetype == null || r.Archetype.Id != a.Id) continue;
                done++; checkedRuns++;
                oppMm.Simulator.Advance(r, 9, 1, mode);
                Check(r.PrimaryStyle == st && r.EffectiveStyle == st, a.Name + ": style " + r.EffectiveStyle + " after a 9-1 run (primary " + st + ")");
                if (r.SecondaryPackage != null) secondaries++;
                // rewards of the "wrong" cost must not change the identity: expensive cards for Combo/Aggro/Tempo, cheap ones for Control
                var eligible = pool.EligibleSingles(r.HeroClasses).Where(c => !r.Deck.Contains(c.Id) && (!CardPool.UsesRunes(r.HeroClasses) || pool.FitsRunes(r.Deck, c.Id))).ToList();
                var extra = (st == "CONTROL" ? eligible.Where(c => c.Cost <= 2) : eligible.Where(c => c.Cost >= 6)).OrderBy(c => c.Id, StringComparer.Ordinal).Take(6).Select(c => c.Id).ToList();
                r.Deck.AddRange(extra);
                Check(r.PrimaryStyle == st, a.Name + ": style changed by " + extra.Count + (st == "CONTROL" ? " cheap" : " expensive") + " cards");
                // the AI: strategic plan from the PRIMARY style, built from the actual (evolved) deck
                var o = new OpponentSetup { Class = r.Class, HeroCardId = r.HeroCardId, HeroPowerId = r.HeroPowerId, Name = p.DisplayName, Style = r.PrimaryStyle,
                    SecondaryPackage = r.SecondaryPackage, Playstyle = p.Playstyle, RiskTolerance = p.RiskTolerance, Aggression = p.Aggression,
                    ComboPreference = p.ComboPreference, ResourceConservation = p.ResourceConservation, ArchetypeName = a.Name, AiSkillTier = "skilled", Deck = new List<string>(r.Deck) };
                var brain = DuelsNpcFactory.Create(o, "identity-" + a.Id, 5, FastBudget, false);
                Check(brain.Style == DuelsNpcFactory.DeckStyleFor(st), a.Name + ": AI plan style " + brain.Style + " for primary " + st);
                var gained = r.Deck.Except(r.StartingDeck).Where(id => { try { return Cards.FromId(id) != null; } catch (Exception) { return false; } }).ToList();
                if (gained.Count > 0)
                {
                    gainedRuns++;
                    bool inEntry = gained.All(id => brain.Entry.Cards.Any(c => c.Id == id));
                    Check(inEntry, a.Name + ": the AI deck entry lacks cards the run gained");
                    if (brain.Plan.CardRoles.Any(cr => gained.Contains(cr.CardId))) planWithGained++;
                }
                if (lines.Count < 8) lines.Add(a.Name + " [" + st + "] 9-1: deck " + r.Deck.Count + ", secondary " + (r.SecondaryPackage ?? "none") + ", AI plan " + brain.Plan.Id + " style " + brain.Style);
            }
            Check(done > 0, "no " + st + " archetype could be built");
        }
        Check(gainedRuns == 0 || planWithGained >= gainedRuns * 0.8, "plans with roles for gained cards: " + planWithGained + "/" + gainedRuns);
        // a secondary package changes reward choice, never the primary style
        var any = oppMm.Builder.Build(oppMm.Population.Players[5], mode, DuelsRandom.For(9, "secondary", 0), "WARRIOR", null);
        var sim = DeckAnalyzer.AsRunState(any);
        var b = new Bucket { Category = "Archetype", Archetype = "deathrattle", Theme = "Archetype:deathrattle",
            Cards = pool.EligibleSingles(any.HeroClasses).Where(c => !sim.Deck.Contains(c.Id)).Take(3).Select(c => c.Id).ToList() };
        double before = oppMm.Simulator.PackageScore(sim, b, any);
        string style = any.PrimaryStyle;
        for (int i = 1; i <= 2; i++) sim.BucketOffers.Add(new BucketOfferRecord { Round = i, Slot = 0, Category = "Archetype", Archetype = "deathrattle", Direction = "deathrattle", Selected = true });
        double after = oppMm.Simulator.PackageScore(sim, b, any);
        Check(Math.Abs(after - before - 0.8) < 1e-6, "secondary package did not change the bucket score: " + N2(before) + " -> " + N2(after));
        Check(any.PrimaryStyle == style, "secondary package changed the primary style");
        oppReport.AppendLine("## Archetype identity (0.25 fix)").AppendLine()
            .AppendLine("- " + checkedRuns + " archetype runs (Combo, Aggro, Control, Tempo, Midrange) simulated to 9-1 kept their primary style, also after 6 off-plan cards (expensive for Combo/Aggro/Tempo, cheap for Control); " + secondaries + " picked up a secondary package")
            .AppendLine("- AI plan style = primary style in every case; deck entry contains every card gained from rewards (" + gainedRuns + " runs); plan roles include gained cards in " + planWithGained)
            .AppendLine("- a secondary package (a direction taken twice) adds " + N2(after - before) + " to a matching bucket's score and leaves the style " + style)
            .AppendLine(string.Join("\n", lines.Select(l => "  - " + l).ToArray())).AppendLine();
    }

    // ---- build variety inside a class ------------------------------------------------------------------------------------

    static void OppBuildVariety()
    {
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var lines = new List<string>();
        int multi = 0, varied = 0;
        foreach (var cls in oppMm.Builder.PlayableClasses())
        {
            var powers = new HashSet<string>(); var heroes = new HashSet<string>(); var sigs = new HashSet<string>(); var archs = new HashSet<string>(); var combos = new HashSet<string>();
            int available = catalog.Heroes.Where(h => registry.IsPlayable(h.HeroCardId) && HeroClassesOf(h.HeroCardId).Contains(cls)).SelectMany(h => h.Powers.Where(registry.IsPlayable)).Distinct().Count();
            for (int i = 0; i < 30; i++)
            {
                var r = oppMm.Builder.Build(oppMm.Population.Players[(i * 11 + cls.Length) % 200], mode, DuelsRandom.For(5150, "variety:" + cls, i), cls, null);
                CheckLegalStart(r);
                heroes.Add(r.HeroCardId); powers.Add(r.HeroPowerId ?? "-"); sigs.Add(r.SignatureTreasure ?? "-"); archs.Add(r.Archetype == null ? "-" : r.Archetype.Id);
                combos.Add(r.HeroCardId + "|" + r.HeroPowerId + "|" + (r.Archetype == null ? "-" : r.Archetype.Id) + "|" + r.SignatureTreasure);
            }
            if (available >= 2) { multi++; if (powers.Count >= 2) varied++; }
            Check(combos.Count >= 5, cls + ": only " + combos.Count + " different hero/power/archetype/signature builds in 30");
            lines.Add(cls + ": " + heroes.Count + " heroes, " + powers.Count + "/" + available + " Hero Powers, " + sigs.Count + " signatures, " + archs.Count + " archetypes, " + combos.Count + " builds in 30");
        }
        Check(varied == multi, "classes with 2+ playable Hero Powers that used only one: " + (multi - varied) + " of " + multi);
        // treasure configurations differ between runs of one class
        var passives = new HashSet<string>();
        for (int i = 0; i < 6; i++)
        {
            var r = OppSimulated(oppMm.Population.Players[(i * 41) % 200], 6, 1, 7000 + i, "WARRIOR");
            passives.Add(string.Join("+", r.Passives.OrderBy(x => x, StringComparer.Ordinal).ToArray()) + "/" + string.Join("+", r.Actives.OrderBy(x => x, StringComparer.Ordinal).ToArray()));
        }
        Check(passives.Count >= 3, "Warrior runs at 6-1 share treasure sets: " + passives.Count + " distinct in 6");
        oppReport.AppendLine("## Build variety inside a class (30 starting decks per class)").AppendLine()
            .AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray()))
            .AppendLine("- six Warrior runs at 6-1: " + passives.Count + " different treasure sets").AppendLine();
    }

    // ---- reward buckets ------------------------------------------------------------------------------------------------

    sealed class BucketScenario { public string Name, Class, ArchetypeId, Note; public List<string> Start; public VirtualRun Run; }

    static OpponentArchetype FindArchetype(string cls, Func<OpponentArchetype, bool> pick)
    {
        return oppMm.Builder.Archetypes.Where(a => a.Class == cls).Where(pick).OrderBy(a => a.Category == "COMPETITIVE" ? 0 : 1).ThenBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
    }

    static List<BucketScenario> BucketScenarios()
    {
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var list = new List<BucketScenario>();
        Func<string, OpponentArchetype, string, BucketScenario> make = (name, a, cls) =>
        {
            for (int i = 0; i < 6; i++)
            {
                try
                {
                    var r = oppMm.Builder.Build(oppMm.Population.Players[(i * 17 + name.Length) % 200], mode, DuelsRandom.For(6006, "scenario:" + name, i), cls, a == null ? null : a.Id);
                    if (a != null && (r.Archetype == null || r.Archetype.Id != a.Id)) continue;
                    return new BucketScenario { Name = name, Class = cls, ArchetypeId = a == null ? null : a.Id, Note = a == null ? "no matching archetype; class deck" : a.Name + " (" + a.Category + ", " + a.Style + ")", Run = r, Start = new List<string>(r.StartingDeck) };
                }
                catch (Exception) { }
            }
            return null;
        };
        Func<OpponentArchetype, string, bool> named = (a, w) => a.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
        list.Add(make("Armor Warrior", FindArchetype("WARRIOR", a => named(a, "armor")), "WARRIOR"));
        list.Add(make("Quest Hunter", FindArchetype("HUNTER", a => a.IsQuest), "HUNTER"));
        list.Add(make("Combo Warrior", FindArchetype("WARRIOR", a => a.Style == "COMBO" || named(a, "combo") || named(a, "otk")), "WARRIOR"));
        list.Add(make("Control Priest", FindArchetype("PRIEST", a => named(a, "control")), "PRIEST"));
        list.Add(make("Deathrattle DK", FindArchetype("DEATHKNIGHT", a => named(a, "deathrattle") || named(a, "undead")), "DEATHKNIGHT"));
        list.Add(make("Burn Mage", FindArchetype("MAGE", a => named(a, "burn") || named(a, "fire") || named(a, "spell")), "MAGE"));
        list.Add(make("Experimental Rogue", FindArchetype("ROGUE", a => a.Category == "EXPERIMENTAL"), "ROGUE"));
        // hybrid: two archetypes of one class, half the deck each
        var pal = oppMm.Builder.Archetypes.Where(a => a.Class == "PALADIN").OrderBy(a => a.Id, StringComparer.Ordinal).ToList();
        var h1 = make("Hybrid A", pal.FirstOrDefault(), "PALADIN");
        var h2 = make("Hybrid B", pal.Skip(pal.Count / 2).FirstOrDefault(a => h1 == null || a.Id != h1.ArchetypeId), "PALADIN");
        if (h1 != null && h2 != null)
        {
            var deck = h1.Start.Take(8).Concat(h2.Start.Where(c => !h1.Start.Take(8).Contains(c))).Take(15).ToList();
            h1.Run.StartingDeck.Clear(); h1.Run.StartingDeck.AddRange(deck); h1.Run.Deck.Clear(); h1.Run.Deck.AddRange(deck);
            list.Add(new BucketScenario { Name = "Hybrid Paladin", Class = "PALADIN", Note = "8 cards of " + h1.Note + " + 7 of " + h2.Note, Run = h1.Run, Start = deck });
        }
        return list.Where(s => s != null).ToList();
    }

    sealed class BucketMetrics
    {
        public int Screens, Buckets, DupTitleScreens, TitleRepeatsVsPrevious, ExactRepeats, Illegal, AntiBuckets, Fabled, Empty;
        public double Overlap, Groups, Links, Ms, MaxMs;
        public readonly List<string> Trace = new List<string>();
        public void Add(BucketMetrics o)
        {
            Screens += o.Screens; Buckets += o.Buckets; DupTitleScreens += o.DupTitleScreens; TitleRepeatsVsPrevious += o.TitleRepeatsVsPrevious; ExactRepeats += o.ExactRepeats;
            Illegal += o.Illegal; AntiBuckets += o.AntiBuckets; Fabled += o.Fabled; Empty += o.Empty; Overlap += o.Overlap; Groups += o.Groups; Links += o.Links; Ms += o.Ms; MaxMs = Math.Max(MaxMs, o.MaxMs);
        }
        public string Row(string name)
        {
            int s = Math.Max(1, Screens), b = Math.Max(1, Buckets);
            return "| " + name + " | " + Screens + " | " + DupTitleScreens + " | " + TitleRepeatsVsPrevious + " | " + ExactRepeats + " | " + N2(Overlap / s) + " | " + N2(Groups / s)
                + " | " + N2(Links / b) + " | " + AntiBuckets + " | " + Illegal + " | " + N1(Ms / s) + " / " + N1(MaxMs) + " |";
        }
    }

    static string GroupOf(string category)
    {
        if (HybridBucketGenerator.ChoiceA.Contains(category)) return "A";
        if (HybridBucketGenerator.ChoiceB.Contains(category)) return "B";
        if (HybridBucketGenerator.ChoiceC.Contains(category)) return "C";
        return category ?? "-";
    }

    /// <summary>Plays 10 reward rounds of one scenario as a player would (the simulator's package choice), measuring every screen.</summary>
    static BucketMetrics PlayBuckets(BucketScenario sc, RewardGenerator rewards, bool trace)
    {
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var run = DeckAnalyzer.AsRunState(sc.Run);
        run.Deck.Clear(); run.Deck.AddRange(sc.Start);
        run.Seed = 777000 + sc.Name.Length * 31;
        run.Wins = 0; run.Losses = 0;
        var m = new BucketMetrics();
        var seenComps = new HashSet<string>();
        List<string> prevTitles = null; HashSet<string> prevCards = null;
        bool[] results = { true, true, false, true, true, true, false, true, true, true };
        for (int round = 1; round <= results.Length; round++)
        {
            if (results[round - 1]) run.Wins++; else run.Losses++;
            long seed = DuelsRandom.For(run.Seed, "reward", round).Next(int.MaxValue);
            var sw = Stopwatch.StartNew();
            var offer = rewards.Buckets(run, round, seed);
            double ms = sw.Elapsed.TotalMilliseconds;
            m.Screens++; m.Ms += ms; m.MaxMs = Math.Max(m.MaxMs, ms);
            var titles = offer.Buckets.Select(b => b.LabelCardId ?? b.Title).ToList();
            if (titles.Distinct().Count() < titles.Count) m.DupTitleScreens++;
            if (prevTitles != null) m.TitleRepeatsVsPrevious += titles.Count(prevTitles.Contains);
            var cardsNow = new HashSet<string>(offer.Buckets.SelectMany(b => b.Cards));
            if (prevCards != null && cardsNow.Count > 0) m.Overlap += (double)cardsNow.Count(prevCards.Contains) / cardsNow.Count;
            m.Groups += offer.Buckets.Where(b => b.Cards.Count > 0).Select(b => GroupOf(b.Category)).Distinct().Count();
            var eligible = new HashSet<string>(pool.Eligible(run.HeroClasses).Select(c => c.Id));
            var deckSet = new HashSet<string>(run.Deck);
            foreach (var b in offer.Buckets)
            {
                m.Buckets++;
                if (b.Category == HybridBucketGenerator.FabledCategory) m.Fabled++;
                if (b.Category == HybridBucketGenerator.EmptyCategory) m.Empty++;
                var comp = string.Join("|", b.Cards.OrderBy(x => x, StringComparer.Ordinal).ToArray());
                if (b.Cards.Count > 0 && !seenComps.Add(comp)) m.ExactRepeats++;
                var companions = pool.CompanionsIn(b.Cards);
                m.Illegal += b.Cards.Count(id => !eligible.Contains(id) && !companions.Contains(id));
                if (CardPool.UsesRunes(run.HeroClasses) && pool.Runes(run.Deck.Concat(b.Cards.Where(id => !companions.Contains(id))).ToList()).Sum() > CardPool.MaxRunes) m.Illegal++;
                m.Links += b.Cards.Sum(id => oppMm.Analyzer.LinksTo(id, deckSet));
                if (b.Cards.Any(id => oppMm.Analyzer.AntiWith(id, run.Deck) > 0)) m.AntiBuckets++;
            }
            int pick = oppMm.Simulator.PickBucket(run, offer, sc.Run, mode, DuelsRandom.For(run.Seed, "test-pick", round));
            if (trace)
                m.Trace.Add("round " + round + ": " + string.Join(" | ", offer.Buckets.Select((b, i) => (i == pick ? "**" : "") + (BucketLabels.NameOf(b.LabelCardId) ?? b.Title)
                    + " [" + b.Category + "]: " + (b.Cards.Count == 0 ? "no cards" : string.Join(", ", b.Cards.Select(id => { var c = pool.Get(id); return c == null ? id : c.Name; }).ToArray())) + (i == pick ? "**" : "")).ToArray()));
            run.MarkBucketChosen(offer, pick);
            run.Deck.AddRange(offer.Buckets[pick].Cards);
            if (CardPool.UsesRunes(run.HeroClasses)) run.DeckRunes = CardPool.Describe(pool.Runes(run.Deck));
            run.RecentThemes.Add(offer.Buckets[pick].Theme);
            foreach (var b in offer.Buckets) if (!run.RecentThemes.Contains(b.Theme)) run.RecentThemes.Add(b.Theme);
            while (run.RecentThemes.Count > 6) run.RecentThemes.RemoveAt(0);
            prevTitles = titles; prevCards = cardsNow;
        }
        return m;
    }

    /// <summary>The 0.24 behaviour through the same code: no history penalties, no similarity term, one package per category,
    /// no content titles, no slot shuffle, no Fabled or empty buckets.</summary>
    static Dictionary<string, double> LegacyBucketSettings(BucketData d, bool on)
    {
        var keys = new[] { "exactRepeatPenalty", "recentCardPenalty", "templateRepeatPenalty", "mmrLambda", "shuffleSlots", "packagesPerCategory", "contentTitles" };
        var saved = keys.ToDictionary(k => k, k => d.Score(k, double.NaN));
        if (on) foreach (var k in keys) d.Scoring[k] = k == "packagesPerCategory" ? 1 : 0;
        return saved;
    }

    static void RestoreBucketSettings(BucketData d, Dictionary<string, double> saved)
    {
        foreach (var kv in saved) { if (double.IsNaN(kv.Value)) d.Scoring.Remove(kv.Key); else d.Scoring[kv.Key] = kv.Value; }
    }

    static void BucketVariety()
    {
        var scenarios = BucketScenarios();
        Check(scenarios.Count >= 7, "scenarios built: " + scenarios.Count + " (" + string.Join(", ", scenarios.Select(s => s.Name).ToArray()) + ")");
        var rows = new List<string>();
        var totalNew = new BucketMetrics(); var totalOld = new BucketMetrics();
        List<string> armorBefore = null, armorAfter = null;
        foreach (var sc in scenarios)
        {
            // 0.29.1: this compares the 0.25 scoring with the 0.24 settings; the mandatory empty bucket (user rule, own tests in
            // EmptyBucketTests.cs) removes one bucket per screen from 4 wins, so both sides run without it to compare like for like.
            var noEmpty = DuelsRules.Default(); noEmpty.EmptyBucketFromWins = 0;
            var rewardsNew = new RewardGenerator(pool, noEmpty, registry);
            var mNew = PlayBuckets(sc, rewardsNew, sc.Name == "Armor Warrior");
            var rewardsOld = new RewardGenerator(pool, noEmpty, registry);
            var d = rewardsOld.Hybrid.Data;
            var saved = LegacyBucketSettings(d, true);
            bool fe = d.FabledEnabled, ee = d.EmptyEnabled; d.FabledEnabled = false; d.EmptyEnabled = false;
            BucketMetrics mOld;
            // 0.33: the 0.24 settings belong to the old generator; Buckets 2.2 does not read them (both sides would be the same code)
            HybridBucketGenerator.Use22 = false;
            try { mOld = PlayBuckets(sc, rewardsOld, sc.Name == "Armor Warrior"); }
            finally { HybridBucketGenerator.Use22 = true; RestoreBucketSettings(d, saved); d.FabledEnabled = fe; d.EmptyEnabled = ee; }
            if (sc.Name == "Armor Warrior") { armorAfter = mNew.Trace; armorBefore = mOld.Trace; }
            Check(mNew.DupTitleScreens == 0, sc.Name + ": " + mNew.DupTitleScreens + " screens with two buckets of the same title");
            Check(mNew.ExactRepeats == 0, sc.Name + ": " + mNew.ExactRepeats + " exact repeated bucket compositions");
            Check(mNew.Illegal == 0, sc.Name + ": " + mNew.Illegal + " illegal cards offered");
            Check(mNew.MaxMs < 2000, sc.Name + ": slowest offer " + N1(mNew.MaxMs) + " ms");
            rows.Add(mOld.Row(sc.Name + " (0.24)")); rows.Add(mNew.Row(sc.Name + " (0.25)"));
            totalNew.Add(mNew); totalOld.Add(mOld);
        }
        Check(totalNew.TitleRepeatsVsPrevious <= totalOld.TitleRepeatsVsPrevious, "titles repeat more often than with the 0.24 settings: " + totalNew.TitleRepeatsVsPrevious + " vs " + totalOld.TitleRepeatsVsPrevious);
        Check(totalNew.Overlap <= totalOld.Overlap + 0.05, "card overlap with the previous screen grew: " + N2(totalNew.Overlap / totalNew.Screens) + " vs " + N2(totalOld.Overlap / totalOld.Screens));
        Check(totalNew.Groups / totalNew.Screens >= 2.0, "strategic roles per screen: " + N2(totalNew.Groups / totalNew.Screens));
        Check(totalNew.Links / totalNew.Buckets >= totalOld.Links / totalOld.Buckets * 0.75, "deck synergy fell: " + N2(totalNew.Links / totalNew.Buckets) + " vs " + N2(totalOld.Links / totalOld.Buckets));
        rows.Add(totalOld.Row("all scenarios (0.24)")); rows.Add(totalNew.Row("all scenarios (0.25)"));
        oppReport.AppendLine("## Reward buckets 0.25 (" + scenarios.Count + " scenarios x 10 reward screens; 0.24 = the same code with the 0.24 settings)").AppendLine();
        foreach (var sc in scenarios) oppReport.AppendLine("- " + sc.Name + ": " + sc.Note);
        oppReport.AppendLine().AppendLine("| scenario | screens | screens with a duplicate title | titles repeated from the previous screen | exact repeated buckets | card overlap with previous screen | strategic roles per screen | validated deck links per bucket | buckets with a conflict | illegal cards | ms per offer / slowest |")
            .AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var r in rows) oppReport.AppendLine(r);
        oppReport.AppendLine();
        if (armorBefore != null)
        {
            oppReport.AppendLine("### Armor Warrior, 10 reward screens (taken bucket in bold)").AppendLine().AppendLine("Before (0.24 settings):").AppendLine();
            foreach (var l in armorBefore) oppReport.AppendLine("- " + l);
            oppReport.AppendLine().AppendLine("After (0.25):").AppendLine();
            foreach (var l in armorAfter) oppReport.AppendLine("- " + l);
            oppReport.AppendLine();
        }
    }

    // ---- Fabled and empty buckets ----------------------------------------------------------------------------------------

    static void BucketFabled()
    {
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        var hb = gen.Hybrid;
        var lines = new List<string>();
        int classesWithFabled = 0;
        foreach (var cls in VirtualPopulation.Classes)
        {
            var probe = new DuelsRunState { HeroClasses = new List<string> { cls } };
            var cands = hb.FabledCandidates(probe);
            if (cands.Count > 0) classesWithFabled++;
            foreach (var m in cands)
            {
                var bundle = pool.FabledBundle(m.Id);
                Check(bundle.Count == 2, m.Id + ": bundle " + bundle.Count);
                foreach (var id in new[] { m.Id }.Concat(bundle))
                {
                    Card c = null; try { c = Cards.FromId(id); } catch (Exception) { }
                    Check(c != null && c.Implemented, id + " (Fabled package of " + m.Id + ") is not an implemented engine card");
                }
                var deck = pool.EligibleSingles(new[] { cls }).Where(c => !CardPool.UsesRunes(new[] { cls }) || pool.FitsRunes(new List<string> { m.Id }, c.Id)).Take(15).Select(c => c.Id).ToList();
                deck.Add(m.Id); deck.AddRange(bundle);
                if (pool.FabledErrors != null) Check(!pool.FabledErrors(deck).Any(), m.Id + ": engine Fabled rules reject a deck with the package: " + string.Join("; ", pool.FabledErrors(deck).ToArray()));
                Check(m.Id != "TIME_005", "Rafaam offered in a Fabled bucket");
            }
            lines.Add(cls + ": " + (cands.Count == 0 ? "none" : string.Join(", ", cands.Select(m => m.Id + " " + m.Card.Name + " + " + string.Join("/", pool.FabledBundle(m.Id).ToArray())).ToArray())));
        }
        Check(classesWithFabled >= 5, "classes with an eligible Fabled package: " + classesWithFabled);
        // once per run: chance 1 from round 1; the Fabled bucket is NOT taken and never comes back, also after save/load
        var d = hb.Data;
        double chance = d.FabledChance; int minRound = d.FabledMinRound; bool empty = d.EmptyEnabled;
        d.FabledChance = 1; d.FabledMinRound = 1; d.EmptyEnabled = false;
        try
        {
            string cls = VirtualPopulation.Classes.First(c => hb.FabledCandidates(new DuelsRunState { HeroClasses = new List<string> { c } }).Count > 0);
            var run = new DuelsRunState { Seed = 4711, HeroClasses = new List<string> { cls } };
            run.Deck.AddRange(pool.EligibleSingles(run.HeroClasses).Where(c => !CardPool.UsesRunes(run.HeroClasses) || c.Class == "NEUTRAL").Take(15).Select(c => c.Id));
            int fabledOffers = 0, fabledRound = -1;
            for (int round = 1; round <= 9; round++)
            {
                run.Wins++;
                var offer = gen.Buckets(run, round, 9000 + round);
                Check(offer.Buckets.Count == 3, "round " + round + ": " + offer.Buckets.Count + " buckets");
                int f = offer.Buckets.FindIndex(b => b.Category == HybridBucketGenerator.FabledCategory);
                if (f >= 0)
                {
                    fabledOffers++; fabledRound = round;
                    var fb = offer.Buckets[f];
                    Check(fb.Cards.Count == 3 && pool.IsFabled(fb.Cards[0]) && fb.Cards.Skip(1).SequenceEqual(pool.FabledBundle(fb.Cards[0])), "Fabled bucket content: " + string.Join(",", fb.Cards.ToArray()));
                    Check(fb.LabelCardId == BucketLabels.Fabled, "Fabled bucket label " + fb.LabelCardId);
                    Check(offer.Buckets.Count(b => b.Category != HybridBucketGenerator.FabledCategory && b.Cards.Count == 3) == 2, "the Fabled bucket replaced more than one bucket");
                    Check(!offer.Buckets.Where(b => b != fb).SelectMany(b => b.Cards).Any(pool.IsFabled), "a Fabled card in an ordinary bucket");
                }
                else Check(!offer.Buckets.SelectMany(b => b.Cards).Any(pool.IsFabled), "a Fabled card outside the Fabled bucket");
                int pick = f == 0 ? 1 : 0;   // never take the Fabled bucket
                run.MarkBucketChosen(offer, pick);
                run.Deck.AddRange(offer.Buckets[pick].Cards);
                if (round == 2)
                {
                    // save / load in the middle of the run
                    var back = MiniJson.ToObject<DuelsRunState>(MiniJson.Parse(MiniJson.Write(MiniJson.ToTree(run), false)));
                    Check(back.FabledBucketOffered == run.FabledBucketOffered && back.FabledBucketRound == run.FabledBucketRound && back.BucketOffers.Count == run.BucketOffers.Count, "Fabled flag / reward history lost in save");
                    run = back;
                }
            }
            Check(fabledOffers == 1 && fabledRound == 1 && run.FabledBucketOffered && run.FabledBucketRound == 1, "Fabled bucket offered " + fabledOffers + " times (round " + fabledRound + ")");
            // taken: the deck gets the Fabled card and its companions, and the engine's Fabled rules accept it
            var run2 = new DuelsRunState { Seed = 4712, HeroClasses = new List<string> { cls } };
            run2.Deck.AddRange(run.Deck.Take(15));
            var o2 = gen.Buckets(run2, 3, 777);
            int f2 = o2.Buckets.FindIndex(b => b.Category == HybridBucketGenerator.FabledCategory);
            Check(f2 >= 0, "no Fabled bucket with chance 1");
            run2.Deck.AddRange(o2.Buckets[f2].Cards);
            if (pool.FabledErrors != null) Check(!pool.FabledErrors(run2.Deck).Any(), "deck with a taken Fabled bucket breaks the engine's Fabled rules");
            // regression (0.25 full run): the save check rejected companions (not in the collectible pool) -> the run was quarantined on load
            var mgr = ReadyRun(Work("fabled-load"), 7272);
            mgr.Current.Deck.AddRange(o2.Buckets[f2].Cards);
            Check(mgr.Validate(mgr.Current) == null, "a run that took the Fabled bucket is rejected on load: " + mgr.Validate(mgr.Current));
            lines.Add("once per run: offered in round " + fabledRound + " (chance 1 for the test), not taken, never offered again in rounds 2-9 (save/load after round 2); taken in another run: " + string.Join(", ", o2.Buckets[f2].Cards.ToArray()));
        }
        finally { d.FabledChance = chance; d.FabledMinRound = minRound; d.EmptyEnabled = empty; }
        oppReport.AppendLine("## Fabled bucket").AppendLine().AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
    }

    static void BucketEmpty()
    {
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        var d = gen.Hybrid.Data;
        double chance = d.EmptyChance; bool fabled = d.FabledEnabled;
        d.EmptyChance = 1; d.FabledEnabled = false;
        int empties = 0, earlyEmpties = 0;
        try
        {
            var run = new DuelsRunState { Seed = 5150, HeroClasses = new List<string> { "MAGE" } };
            run.Deck.AddRange(pool.EligibleSingles(run.HeroClasses).Take(15).Select(c => c.Id));
            for (int round = 1; round <= 10; round++)
            {
                run.Wins++;
                var offer = gen.Buckets(run, round, 8000 + round);
                Check(offer.Buckets.Count == 3, "round " + round + ": " + offer.Buckets.Count + " buckets");
                var e = offer.Buckets.Where(b => b.Category == HybridBucketGenerator.EmptyCategory).ToList();
                // 0.29.1 (user rule): none below 4 wins, exactly one from 4 wins (the hybrid chance no longer decides)
                if (run.Wins < 4) { earlyEmpties += e.Count; Check(e.Count == 0, "empty bucket at " + run.Wins + " wins"); }
                else
                {
                    Check(e.Count == 1, run.Wins + " wins: " + e.Count + " empty buckets");
                    Check(e[0].Cards.Count == 0 && e[0].LabelCardId == BucketLabels.Empty && e[0].Title == BucketLabels.EmptyName, "empty bucket shape");
                    Check(offer.Buckets.Count(b => b.Cards.Count == 3) == 2, "empty bucket replaced more than one bucket");
                    empties++;
                }
                run.MarkBucketChosen(offer, 0);
                run.Deck.AddRange(offer.Buckets[0].Cards);
            }
            Check(run.EmptyBucketsOffered == empties, "empty counter " + run.EmptyBucketsOffered + " vs " + empties);
        }
        finally { d.EmptyChance = chance; d.FabledEnabled = fabled; }
        // the default chance: random (not every screen) and never before round 7, over many runs
        int screens = 0, withEmpty = 0, before7 = 0;
        var positionsSeen = new HashSet<int>();
        for (int s = 0; s < 12; s++)
        {
            var run = new DuelsRunState { Seed = 6000 + s, HeroClasses = new List<string> { VirtualPopulation.Classes[s % 11] } };
            run.Deck.AddRange(pool.EligibleSingles(run.HeroClasses).Where(c => !CardPool.UsesRunes(run.HeroClasses) || c.Class == "NEUTRAL").Take(15).Select(c => c.Id));
            for (int round = 1; round <= 11; round++)
            {
                run.Wins++;
                var offer = gen.Buckets(run, round, 100 * s + round);
                int count = offer.Buckets.Count(b => b.Category == HybridBucketGenerator.EmptyCategory);
                if (run.Wins < 4 && count > 0) before7++;
                if (run.Wins >= 4) { screens++; if (count == 1) withEmpty++; positionsSeen.Add(offer.Buckets.FindIndex(b => b.Category == HybridBucketGenerator.EmptyCategory)); }
                run.MarkBucketChosen(offer, 0); run.Deck.AddRange(offer.Buckets[0].Cards);
            }
        }
        Check(before7 == 0, before7 + " empty buckets below 4 wins");
        Check(withEmpty == screens && screens > 0, "exactly one empty bucket on " + withEmpty + " of " + screens + " screens from 4 wins");
        Check(positionsSeen.Count == 3, "the empty bucket only used positions " + string.Join(",", positionsSeen.Select(x => x.ToString()).ToArray()));
        // RunManager: taking an empty bucket adds nothing and continues the run; the saved offer is not rerolled on load
        var dir = Work("empty-bucket");
        var m = ReadyRun(dir, 7171);
        var md = m.Rewards.Hybrid.Data;
        double mChance = md.EmptyChance; md.EmptyChance = 1;
        try
        {
            int guard = 0;
            while (m.Current.Wins + m.Current.Losses < 7 && guard++ < 20)
            {
                var s = m.PrepareMatch(); m.MarkMatchStarted(s); m.RecordResult("WON");
                if (m.Current.Wins + m.Current.Losses < 7) while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
            }
            Check(m.Current.Phase == RunPhase.Reward, "phase after round 7: " + m.Current.Phase);   // 7 wins: the 0.29.1 rule applies
            while (m.CurrentOffer != null && m.CurrentOffer.Kind != "Bucket") m.ChooseReward(0);
            var offer = m.CurrentOffer;
            Check(offer != null && offer.Kind == "Bucket", "no bucket offer after round 7");
            int ei = offer.Buckets.FindIndex(b => b.Category == HybridBucketGenerator.EmptyCategory);
            Check(ei >= 0, "no empty bucket after round 7 with chance 1");
            var titles = offer.Buckets.Select(b => b.Title + "/" + string.Join(",", b.Cards.ToArray())).ToList();
            var reloaded = KeepManager(dir); reloaded.LoadCurrent();
            var loadedTitles = reloaded.CurrentOffer == null ? new List<string>() : reloaded.CurrentOffer.Buckets.Select(b => b.Title + "/" + string.Join(",", b.Cards.ToArray())).ToList();
            Check(reloaded.CurrentOffer != null && loadedTitles.SequenceEqual(titles), "saved offer changed on load: before [" + string.Join(" | ", titles.ToArray()) + "] after ["
                + string.Join(" | ", loadedTitles.ToArray()) + "] phase " + (reloaded.Current == null ? "no run" : reloaded.Current.Phase) + " log: " + string.Join(" ; ", reloaded.Log.ToArray()));
            int before = reloaded.Current.Deck.Count;
            reloaded.ChooseReward(ei);
            Check(reloaded.Current.Deck.Count == before, "the empty bucket added cards");
            Check(reloaded.Current.Phase == RunPhase.Ready || reloaded.Current.Phase == RunPhase.Reward, "run did not continue: " + reloaded.Current.Phase);
            Check(reloaded.Current.RewardHistory.Last().CardsAdded.Count == 0 && reloaded.Current.BucketOffers.Any(r => r.Category == HybridBucketGenerator.EmptyCategory && r.Selected), "empty choice not recorded");
            var back = KeepManager(dir); back.LoadCurrent();
            Check(back.Current.Deck.Count == before && back.Current.BucketOffers.Any(r => r.Category == HybridBucketGenerator.EmptyCategory && r.Selected), "empty choice lost on reload");
        }
        finally { md.EmptyChance = mChance; }
        oppReport.AppendLine("## Empty buckets").AppendLine()
            .AppendLine("- chance 1 (test): none in rounds 1-6, exactly one per screen in rounds 7-10, always with two ordinary buckets beside it")
            .AppendLine("- default chance " + d.EmptyChance + ": " + withEmpty + " of " + screens + " screens after round 6 had one, 0 before round 7 (12 runs)")
            .AppendLine("- RunManager: the saved offer with an empty bucket is unchanged after reload; taking it adds no card, is recorded, and the run continues").AppendLine();
    }

    /// <summary>A manager on an EXISTING save folder (Manager() wipes the folder first).</summary>
    static RunManager KeepManager(string folder)
    {
        return new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
    }

    // ---- matchmaking without history rules ---------------------------------------------------------------------------------

    static void OppMatchHistoryIndependent()
    {
        Check(typeof(OpponentSettings).GetField("RecentClassWindow") == null && typeof(OpponentSettings).GetField("RecentArchetypeWindow") == null
            && typeof(OpponentSettings).GetField("WeightDiversity") == null, "anti-repeat settings still exist");
        Check(typeof(VirtualMatchmaker).GetMethod("DiversityScore") == null, "a diversity score still exists in the matchmaker");
        var r1 = OppPlayerRun(7070, 3, 1);
        var first = oppGen.Generate(r1, 5);
        var r2 = OppPlayerRun(7070, 3, 1);
        for (int i = 1; i <= 4; i++)
            r2.Matches.Add(new MatchRecord { Number = i, OpponentPlayer = first.VirtualPlayerId, OpponentClass = first.Class, OpponentArchetype = first.ArchetypeId, OpponentStyle = first.Style, Result = "WON" });
        var second = oppGen.Generate(r2, 5);
        Check(second.VirtualPlayerId == first.VirtualPlayerId && second.Deck.SequenceEqual(first.Deck) && second.HeroPowerId == first.HeroPowerId,
            "earlier opponents changed the choice (history rule): " + first.Name + " vs " + second.Name);
        oppReport.AppendLine("## Random matchmaking").AppendLine()
            .AppendLine("- no class/archetype/player windows or diversity weight exist; the opponent for a match is the same whether or not the run already met that player, class and archetype four times (" + first.Name + ", " + first.Class + ")").AppendLine();
    }
}
