using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Buckets;
using SoloStoneMods.Duels.Engine;

/// <summary>
/// 0.24: validated synergy links in Hybrid Buckets (research v7, tools\synergy). Scenario decks are the cards the dated
/// sources name for each archetype (resolved to engine ids, Duels-legal for the class); they are NOT complete historical
/// decklists. Tests: data integrity, A/B/C offer shape, legality and runes, that links raise deck relevance against a
/// generator without links (paired seeds), that weak decks get support without guaranteed perfect buckets, anti-synergy,
/// and that decks with offered cards play to the end. Writes docs\synergy-bucket-scenarios.md.
/// </summary>
public static partial class DuelsTests
{
    static readonly string[,] SynergyScenarios =
    {
        { "Quest Hunter (Esho)", "HUNTER", "CORE_UNG_912 TLC_102 TLC_110 TLC_242 TLC_366 TLC_603 TLC_827 TLC_828 JAIL_831 JAIL_877 JAIL_878" },
        { "Quest Priest", "PRIEST", "CAP_801 CAP_802 CORE_BAR_311 EDR_970 JAIL_912 BE_220 BE_221 BE_223 CAP_804 CAP_806 EDR_856" },
        { "Dragon Hunter (Vyranoth)", "HUNTER", "CATA_213 CATA_550 CATA_551 CATA_552 CATA_553 TIME_045" },
        { "Aviana Priest", "PRIEST", "EDR_895 FIR_959 TIME_003 TIME_037 TIME_064 TIME_890" },
        { "Summoner Mage", "MAGE", "BE_259 END_025 JAIL_122 JAIL_319 BE_251 BE_252 CORE_DAL_575" },
        { "Herald DK (Y'Shaarj)", "DEATHKNIGHT", "BE_283 BE_287 BE_298 BE_781 BE_784 CATA_156 CATA_780 CORE_RLK_066 EDR_817 RLK_503 CATA_467 CORE_EDR_002 CORE_NEW1_020 JAIL_441 JAIL_446 JAIL_454" },
        { "Experimental Rogue (Larva N'Zoth)", "ROGUE", "BE_017 BE_541 BE_703 BE_721 BE_861 EDR_523 FIR_919 BE_723 BE_725 JAIL_850" },
        { "Hybrid Herald Shaman", "SHAMAN", "BE_303 CATA_210 CORE_EX1_246 CORE_EX1_259 CORE_GIL_531 CORE_LOOT_373 JAIL_800 TLC_100 CATA_153 CATA_497 CATA_561 CORE_UNG_809 CORE_WC_042 DINO_411 EDR_000 FIR_959 JAIL_462 JAIL_802 TIME_209" },
        { "Herald Rogue", "ROGUE", "CAP_003 CATA_158 CATA_201 CORE_BT_701 CORE_CS2_072 CORE_DMF_511 CORE_SW_072 CORE_UNG_205 DINO_407 EDR_528 TIME_039 TIME_711 TIME_770 TIME_875 TLC_515 TLC_522" },
    };

    static void RunSynergyBucketTests()
    {
        Run("synergy links: data loads; every link is two different Duels-pool cards; engine-confirmed links present", SynData, null);
        Run("synergy buckets: archetype scenarios - 3x3 legal distinct cards, runes, A/B/C directions, offers < 500 ms", SynScenarios, null);
        Run("synergy buckets: links raise deck relevance vs the same generator without links (paired seeds)", SynLinksMatter, null);
        Run("synergy buckets: weak decks get support but no guaranteed perfect offers", SynNotForced, null);
        Run("synergy buckets: anti-synergy (deck rule 'no minions') lowers conflicting offers", SynAnti, null);
        Run("synergy buckets: scenario decks with offered cards play to the end (no crash, no frozen turn)", SynPlays, null);
    }

