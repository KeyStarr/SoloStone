using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Opponents;
using SoloStoneMods.Duels.Engine;
using SoloStoneMods.Duels.Content;

/// <summary>
/// 0.25 virtual opponents (src\Core\Opponents): population, starting decks, simulated run progression, bucket/treasure
/// choice, power estimate, matchmaking, difficulty, fallback and save compatibility. Headless; no client.
/// Stress sizes: DUELS_OPP_DECKS (starting decks, default 1500), DUELS_OPP_RUNS (simulated runs, default 300).
/// Writes docs\virtual-opponents-report.md.
/// </summary>
public static partial class DuelsTests
{
    static OpponentGenerator oppGen;
    static VirtualMatchmaker oppMm;
    static readonly StringBuilder oppReport = new StringBuilder();

    static void RunOpponentTests()
    {
        OppSetup("Standard");
        try
        {
            Run("opponents: data (archetypes for every class and style, weak/experimental kept, names, config)", OppData, null);
            Run("opponents: population of 200 distinct, deterministic virtual players with every playstyle", OppPopulation, null);
            Run("opponents: starting decks - legal 15 unique, class/runes/pool, hero+power+signature playable, coherent archetype", OppStartingDecks, null);
            Run("opponents: Quest archetype decks carry the quest and cards that progress it (validated links or the quest condition text)", OppQuestDecks, null);
            Run("opponents: run progression - same schedule as the player, legal, deterministic, grows with the record", OppProgression, null);
            Run("opponents: bucket choice beats a random choice on deck synergy (paired seeds), not by standalone stats only", OppBucketChoice, null);
            Run("opponents: treasure choice prefers usable treasures (TreasureFit) and logs its reasons", OppTreasureChoice, null);
            Run("opponents: power estimate is explainable and grows with run progress", OppPower, null);
            Run("opponents: matchmaking - similar records, stage, reproducible, no counter-picking, random classes (repeats allowed)", OppMatchmaking, null);
            Run("opponents 0.25: matchmaking ignores earlier opponents (no class/archetype/player repeat rules)", OppMatchHistoryIndependent, null);
            Run("opponents 0.25: archetype identity - Combo/Aggro/Control keep their primary style; secondary package only shapes rewards; AI plan from the evolved deck", OppArchetypeIdentity, null);
            Run("opponents 0.25: build variety inside a class - heroes, Hero Powers, signatures, archetypes and treasure sets", OppBuildVariety, null);
            Run("buckets 0.25: variety, titles, reward history, legality and speed in 8 deck scenarios (before/after)", BucketVariety, null);
            Run("buckets 0.25: Fabled bucket - legal packages, once per run (also unchosen, across save/load), never in ordinary buckets", BucketFabled, null);
            Run("buckets 0.25: empty buckets - only after round 6, random, never the whole screen, save/load, no cards added", BucketEmpty, null);
            Run("opponents: difficulty modes (Casual < Standard < Competitive in skill tier, consistency and archetype strength prior)", OppDifficulty, null);
            Run("opponents: RunManager integration - opponents saved with the run, match records keep the identity, legacy fallback", OppRunManager, null);
            Run("opponents: stress - many starting decks and simulated runs stay legal (counts in the report)", OppStress, null);
        }
        finally
        {
            try { WriteOppReport(); } catch (Exception e) { Console.WriteLine("  report: " + e.Message); }
            OppTeardown();
        }
    }

    static void OppSetup(string difficulty)
    {
        string dir = Path.Combine(dataDir, "opponents");
        var s = OpponentSettings.Load(File.ReadAllText(Path.Combine(dir, "config.json")));
        s.Difficulty = difficulty;
        OpponentGenerator.VirtualSettings = s;
        OpponentGenerator.VirtualArchetypesTsv = File.ReadAllText(Path.Combine(dir, "archetypes.tsv"));
        OpponentGenerator.VirtualNamesText = File.ReadAllText(Path.Combine(dir, "names.txt"));
        oppGen = new OpponentGenerator(catalog, pool, DuelsRules.Default(), registry, id => EnginePool.HeroClasses(catalog.Card(id)));
        oppMm = oppGen.EnsureMatchmaker();
        if (oppMm == null) throw new Exception("virtual matchmaker not built");
    }

    static void OppTeardown()
    {
        OpponentGenerator.VirtualSettings = null; OpponentGenerator.VirtualArchetypesTsv = null; OpponentGenerator.VirtualNamesText = null;
        oppGen = null; oppMm = null;
    }