    static DuelsRunState SynRun(string cls, string ids, int wins, long seed)
    {
        var hero = catalog.Heroes.FirstOrDefault(h => h.Powers.Count > 0 && catalog.Card(h.HeroCardId) != null && EnginePool.HeroClasses(catalog.Card(h.HeroCardId)).Contains(cls));
        var run = new DuelsRunState { HeroCardId = hero == null ? null : hero.HeroCardId, HeroPowerId = hero == null ? null : hero.Powers[0],
            SignatureTreasureId = hero == null || hero.Treasures.Count == 0 ? null : hero.Treasures[0], Wins = wins, Seed = seed };
        run.HeroClasses.Add(cls);
        var eligible = new HashSet<string>(hb.Eligible(run).Select(m => m.Id), StringComparer.Ordinal);
        bool runes = CardPool.UsesRunes(run.HeroClasses);
        foreach (var id in ids.Split(' '))
            if (eligible.Contains(id) && !run.Deck.Contains(id) && (!runes || pool.FitsRunes(run.Deck, id))) run.Deck.Add(id);
        // pad to 15 with vanilla neutral minions (no archetype), as a starting deck would
        foreach (var m in hb.Eligible(run).Where(m => m.Card.Class == "NEUTRAL" && m.Card.Type == "MINION" && m.Archetypes.Count == 0 && m.Payoffs.Count == 0).OrderBy(m => m.Id, StringComparer.Ordinal))
        { if (run.Deck.Count >= 15) break; if (!run.Deck.Contains(m.Id) && (!runes || pool.FitsRunes(run.Deck, m.Id))) run.Deck.Add(m.Id); }
        return run;
    }

    static bool Linked(HybridBucketGenerator g, DuelsRunState run, string cardId)
    {
        List<BucketData.Link> links;
        if (!g.Data.LinksByCard.TryGetValue(cardId, out links)) return false;
        var deck = new HashSet<string>(run.Deck);
        return links.Any(l => (l.Enabler == cardId && deck.Contains(l.Payoff)) || (l.Payoff == cardId && deck.Contains(l.Enabler)));
    }

    static void SynData()
    {
        Check(hb.Data.LinkCount > 3000, "links loaded: " + hb.Data.LinkCount);
        var all = hb.Data.LinksByCard.Values.SelectMany(l => l).Distinct().ToList();
        Check(all.All(l => l.Enabler != l.Payoff), "self link");
        Check(all.All(l => pool.Get(l.Enabler) != null && pool.Get(l.Payoff) != null), "link card outside the Duels pool");
        Check(all.Count(l => l.Level == 1) > 100, "engine-confirmed links: " + all.Count(l => l.Level == 1));
        Check(all.All(l => l.Level == 1 || l.Level == 2), "unknown evidence level");
        Check(hb.Data.AntiRules.Count + hb.Data.AntiPairs.Count > 0, "no anti-synergy data");
        report_line("     synergy data: " + hb.Data.LinkCount + " links (" + all.Count(l => l.Level == 1) + " engine-confirmed), anti rules " + hb.Data.AntiRules.Count + ", anti pairs " + hb.Data.AntiPairs.Count / 2);
    }

    static void SynScenarios()
    {
        var doc = new StringBuilder();
        doc.AppendLine("# Synergy bucket scenarios (Duels 0.24, generated by tests\\SynergyBucketTests.cs)");
        doc.AppendLine();
        doc.AppendLine("Scenario decks = the cards dated sources name for the archetype (engine ids, Duels-legal), padded with vanilla neutrals. Not complete historical decklists. `links` = cards in the bucket with a validated link to the deck.");
        long worstMs = 0;
        for (int s = 0; s < SynergyScenarios.GetLength(0); s++)
        {
            string name = SynergyScenarios[s, 0], cls = SynergyScenarios[s, 1], ids = SynergyScenarios[s, 2];
            doc.AppendLine(); doc.AppendLine("## " + name + " (" + cls + ")");
            for (int seed = 1; seed <= 6; seed++)
            {
                var run = SynRun(cls, ids, seed % 4, 9000 + seed);
                Check(run.Deck.Count >= 10, name + ": deck too small " + run.Deck.Count);
                var sw = Stopwatch.StartNew();
                HybridBucketGenerator.Use22 = false;   // the A/B/C directions are the 0.25 generator's (0.33: testsuckets22 for the new one)
                List<Package> offer; try { offer = hb.Offer(run, seed, 9000 + seed); } finally { HybridBucketGenerator.Use22 = true; }
                worstMs = Math.Max(worstMs, sw.ElapsedMilliseconds);
                Check(offer.Count == 3, name + ": " + offer.Count + " buckets");
                Check(offer.SelectMany(p => p.CardIds).Distinct().Count() == offer.Sum(p => p.CardIds.Count), name + ": duplicate card in an offer");
                var ordinary = offer.Where(p => p.Category != HybridBucketGenerator.FabledCategory && p.Category != HybridBucketGenerator.EmptyCategory).ToList();
                Check(ordinary.Count >= 1, name + ": no ordinary bucket");
                foreach (var p in ordinary) CheckPackage(p, run, name);
                if (CardPool.UsesRunes(run.HeroClasses))
                    foreach (var p in ordinary) Check(pool.FitsRunes(run.Deck.Concat(p.Cards.Take(2).Select(c => c.Id)).ToList(), p.Cards[2].Id), name + ": package breaks the runes");
                string[][] groups = { HybridBucketGenerator.ChoiceA, HybridBucketGenerator.ChoiceB, HybridBucketGenerator.ChoiceC };
                foreach (var p in ordinary)
                {
                    double fb; bool fallback = p.Parts.TryGetValue("groupFallback", out fb) || p.Parts.ContainsKey("fallback");
                    int choice = (int)p.Parts["choice"];
                    Check(fallback || groups[choice].Contains(p.Category), name + ": choice " + "ABC"[choice] + " is " + p.Category);
                }
                Check(ordinary.Select(p => (int)p.Parts["choice"]).Distinct().Count() == ordinary.Count, name + ": two buckets of one direction");
                if (seed <= 2)
                    foreach (var p in ordinary)
                        doc.AppendLine("- seed " + seed + " **" + "ABC"[(int)p.Parts["choice"]] + "** " + p.Category + "/" + (p.Archetype ?? "-") + ": "
                            + string.Join(", ", p.Cards.Select(c => c.Card.Name + (Linked(hb, run, c.Id) ? " (linked)" : "")).ToArray()));
            }
        }
        Check(worstMs < 500, "slowest offer " + worstMs + " ms");
        File.WriteAllText(Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "synergy-bucket-scenarios.md"), doc.ToString());
        report_line("     synergy scenarios: " + SynergyScenarios.GetLength(0) + " archetypes x 6 seeds, slowest offer " + worstMs + " ms; docs\\synergy-bucket-scenarios.md");
    }

    /// <summary>Paired comparison: same runs, same seeds, the generator with and without the link data.</summary>
    static void SynLinksMatter()
    {
        var noLinks = RewardGenerator.HybridFactory(pool, DuelsRules.Default());
        noLinks.Data.LinksByCard.Clear(); noLinks.Data.AntiPairs.Clear(); noLinks.Data.AntiRules.Clear();
        int with = 0, without = 0, offers = 0;
        for (int s = 0; s < SynergyScenarios.GetLength(0); s++)
            for (int seed = 1; seed <= 8; seed++)
            {
                var r1 = SynRun(SynergyScenarios[s, 1], SynergyScenarios[s, 2], seed % 4, 7000 + seed);
                var r2 = SynRun(SynergyScenarios[s, 1], SynergyScenarios[s, 2], seed % 4, 7000 + seed);
                with += hb.Offer(r1, seed, 7000 + seed).SelectMany(p => p.Cards).Count(c => Linked(hb, r1, c.Id));
                without += noLinks.Offer(r2, seed, 7000 + seed).SelectMany(p => p.Cards).Count(c => Linked(hb, r2, c.Id));
                offers++;
            }
        report_line("     links matter: linked cards per offer " + (with / (double)offers).ToString("0.00") + " with links vs " + (without / (double)offers).ToString("0.00") + " without (" + offers + " paired offers)");
        Check(with > without, "links did not raise deck relevance: " + with + " vs " + without);
    }

    static void SynNotForced()
    {
        int offers = 0, anyLinked = 0, allLinked = 0;
        for (int s = 0; s < SynergyScenarios.GetLength(0); s++)
            for (int seed = 1; seed <= 6; seed++)
            {
                var run = SynRun(SynergyScenarios[s, 1], SynergyScenarios[s, 2], 1, 5000 + seed);
                var offer = hb.Offer(run, seed, 5000 + seed);
                int linkedBuckets = offer.Count(p => p.Cards.Any(c => Linked(hb, run, c.Id)));
                offers++; if (linkedBuckets > 0) anyLinked++; if (linkedBuckets == 3) allLinked++;
            }
        report_line("     support without forcing: offers with >=1 linked bucket " + anyLinked + "/" + offers + ", with all 3 linked " + allLinked + "/" + offers);
        Check(anyLinked * 2 >= offers, "too few offers support the archetype: " + anyLinked + "/" + offers);
        Check(allLinked < offers, "every offer is fully linked (forced)");
    }

    static void SynAnti()
    {
        // a card whose text needs a deck without minions (from data\buckets\anti-synergies.tsv)
        var rule = hb.Data.AntiRules.FirstOrDefault(kv => kv.Value == "*MINION*" && pool.Get(kv.Key) != null && pool.Get(kv.Key).Class != "NEUTRAL");
        if (rule.Key == null) { report_line("     anti: no 'no minions' card in the pool; skipped"); return; }
        string cls = pool.Get(rule.Key).Class;
        int minionsWith = 0, minionsWithout = 0, cards = 0;
        for (int seed = 1; seed <= 10; seed++)
        {
            var baseRun = SynRun(cls, "", 1, 3000 + seed);
            baseRun.Deck.RemoveAll(id => pool.Get(id) != null && pool.Get(id).Type == "MINION");
            foreach (var m in hb.Eligible(baseRun).Where(m => m.Card.Type == "SPELL" && m.Card.Class == cls).OrderBy(m => m.Id, StringComparer.Ordinal).Take(12)) baseRun.Deck.Add(m.Id);
            var a = Copy(baseRun); a.Deck.Add(rule.Key);
            var b = Copy(baseRun);
            minionsWith += hb.Offer(a, seed, 3000 + seed).SelectMany(p => p.Cards).Count(c => c.Card.Type == "MINION");
            minionsWithout += hb.Offer(b, seed, 3000 + seed).SelectMany(p => p.Cards).Count(c => c.Card.Type == "MINION");
            cards += 9;
        }
        report_line("     anti: " + pool.Get(rule.Key).Name + " in a spell deck: offered minions " + minionsWith + "/" + cards + " vs " + minionsWithout + "/" + cards + " without it");
        Check(minionsWith < minionsWithout, "anti-synergy did not lower minion offers: " + minionsWith + " vs " + minionsWithout);
    }

    static void SynPlays()
    {
        for (int s = 0; s < SynergyScenarios.GetLength(0); s++)
        {
            string cls = SynergyScenarios[s, 1];
            var run = SynRun(cls, SynergyScenarios[s, 2], 2, 11);
            var offer = hb.Offer(run, 2, 11);
            var deck = run.Deck.Concat(offer.SelectMany(p => p.Cards).Select(c => c.Id)).ToList();
            CardClass hc; Enum.TryParse(cls, out hc);
            var cfg = new GameConfig { StartPlayer = 1, Player1HeroClass = hc, Player2HeroClass = CardClass.WARRIOR, FillDecks = false, Shuffle = true, SkipMulligan = true,
                History = false, Logging = false, RandomSeed = 100 + s, FormatType = FormatType.FT_WILD,
                Player1Deck = Enumerable.Range(0, 30).Select(i => Cards.FromId(deck[i % deck.Count])).ToList(),
                Player2Deck = Enumerable.Range(0, 30).Select(i => Cards.FromId(filler)).ToList() };
            var g = new Game(cfg);
            g.StartGame();
            var sw = Stopwatch.StartNew();
            string result = PlayRandomMatch(g, 100 + s, 45);
            Check(sw.ElapsedMilliseconds < 60000, SynergyScenarios[s, 0] + ": match took " + sw.ElapsedMilliseconds + " ms");
            Check(result == "WON" || result == "LOST" || result == "TIED", SynergyScenarios[s, 0] + ": result " + result);
        }
        report_line("     scenario decks + offered cards: " + SynergyScenarios.GetLength(0) + " random-play matches finished");
    }
}