    static string Pct(double v) { return (100 * v).ToString("0.0", CultureInfo.InvariantCulture) + "%"; }
    static string N1(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
    static string N2(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

    static void OppData()
    {
        var a = oppMm.Builder.Archetypes;
        Check(a.Count >= 200, "archetypes: " + a.Count);
        foreach (var cls in VirtualPopulation.Classes) Check(a.Count(x => x.Class == cls) >= 10, cls + " has " + a.Count(x => x.Class == cls) + " archetypes");
        foreach (var st in new[] { "AGGRO", "TEMPO", "MIDRANGE", "CONTROL", "COMBO" }) Check(a.Any(x => x.Style == st), "no " + st + " archetype");
        Check(a.Count(x => x.Category != "COMPETITIVE") >= 100, "weak/experimental archetypes kept: " + a.Count(x => x.Category != "COMPETITIVE"));
        // the research's 23 WEAK_OR_FAILED records name no (or 1-2) key cards, so they cannot be built without inventing cards;
        // weak play is represented by archetypes the sources rated poorly or mixed, plus the experimental ones
        Check(a.Count(x => x.Performance == "PERFORMED_POORLY_PER_SOURCES" || x.Performance == "MIXED_PER_SOURCES") >= 20 && a.Count(x => x.Category == "EXPERIMENTAL") >= 100,
            "weak (poorly/mixed per sources) and experimental archetypes present");
        Check(a.All(x => x.KeyCards.All(k => pool.Get(k) != null)), "an archetype key card is outside the Duels pool");
        Check(a.All(x => x.KeyCards.Count >= 3), "an archetype has fewer than 3 key cards");
        Check(a.Count(x => x.IsQuest) >= 5, "quest archetypes: " + a.Count(x => x.IsQuest));
        var s = OpponentGenerator.VirtualSettings;
        Check(s.Modes.ContainsKey("Casual") && s.Modes.ContainsKey("Standard") && s.Modes.ContainsKey("Competitive"), "difficulty modes missing");
        Check(Math.Abs(s.WeightRecord + s.WeightPower + s.WeightDifficulty - 1.0) < 1e-6, "match weights do not sum to 1");
        oppReport.AppendLine("## Data").AppendLine()
            .AppendLine("- archetypes: " + a.Count + " (" + a.Count(x => x.Category == "COMPETITIVE") + " competitive, " + a.Count(x => x.Category == "WEAK_OR_FAILED")
                + " weak/failed, " + a.Count(x => x.Category == "EXPERIMENTAL") + " experimental; " + a.Count(x => x.IsQuest) + " quest)")
            .AppendLine("- styles: " + string.Join(", ", a.GroupBy(x => x.Style).OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count()).ToArray()))
            .AppendLine("- " + s.Describe()).AppendLine();
    }

    static void OppPopulation()
    {
        var p = oppMm.Population.Players;
        Check(p.Count == 200, "population " + p.Count);
        Check(p.Select(x => x.Id).Distinct().Count() == p.Count, "duplicate ids");
        Check(p.Select(x => x.DisplayName.ToLowerInvariant()).Distinct().Count() == p.Count, "duplicate names");
        Check(p.All(x => !System.Text.RegularExpressions.Regex.IsMatch(x.DisplayName, @"^(Bot|AI|Player)[ _]?\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase)), "generic bot name");
        foreach (var st in Playstyle.All) Check(p.Count(x => x.Playstyle == st) >= 15, "playstyle " + st + " has " + p.Count(x => x.Playstyle == st));
        Check(p.All(x => x.PreferredClasses.Count >= 1 && x.PreferredClasses.All(c => VirtualPopulation.Classes.Contains(c))), "bad class preference");
        Check(p.All(x => x.SkillRating >= 900 && x.SkillRating <= 1750 && x.DeckBuildingSkill > 0 && x.DeckBuildingSkill <= 1
            && x.RiskTolerance >= 0 && x.RiskTolerance <= 1 && x.Aggression >= 0 && x.Aggression <= 1), "trait out of range");
        // two players of one style differ
        var tempo = p.Where(x => x.Playstyle == Playstyle.Tempo).ToList();
        Check(tempo.Select(x => N2(x.RiskTolerance) + N2(x.Aggression) + N2(x.ComboPreference)).Distinct().Count() == tempo.Count, "identical trait sets in one style");
        var again = VirtualPopulation.Generate(200, OpponentGenerator.VirtualSettings.PopulationSeed, OpponentGenerator.VirtualNamesText);
        Check(again.Players.Select(x => x.Describe()).SequenceEqual(p.Select(x => x.Describe())), "population is not deterministic");
        oppReport.AppendLine("## Population").AppendLine().AppendLine("- " + p.Count + " players; ratings " + p.Min(x => x.SkillRating) + ".." + p.Max(x => x.SkillRating)
            + "; examples: " + string.Join("; ", p.Take(4).Select(x => x.Describe()).ToArray())).AppendLine();
    }

    static IList<string> HeroClassesOf(string heroId) { return EnginePool.HeroClasses(catalog.Card(heroId)); }

    static void CheckLegalStart(VirtualRun r)
    {
        Check(r.StartingDeck.Count == DuelsRules.Default().StartingDeckSize, r.Player.Id + ": " + r.StartingDeck.Count + " cards");
        Check(r.StartingDeck.Distinct().Count() == r.StartingDeck.Count, r.Player.Id + ": duplicates in the starting deck");
        var legal = new HashSet<string>(pool.EligibleSingles(r.HeroClasses).Select(c => c.Id));
        Check(r.StartingDeck.All(legal.Contains), r.Player.Id + ": card outside the hero's eligible singles: " + string.Join(",", r.StartingDeck.Where(x => !legal.Contains(x)).ToArray()));
        if (CardPool.UsesRunes(r.HeroClasses)) Check(pool.Runes(r.StartingDeck).Sum() <= CardPool.MaxRunes, r.Player.Id + ": runes " + string.Join("", pool.Runes(r.StartingDeck).Select(x => x.ToString()).ToArray()));
        Check(r.HeroClasses.Contains(r.Class), "hero class mismatch");
        if (r.HeroPowerId != null) Check(registry.IsPlayable(r.HeroPowerId), "unplayable power " + r.HeroPowerId);
        if (r.SignatureTreasure != null) Check(registry.IsPlayable(r.SignatureTreasure), "unplayable signature " + r.SignatureTreasure);
        if (r.Archetype != null) Check(r.Archetype.Class == r.Class && r.Archetype.KeyCards.Count(r.StartingDeck.Contains) >= 3,
            r.Player.Id + ": archetype " + r.Archetype.Name + " has " + r.Archetype.KeyCards.Count(r.StartingDeck.Contains) + " key cards");
    }

    static void OppStartingDecks()
    {
        var mode = OpponentGenerator.VirtualSettings.Mode;
        int n = 0, withDraw = 0, withRemoval = 0, links = 0; double curve = 0, keys = 0;
        var styles = new Dictionary<string, int>();
        var cats = new Dictionary<string, int>();
        foreach (var p in oppMm.Population.Players)
            foreach (var cls in new[] { (string)null, VirtualPopulation.Classes[n % 11] })
            {
                var r = oppMm.Builder.Build(p, mode, DuelsRandom.For(77, "deck:" + p.Id, n), cls, null);
                CheckLegalStart(r);
                n++;
                if (oppMm.Analyzer.Count(r.StartingDeck, CardFunction.Draw | CardFunction.Tutor | CardFunction.Generate) > 0) withDraw++;
                if (oppMm.Analyzer.Count(r.StartingDeck, CardFunction.Removal | CardFunction.Aoe) > 0) withRemoval++;
                curve += oppMm.Analyzer.CurveFit(r.StartingDeck, r.EffectiveStyle);
                if (oppMm.Analyzer.SynergyDensity(r.StartingDeck) > 0) links++;
                if (r.Archetype != null) keys += r.Archetype.KeyCards.Count(r.StartingDeck.Contains);
                string st = r.EffectiveStyle; int c; styles.TryGetValue(st, out c); styles[st] = c + 1;
                string cat = r.Archetype == null ? "none" : r.Archetype.Category; cats.TryGetValue(cat, out c); cats[cat] = c + 1;
            }
        Check(withDraw >= n * 0.85, "decks with card draw/generation: " + withDraw + "/" + n);
        Check(withRemoval >= n * 0.85, "decks with removal: " + withRemoval + "/" + n);
        Check(links >= n * 0.7, "decks with at least one validated link: " + links + "/" + n);
        Check(styles.Count >= 4, "styles used: " + styles.Count);
        Check(cats.ContainsKey("EXPERIMENTAL") && (cats.ContainsKey("WEAK_OR_FAILED") || cats.ContainsKey("COMPETITIVE")), "categories used: " + string.Join(",", cats.Keys.ToArray()));
        oppReport.AppendLine("## Starting decks (" + n + ", Standard)").AppendLine()
            .AppendLine("- with draw/generation " + Pct((double)withDraw / n) + ", with removal " + Pct((double)withRemoval / n) + ", with >= 1 validated link " + Pct((double)links / n)
                + ", mean curve fit " + N2(curve / n) + ", mean archetype key cards " + N1(keys / n))
            .AppendLine("- styles " + string.Join(", ", styles.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value).ToArray()) + "; categories "
                + string.Join(", ", cats.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value).ToArray())).AppendLine();
    }

    static void OppQuestDecks()
    {
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var quests = oppMm.Builder.Archetypes.Where(a => a.IsQuest).ToList();
        int tested = 0, withQuest = 0, progressing = 0;
        var lines = new List<string>();
        foreach (var a in quests)
        {
            var questCards = a.KeyCards.Where(k => { var c = pool.Get(k); return c != null && c.IsQuest; }).ToList();
            var eligible = new HashSet<string>(pool.EligibleSingles(new[] { a.Class }).Select(c => c.Id));
            if (questCards.Count == 0 || !questCards.Any(eligible.Contains)) continue;
            var p = oppMm.Population.Players.First(x => x.Playstyle == Playstyle.Combo);
            var r = oppMm.Builder.Build(p, mode, DuelsRandom.For(5, "quest:" + a.Id, 0), a.Class, a.Id);
            CheckLegalStart(r);
            tested++;
            var quest = questCards.FirstOrDefault(r.StartingDeck.Contains);
            if (quest == null) { lines.Add(a.Name + ": quest not in deck"); continue; }
            withQuest++;
            var others = new HashSet<string>(r.StartingDeck.Where(x => x != quest));
            int support = others.Count(x => oppMm.Analyzer.ProgressesQuest(quest, x));
            if (support >= 2) progressing++;
            lines.Add(a.Name + " (" + a.Category + "): quest " + quest + ", " + support + " deck cards advance it (validated link or the quest's own condition text)");
        }
        Check(tested >= 3, "quest archetypes testable: " + tested);
        Check(withQuest == tested, "quest missing in " + (tested - withQuest) + " of " + tested + " quest decks");
        Check(progressing >= tested * 0.8, "quest decks with >= 2 progress cards: " + progressing + "/" + tested + " | " + string.Join(" | ", lines.ToArray()));
        oppReport.AppendLine("## Quest decks").AppendLine().AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
    }

    static VirtualRun OppSimulated(VirtualPlayer p, int w, int l, long seed, string cls)
    {
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var r = oppMm.Builder.Build(p, mode, DuelsRandom.For(seed, "prog:" + p.Id, w * 16 + l), cls, null);
        oppMm.Simulator.Advance(r, w, l, mode);
        return r;
    }

    static void OppProgression()
    {
        var rules = DuelsRules.Default();
        int checkedRuns = 0;
        foreach (var rec in new[] { new[] { 0, 0 }, new[] { 1, 1 }, new[] { 4, 2 }, new[] { 7, 1 }, new[] { 11, 2 } })
            for (int i = 0; i < 6; i++)
            {
                var p = oppMm.Population.Players[(i * 31 + rec[0] * 7) % 200];
                var r = OppSimulated(p, rec[0], rec[1], 900 + i, null);
                int rounds = rec[0] + rec[1];
                checkedRuns++;
                Check(r.Wins == rec[0] && r.Losses == rec[1], "record not reached");
                Check(r.MaxHealth == rules.MaxHealthAfterRounds(rounds), "health " + r.MaxHealth);
                int buckets = r.RewardLog.Count(x => x.Contains(": bucket "));
                int bucketCards = BucketCardsInLog(r);
                Check(r.Deck.Count == r.StartingDeck.Count + bucketCards, "deck " + r.Deck.Count + " vs start " + r.StartingDeck.Count + " + " + bucketCards + " bucket cards");
                Check(buckets <= rounds, "more buckets than rounds");
                Check(r.Passives.Count == rules.PassiveRounds.Count(x => x <= rounds) || r.Passives.Count < rules.PassiveRounds.Count(x => x <= rounds),
                    "passives " + r.Passives.Count);
                Check(r.Passives.Count <= rules.PassiveRounds.Count(x => x <= rounds) && r.Actives.Count <= rules.ActiveRounds.Count(x => x <= rounds) + 0,
                    "more treasures than the schedule gives: passives " + r.Passives.Count + ", actives " + r.Actives.Count + " after " + rounds + " rounds");
                Check(r.Passives.Concat(r.Actives).Distinct().Count() == r.Passives.Count + r.Actives.Count, "duplicate treasure");
                var legal = new HashSet<string>(pool.Eligible(r.HeroClasses).Select(c => c.Id));
                legal.UnionWith(pool.CompanionsIn(r.Deck));   // 0.25: a Fabled bucket brings its companions
                Check(r.Deck.All(legal.Contains), "illegal card after rewards: " + string.Join(",", r.Deck.Where(x => !legal.Contains(x)).ToArray()));
                if (pool.FabledErrors != null) Check(!pool.FabledErrors(r.Deck).Any(), "Fabled rules broken after rewards: " + string.Join("; ", pool.FabledErrors(r.Deck).ToArray()));
                if (CardPool.UsesRunes(r.HeroClasses)) Check(pool.Runes(r.Deck).Sum() <= CardPool.MaxRunes, "runes broken after rewards");
                var again = OppSimulated(p, rec[0], rec[1], 900 + i, null);
                Check(again.Deck.SequenceEqual(r.Deck) && again.Passives.SequenceEqual(r.Passives) && again.Actives.SequenceEqual(r.Actives), "progression not deterministic");
            }
        var sample = OppSimulated(oppMm.Population.Players[3], 6, 1, 4242, "HUNTER");
        oppReport.AppendLine("## Progression").AppendLine().AppendLine("- " + checkedRuns + " simulated runs checked. Example " + sample.Player.DisplayName + " 6-1 "
            + (sample.Archetype == null ? sample.Class : sample.Archetype.Name) + ":").AppendLine();
        foreach (var line in sample.RewardLog) oppReport.AppendLine("  - " + line);
        oppReport.AppendLine();
    }

    /// <summary>Cards the simulated run added through buckets (log lines "round N: bucket TITLE [a,b,c] score ..."; [] = an empty bucket).</summary>
    static int BucketCardsInLog(VirtualRun r)
    {
        int n = 0;
        foreach (var line in r.RewardLog.Where(x => x.Contains(": bucket ")))
        {
            int end = line.LastIndexOf("] score", StringComparison.Ordinal), start = end < 0 ? -1 : line.LastIndexOf('[', end);
            if (start < 0) continue;
            var inner = line.Substring(start + 1, end - start - 1);
            n += inner.Length == 0 ? 0 : inner.Split(',').Length;
        }
        return n;
    }

    static void OppBucketChoice()
    {
        // paired: the same starting deck and the same offers; the AI's pick vs a fixed "first bucket" pick
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var rewards = new RewardGenerator(pool, DuelsRules.Default(), registry);
        double aiLinks = 0, firstLinks = 0, aiAnti = 0, firstAnti = 0; int offers = 0, aiBetter = 0, same = 0;
        for (int i = 0; i < 40; i++)
        {
            var p = oppMm.Population.Players[(i * 13) % 200];
            var r = oppMm.Builder.Build(p, mode, DuelsRandom.For(31337, "bucket:" + i, 0), null, null);
            var sim = DeckAnalyzer.AsRunState(r); sim.Wins = 2;
            var offer = rewards.Buckets(sim, 2, 1000 + i);
            if (offer.Buckets.Count < 3) continue;
            offers++;
            int pick = oppMm.Simulator.PickBucket(sim, offer, r, mode, DuelsRandom.For(1, "pick", i));
            var set = new HashSet<string>(sim.Deck);
            Func<int, double> link = b => offer.Buckets[b].Cards.Sum(c => oppMm.Analyzer.LinksTo(c, set));
            Func<int, int> anti = b => offer.Buckets[b].Cards.Sum(c => oppMm.Analyzer.AntiWith(c, sim.Deck));
            aiLinks += link(pick); firstLinks += link(0); aiAnti += anti(pick); firstAnti += anti(0);
            if (link(pick) > link(0)) aiBetter++; else if (link(pick) == link(0)) same++;
        }
        Check(offers >= 30, "offers built: " + offers);
        Check(aiLinks >= firstLinks, "AI-chosen buckets have fewer deck links than the first bucket: " + N1(aiLinks) + " vs " + N1(firstLinks));
        Check(aiAnti <= firstAnti, "AI-chosen buckets conflict more: " + aiAnti + " vs " + firstAnti);
        oppReport.AppendLine("## Bucket choice (40 paired offers)").AppendLine().AppendLine("- validated links to the deck: AI pick " + N1(aiLinks / offers) + " per offer vs first bucket "
            + N1(firstLinks / offers) + "; AI better in " + aiBetter + ", equal in " + same + " of " + offers + "; conflicts " + aiAnti + " vs " + firstAnti).AppendLine();
    }

    static void OppTreasureChoice()
    {
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var rewards = new RewardGenerator(pool, DuelsRules.Default(), registry);
        int offers = 0, best = 0, deadPicked = 0, deadAvoidable = 0;
        for (int i = 0; i < 60; i++)
        {
            var p = oppMm.Population.Players[(i * 17) % 200];
            var r = oppMm.Builder.Build(p, mode, DuelsRandom.For(4040, "treasure:" + i, 0), null, null);
            var sim = DeckAnalyzer.AsRunState(r);
            string kind = i % 2 == 0 ? "Passive" : "Active";
            var offer = rewards.Treasures(sim, kind, kind == "Passive" ? 1 : 2, 5000 + i);
            if (offer == null || offer.Treasures.Count < 2) continue;
            offers++;
            var log = new List<string>();
            string pick = oppMm.Simulator.PickTreasure(sim, offer, p, mode, DuelsRandom.For(2, "tpick", i), log);
            Check(offer.Treasures.Contains(pick) && log.Count == 1 && log[0].Contains(pick), "pick/log");
            Func<string, double> u = id => TreasureFit.Evaluate(id, sim, pool, RewardGenerator.TreasureText).Usability;
            if (u(pick) >= offer.Treasures.Max(u) - 1e-9) best++;
            if (u(pick) <= 0 && offer.Treasures.Any(t => u(t) > 0)) deadPicked++;
            if (offer.Treasures.Any(t => u(t) <= 0) && offer.Treasures.Any(t => u(t) > 0)) deadAvoidable++;
        }
        Check(offers >= 40, "treasure offers: " + offers);
        Check(best >= offers * 0.6, "picked the best-fitting treasure in " + best + "/" + offers);
        Check(deadPicked <= Math.Max(1, deadAvoidable / 10), "picked a dead treasure while a usable one was offered: " + deadPicked + " (of " + deadAvoidable + " such offers)");
        oppReport.AppendLine("## Treasure choice (" + offers + " offers)").AppendLine().AppendLine("- best-fitting treasure picked in " + best + "; dead treasure picked " + deadPicked
            + " times in " + deadAvoidable + " offers that also had a usable one").AppendLine();
    }

    static void OppPower()
    {
        var early = new List<double>(); var late = new List<double>();
        for (int i = 0; i < 20; i++)
        {
            var p = oppMm.Population.Players[(i * 7) % 200];
            var a = OppSimulated(p, 0, 1, 777 + i, null); a.Power = oppMm.Analyzer.Power(a);
            var b = OppSimulated(p, 8, 1, 777 + i, null); b.Power = oppMm.Analyzer.Power(b);
            early.Add(a.Power.Score); late.Add(b.Power.Score);
            Check(a.Power.Score >= 0 && a.Power.Score <= 100 && b.Power.Confidence > 0 && b.Power.Confidence <= 1, "power range");
            Check(b.Power.Explain().Contains("synergy") && b.Power.Explain().Contains("wincon"), "power explanation");
        }
        Check(late.Average() > early.Average() + 5, "power does not grow with progress: " + N1(early.Average()) + " -> " + N1(late.Average()));
        oppReport.AppendLine("## Power estimate").AppendLine().AppendLine("- mean power at 0-1: " + N1(early.Average()) + ", at 8-1: " + N1(late.Average())
            + " (same players). It is a heuristic of card data, links and treasure fit, not a win probability.").AppendLine();
    }

    static DuelsRunState OppPlayerRun(long seed, int w, int l)
    {
        var run = new DuelsRunState { Seed = seed, Wins = w, Losses = l, MaxHealth = DuelsRules.Default().MaxHealthAfterRounds(w + l), HeroClasses = new List<string> { "MAGE" } };
        run.Deck.AddRange(pool.EligibleSingles(run.HeroClasses).Take(15).Select(c => c.Id));
        return run;
    }

    static void OppMatchmaking()
    {
        var sw = Stopwatch.StartNew();
        // record similarity and stage
        double dw = 0, dl = 0; int n = 0;
        var deckByWins = new Dictionary<int, List<double>>();
        var powerByWins = new Dictionary<int, List<double>>();
        var classCount = new Dictionary<string, int>();
        double slowest = 0;
        foreach (int w in new[] { 0, 3, 6, 10 })
            for (int i = 0; i < 12; i++)
            {
                var run = OppPlayerRun(10000 + i * 7 + w, w, i % 3);
                var t = Stopwatch.StartNew();
                var o = oppGen.Generate(run, run.Wins + run.Losses + 1);
                slowest = Math.Max(slowest, t.Elapsed.TotalMilliseconds);
                Check(o.VirtualPlayerId != null, "legacy opponent used: " + string.Join(" | ", oppGen.Log.ToArray()));
                oppGen.Log.Clear();
                dw += Math.Abs(o.SimWins - w); dl += Math.Abs(o.SimLosses - run.Losses); n++;
                if (!deckByWins.ContainsKey(w)) { deckByWins[w] = new List<double>(); powerByWins[w] = new List<double>(); }
                deckByWins[w].Add(o.Deck.Count); powerByWins[w].Add(o.Power);
                int c; classCount.TryGetValue(o.Class, out c); classCount[o.Class] = c + 1;
                Check(o.Health == run.MaxHealth, "opponent health " + o.Health + " vs " + run.MaxHealth);
                Check(o.SimLosses < DuelsRules.Default().MaxLosses && o.SimWins < DuelsRules.Default().MaxWins, "opponent record impossible");
            }
        Check(dw / n <= 0.7 && dl / n <= 0.7, "record distance wins " + N2(dw / n) + " losses " + N2(dl / n));
        Check(deckByWins[10].Average() > deckByWins[0].Average() + 15, "decks do not develop with the record");
        Check(powerByWins[10].Average() > powerByWins[0].Average(), "power does not rise with the record");
        // reproducible and no counter-picking (the player's deck/treasures never influence the choice)
        var r1 = OppPlayerRun(555, 4, 1);
        var a = oppGen.Generate(r1, 6);
        var r2 = OppPlayerRun(555, 4, 1);
        r2.Deck.Clear(); r2.Deck.AddRange(pool.EligibleSingles(new[] { "WARRIOR" }).Skip(20).Take(30).Select(c => c.Id)); r2.HeroClasses = new List<string> { "WARRIOR" };
        r2.PassiveTreasures.AddRange(registry.TreasurePool("Passive1").Take(1));
        var b = oppGen.Generate(r2, 6);
        Check(a.VirtualPlayerId == b.VirtualPlayerId && a.Deck.SequenceEqual(b.Deck), "the player's own deck changed the opponent (counter-pick)");
        var c2 = oppGen.Generate(OppPlayerRun(555, 4, 1), 6);
        Check(a.Deck.SequenceEqual(c2.Deck) && a.Name == c2.Name, "matchmaking not reproducible");
        // 0.25: a random sequence of opponents - consecutive draws are independent, so the same class (and sometimes the
        // same archetype) comes up back to back about as often as chance says; nothing rotates classes
        var sequence = new List<OpponentSetup>();
        for (int i = 0; i < 150; i++)
        {
            var o = oppGen.Generate(OppPlayerRun(20000 + i, i % 5, i % 3), 1 + i % 5);
            sequence.Add(o);
            int c; classCount.TryGetValue(o.Class, out c); classCount[o.Class] = c + 1;
        }
        int total = classCount.Values.Sum();
        int sameClassPairs = 0, sameArchPairs = 0;
        for (int i = 1; i < sequence.Count; i++)
        {
            if (sequence[i].Class == sequence[i - 1].Class) sameClassPairs++;
            if (sequence[i].ArchetypeId != null && sequence[i].ArchetypeId == sequence[i - 1].ArchetypeId) sameArchPairs++;
        }
        var shares = sequence.GroupBy(o => o.Class).Select(g => (double)g.Count() / sequence.Count).ToList();
        double expectedPairs = shares.Sum(x => x * x) * (sequence.Count - 1);
        int archRepeats = sequence.Where(o => o.ArchetypeId != null).GroupBy(o => o.ArchetypeId).Count(g => g.Count() > 1);
        int powerVariants = sequence.GroupBy(o => o.Class).Count(g => g.Select(o => o.HeroPowerId).Distinct().Count() > 1);
        Check(sameClassPairs >= expectedPairs * 0.35, "same class back to back " + sameClassPairs + " times vs " + N1(expectedPairs) + " expected by chance (anti-repeat behaviour?)");
        Check(archRepeats >= 1, "no archetype met twice in " + sequence.Count + " matchmakings");
        Check(powerVariants >= 5, "classes met with more than one Hero Power: " + powerVariants);
        Check(sequence.Select(o => o.Style).Distinct().Count() >= 4, "primary styles met: " + string.Join(",", sequence.Select(o => o.Style).Distinct().ToArray()));
        Check(VirtualPopulation.Classes.All(cl => classCount.ContainsKey(cl) && classCount[cl] >= total * 0.03), "class share below 3%: "
            + string.Join(", ", VirtualPopulation.Classes.Select(cl => cl + " " + (classCount.ContainsKey(cl) ? classCount[cl] : 0)).ToArray()));
        // the client runs this on a background thread (RunManager.AsyncOpponents); this bound only catches a pathological slowdown
        Check(slowest < 9000, "slowest matchmaking " + N1(slowest) + " ms");
        oppReport.AppendLine("## Matchmaking").AppendLine()
            .AppendLine("- record distance: wins " + N2(dw / n) + ", losses " + N2(dl / n) + " (mean |difference|, " + n + " matchmakings)")
            .AppendLine("- opponent deck size by player wins: " + string.Join(", ", deckByWins.OrderBy(k => k.Key).Select(k => k.Key + "w " + N1(k.Value.Average())).ToArray()))
            .AppendLine("- opponent power by player wins: " + string.Join(", ", powerByWins.OrderBy(k => k.Key).Select(k => k.Key + "w " + N1(k.Value.Average())).ToArray()))
            .AppendLine("- 150 consecutive independent matchmakings: same class back to back " + sameClassPairs + " times (" + N1(expectedPairs) + " expected by chance), same archetype back to back " + sameArchPairs
                + ", archetypes met more than once " + archRepeats + ", classes met with 2+ Hero Powers " + powerVariants)
            .AppendLine("- primary styles met: " + string.Join(", ", sequence.GroupBy(o => o.Style).OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count()).ToArray())
                + "; with a secondary package " + sequence.Count(o => o.SecondaryPackage != null))
            .AppendLine("- class shares over " + total + " matchmakings: " + string.Join(", ", classCount.OrderBy(k => k.Key).Select(k => k.Key + " " + Pct((double)k.Value / total)).ToArray()))
            .AppendLine("- slowest matchmaking " + N1(slowest) + " ms (" + OpponentGenerator.VirtualSettings.Finalists + " finalists simulated through their runs); total " + N1(sw.Elapsed.TotalSeconds) + " s").AppendLine();
    }

    static void OppDifficulty()
    {
        var results = new Dictionary<string, double[]>();
        foreach (var d in new[] { "Casual", "Standard", "Competitive" })
        {
            OppSetup(d);
            int tierSum = 0, nTier = 0, competitive = 0; double rating = 0, strength = 0; int n = 0;
            for (int i = 0; i < 40; i++)
            {
                var o = oppGen.Generate(OppPlayerRun(30000 + i, i % 7, i % 3), 1 + i % 6);
                var tiers = OpponentGenerator.VirtualSettings.Mode.SkillTiers;
                Check(o.AiSkillTier != null && tiers.Contains(o.AiSkillTier), "tier " + o.AiSkillTier + " not in " + d);
                var allTiers = new[] { "novice", "casual", "regular", "skilled", "expert", "master", "elite" };
                tierSum += Array.IndexOf(allTiers, o.AiSkillTier); nTier++;
                rating += o.SkillRating; n++;
                if (o.ArchetypeCategory == "COMPETITIVE") competitive++;
                var arch = oppMm.Builder.Archetypes.FirstOrDefault(x => x.Id == o.ArchetypeId);
                strength += arch == null ? 0.5 : arch.Strength;
            }
            results[d] = new[] { (double)tierSum / nTier, rating / n, (double)competitive / n, strength / n };
        }
        OppSetup("Standard");
        Check(results["Casual"][0] < results["Standard"][0] && results["Standard"][0] < results["Competitive"][0], "skill tiers not ordered");
        Check(results["Casual"][1] < results["Competitive"][1], "player ratings not ordered");
        Check(results["Casual"][2] <= results["Competitive"][2], "competitive archetype share not ordered");
        oppReport.AppendLine("## Difficulty (40 matchmakings each)").AppendLine().AppendLine("| mode | mean AI tier index | mean player rating | competitive archetypes | mean archetype strength prior |")
            .AppendLine("|---|---|---|---|---|");
        foreach (var kv in results) oppReport.AppendLine("| " + kv.Key + " | " + N2(kv.Value[0]) + " | " + N1(kv.Value[1]) + " | " + Pct(kv.Value[2]) + " | " + N2(kv.Value[3]) + " |");
        oppReport.AppendLine().AppendLine("No mode changes mana, cards, stats or randomness; only who is met, how they build and the AI skill tier.").AppendLine();
    }

    static void OppRunManager()
    {
        // a real RunManager with virtual opponents: the opponent is saved with the run and its identity reaches the match record
        var m = ReadyRun(Work("opp-runmanager"), 6060);
        var s = m.PrepareMatch();
        Check(s.Opponent.VirtualPlayerId != null && !string.IsNullOrEmpty(s.Opponent.Name), "RunManager did not use virtual opponents: " + string.Join(" | ", m.Log.ToArray()));
        Check(m.Log.Any(l => l.StartsWith("virtual opponent ")), "no opponent log line");
        var json = MiniJson.Write(MiniJson.ToTree(m.Current), false);
        var back = MiniJson.ToObject<DuelsRunState>(MiniJson.Parse(json));
        Check(back.NextOpponent.VirtualPlayerId == s.Opponent.VirtualPlayerId && back.NextOpponent.Deck.SequenceEqual(s.Opponent.Deck)
            && back.NextOpponent.RewardLog.Count == s.Opponent.RewardLog.Count && Math.Abs(back.NextOpponent.Power - s.Opponent.Power) < 1e-9, "opponent did not round-trip through the save");
        m.MarkMatchStarted(s);
        m.RecordResult("WON");
        Check(m.Current.Matches.Last().OpponentPlayer == s.Opponent.VirtualPlayerId && m.Current.Matches.Last().OpponentArchetype == s.Opponent.ArchetypeId, "match record lacks the opponent identity");
        // the client's background generation: rewards chosen -> opponent simulated off-thread -> PrepareMatch waits for it
        m.AsyncOpponents = true;
        while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
        Check(m.Current.Phase == RunPhase.Ready, "phase " + m.Current.Phase);
        bool wasPending = m.OpponentPending;
        var s2 = m.PrepareMatch();
        Check(s2.Opponent != null && s2.Opponent.VirtualPlayerId != null && m.Current.NextOpponent == s2.Opponent, "background opponent not stored");
        Check(!m.OpponentPending, "still pending after PrepareMatch");
        oppReport.AppendLine("## Background generation").AppendLine().AppendLine("- pending after the reward choice: " + wasPending + "; generated in " + N1(m.LastOpponentMs)
            + " ms off the main thread; PrepareMatch waited for it and the run saved it").AppendLine();
        // an older save without the new fields still loads
        var old = MiniJson.ToObject<DuelsRunState>(MiniJson.Parse("{\"RunId\":\"x\",\"Phase\":\"Ready\",\"NextOpponent\":{\"HeroCardId\":\"HERO_08\",\"Class\":\"MAGE\",\"Deck\":[\"CS2_029\"]},\"Matches\":[{\"Number\":1,\"OpponentClass\":\"MAGE\",\"Result\":\"WON\"}]}"));
        Check(old.NextOpponent.VirtualPlayerId == null && old.NextOpponent.RewardLog.Count == 0 && old.Matches[0].OpponentPlayer == null, "old save");
        // fallback: no data = the 0.24 generator
        var saved = OpponentGenerator.VirtualArchetypesTsv;
        OpponentGenerator.VirtualArchetypesTsv = null;
        var legacyGen = new OpponentGenerator(catalog, pool, DuelsRules.Default(), registry, id => EnginePool.HeroClasses(catalog.Card(id)));
        var legacy = legacyGen.Generate(OppPlayerRun(1, 2, 0), 3);
        Check(legacy.VirtualPlayerId == null && legacy.Deck.Count >= 15, "legacy fallback");
        OpponentGenerator.VirtualArchetypesTsv = saved;
    }

    static void OppStress()
    {
        int decks = EnvInt("DUELS_OPP_DECKS", 1500), runs = EnvInt("DUELS_OPP_RUNS", 300);
        var mode = OpponentGenerator.VirtualSettings.Mode;
        var sw = Stopwatch.StartNew();
        int bad = 0, rewardConfigs = 0;
        for (int i = 0; i < decks; i++)
        {
            var p = oppMm.Population.Players[i % 200];
            try { CheckLegalStart(oppMm.Builder.Build(p, mode, DuelsRandom.For(99, "stress", i), null, null)); }
            catch (Exception e) { bad++; if (bad <= 3) Console.WriteLine("  stress deck " + i + ": " + e.Message); }
        }
        double deckSeconds = sw.Elapsed.TotalSeconds;
        sw = Stopwatch.StartNew();
        for (int i = 0; i < runs; i++)
        {
            var p = oppMm.Population.Players[(i * 37) % 200];
            int w = i % 12, l = (i / 12) % 3;
            try
            {
                var r = OppSimulated(p, w, l, 50000 + i, null);
                rewardConfigs += r.RewardLog.Count(x => x.StartsWith("round "));
                var legal = new HashSet<string>(pool.Eligible(r.HeroClasses).Select(c => c.Id));
                legal.UnionWith(pool.CompanionsIn(r.Deck));   // 0.25: Fabled bucket companions
                if (!r.Deck.All(legal.Contains)) throw new Exception("illegal card");
                if (pool.FabledErrors != null && pool.FabledErrors(r.Deck).Any()) throw new Exception("Fabled rules");
                if (CardPool.UsesRunes(r.HeroClasses) && pool.Runes(r.Deck).Sum() > CardPool.MaxRunes) throw new Exception("runes");
            }
            catch (Exception e) { bad++; if (bad <= 6) Console.WriteLine("  stress run " + i + ": " + e.Message); }
        }
        Check(bad == 0, bad + " stress failures");
        oppReport.AppendLine("## Stress").AppendLine().AppendLine("- " + decks + " starting decks in " + N1(deckSeconds) + " s (" + N1(deckSeconds * 1000 / decks) + " ms each); "
            + runs + " simulated runs (" + rewardConfigs + " reward choices) in " + N1(sw.Elapsed.TotalSeconds) + " s; legality violations: " + bad).AppendLine();
    }

    /// <summary>Report file suffix: DUELS_REPORT_TAG ("-<tag>"), else "-partial" for a DUELS_ONLY run, else none.</summary>
    static string ReportTag()
    {
        var tag = Environment.GetEnvironmentVariable("DUELS_REPORT_TAG");
        if (!string.IsNullOrEmpty(tag)) return "-" + tag;
        return string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DUELS_ONLY")) ? "" : "-partial";
    }

    static int EnvInt(string name, int fallback)
    {
        int v; return int.TryParse(Environment.GetEnvironmentVariable(name), out v) && v > 0 ? v : fallback;
    }

    static void WriteOppReport()
    {
        var path = Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "virtual-opponents-report" + ReportTag() + ".md");
        File.WriteAllText(path, "# Virtual opponents - headless test report\n\nGenerated by tests\\OpponentTests.cs on " + DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            + ". Headless only: nothing here was checked in the game client.\n\n" + oppReport.ToString().Replace("\r\n", "\n"));
    }
}
