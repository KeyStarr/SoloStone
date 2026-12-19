using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Buckets;
using SoloStoneMods.Duels.Engine;

/// <summary>0.23.1: reward QUALITY tests (not only legality): class relevance, functional synergy, titles matching contents,
/// deck-aware Passive Treasures. The Rogue scenario is the user's saved run of 2026-11-15 (Lilian, Connections, Nerubian
/// Peddler, Unholy Gift + Idols of Elune, Pure Cold; deck ids from current-run.json). Writes docs\hybrid-buckets-rogue-trace.md.</summary>
public static partial class DuelsTests
{
    static DuelsRunState RogueRun()
    {
        var run = new DuelsRunState { HeroCardId = "PVPDR_Hero_Lilian", HeroPowerId = "PVPDR_DMF_Roguep1", SignatureTreasureId = "PVPDR_DMF_Roguet1", Wins = 1, Losses = 2, Seed = 77 };
        run.HeroClasses.Add("ROGUE");
        run.PassiveTreasures.AddRange(new[] { "PVPDR_AV_Passive10", "PVPDR_AV_Passive31" });
        run.ActiveTreasures.Add("PVPDR_SCH_Active61");
        run.Deck.AddRange(new[] { "BE_720", "TIME_039", "TLC_513", "EDR_522", "EDR_528", "CORE_EX1_129", "TLC_518", "CATA_785", "BE_702", "DINO_407", "BE_703", "BE_723",
            "JAIL_504", "CATA_497", "EDR_527", "CAP_407", "CORE_SW_068", "EDR_254", "CORE_UNG_084", "CATA_476", "DINO_435" });
        return run;
    }

    static void RunBucketQualityTests()
    {
        Run("bucket quality: Lilian's Connections / Nerubian Peddler are recognised as hero signals", QHeroSignals, null);
        Run("bucket quality: Rogue run - class cards in most buckets, no superficial or top-heavy packages", QRogueOffers, null);
        Run("bucket quality: titles match contents (the strategy's cards are in the bucket)", QTitles, null);
        Run("bucket quality: keyword traits (Taunt, Lifesteal ...) never form Wildcard buckets; need deck support otherwise", QGeneric, null);
        Run("bucket quality: adversarial decks (no archetype, top-heavy, no draw, two archetypes, few class cards)", QAdversarial, null);
        Run("bucket quality: curated overrides change the classification", QOverride, null);
        Run("passive quality: school/tribe passives with no support are dead and not offered; broad ones stay", QPassives, null);
        Run("passive quality: Idols of Elune is usable with spells; a spell-heavy Rogue sees spell passives", QSpellRogue, null);
        Run("bucket quality: diagnostic trace of the Rogue run (docs\\hybrid-buckets-rogue-trace.md)", QTrace, null);
    }

    static DuelsRunState Copy(DuelsRunState r) { return MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(r)); }

    static void QHeroSignals()
    {
        var p = hb.Profile(RogueRun());
        Check(p.HeroOf("generate") >= 2 && p.HeroOf("cheapminions") >= 2, "Rogue hero signals: " + p.Describe());
    }

    static void QRogueOffers()
    {
        int offers = 0, goodOffers = 0, superficialTotal = 0, topHeavy = 0;
        for (int seed = 1; seed <= 20; seed++)
        {
            var offer = hb.Offer(Copy(RogueRun()), 3, 1000 + seed);
            Check(offer.Count == 3, "offer size " + offer.Count);
            offers++;
            int withClass = offer.Count(p => p.Cards.Any(c => c.Card.Class == "ROGUE"));
            if (withClass >= 2) goodOffers++;
            superficialTotal += offer.Count(p => p.Parts.ContainsKey("superficial") && p.Parts["superficial"] >= 1);
            topHeavy += offer.Count(p => p.Cards.Count(c => c.Card.Cost >= 6) >= 3);
        }
        report_line("     rogue offers: " + goodOffers + "/" + offers + " with >=2 buckets holding Rogue cards; superficial packages " + superficialTotal + "; top-heavy " + topHeavy);
        Check(goodOffers >= offers * 0.7, "class relevance: only " + goodOffers + "/" + offers + " offers have two buckets with Rogue cards");
        Check(superficialTotal <= offers / 4, "superficial packages offered " + superficialTotal + " times");
        Check(topHeavy == 0, "packages of three 6+ cost cards offered");
    }

    static void QTitles()
    {
        foreach (var run in new[] { RogueRun(), HbRun("PVPDR_Hero_Slate", "HUNTER", "PVPDR_YOP_HunterP1", "PVPDR_DMF_Huntert2", "beast", 8, 4), HbRun("PVPDR_Hero_Willow", "WARLOCK", "TB_LEAGUE_REVIVAL_TekahnAIHp", "PVPDR_DMF_Warlockt3", "temporary", 6, 6) })
            for (int seed = 1; seed <= 10; seed++)
                foreach (var p in hb.Offer(Copy(run), 4, 2000 + seed))
                {
                    if (p.Archetype == null || hb.Data.Archetype(p.Archetype) == null) continue;   // support needs, sets, role templates
                    int touching = p.Cards.Count(c => c.Touches(p.Archetype));
                    Check(touching >= 2, p.Title + " (" + p.Category + "): only " + touching + " card(s) of " + p.Archetype + " | " + p.Explain());
                }
    }

    static void QGeneric()
    {
        foreach (var run in new[] { RogueRun(), HbRun("PVPDR_Hero_Turalyon", "PALADIN", "PVPDR_SCH_Paladinp1", "PVPDR_DMF_Paladint1", null, 0, 5) })
            for (int seed = 1; seed <= 15; seed++)
                foreach (var p in hb.Offer(Copy(run), 4, 3000 + seed))
                {
                    var a = p.Archetype == null ? null : hb.Data.Archetype(p.Archetype);
                    if (a == null || !a.Generic || p.Category == "Support") continue;   // Support buckets answer a need ("draw"), not a strategy
                    Check(p.Category != "Wildcard", "generic trait " + a.Id + " as a Wildcard");
                    var prof = hb.Profile(run);
                    Check(prof.DeckOf(a.Id) >= 0.3 || prof.HeroOf(a.Id) >= 1.5, "generic " + a.Id + " bucket without deck support: " + p.Explain());
                }
    }

    static void QAdversarial()
    {
        // no archetype: plain minions only -> still three legal buckets, a Support bucket appears in some offers
        var plain = HbRun("PVPDR_Hero_Turalyon", "PALADIN", "PVPDR_SCH_Paladinp1", "PVPDR_DMF_Paladint1", null, 0, 1);
        int support = 0;
        for (int s = 1; s <= 10; s++) { var o = hb.Offer(Copy(plain), 2, 4000 + s); Check(o.Count == 3, "no-archetype offer " + o.Count); support += o.Count(p => p.Category == "Support"); }
        Check(support > 0, "no Support bucket for a deck without strategy");
        // top-heavy deck: cheap or curve cards are offered
        var heavy = new DuelsRunState(); heavy.HeroClasses.Add("WARRIOR"); heavy.Wins = 2;
        heavy.Deck.AddRange(hb.Eligible(heavy).Where(m => m.Card.Cost >= 6).OrderBy(m => m.Id).Take(15).Select(m => m.Id));
        int cheap = 0;
        for (int s = 1; s <= 10; s++) cheap += hb.Offer(Copy(heavy), 2, 4100 + s).Count(p => p.Cards.Average(c => (double)c.Card.Cost) <= 4);
        Check(cheap >= 5, "top-heavy deck got cheap/curve buckets only " + cheap + " times in 10 offers");
        // no card draw: a draw-providing bucket appears in some offers
        var nodraw = HbRun("PVPDR_Hero_Fireheart", "SHAMAN", "PVPDR_SCH_Shamanp1", "PVPDR_DMF_Shamant1", "overload", 8, 2);
        nodraw.Deck.RemoveAll(id => hb.Index().First(m => m.Id == id).Roles.Contains("draw"));
        int draw = 0;
        for (int s = 1; s <= 10; s++) draw += hb.Offer(Copy(nodraw), 2, 4200 + s).Count(p => p.Cards.Any(c => c.Roles.Contains("draw")));
        Check(draw > 0, "no draw offered to a deck without draw");
        // two competing archetypes: both strategies are offered across seeds
        var two = HbRun("PVPDR_Hero_Willow", "WARLOCK", "PVPDR_SCH_Warlockp2", "PVPDR_022", "demon", 5, 4);
        foreach (var m in hb.Eligible(two).Where(m => m.Touches("discard") && !two.Deck.Contains(m.Id)).OrderBy(m => m.Id).Take(5)) two.Deck.Add(m.Id);
        var seen = new HashSet<string>();
        for (int s = 1; s <= 12; s++) foreach (var p in hb.Offer(Copy(two), 4, 4300 + s)) if (p.Archetype != null) seen.Add(p.Archetype);
        Check(seen.Contains("demon") && seen.Contains("discard"), "competing archetypes offered: " + string.Join(",", seen.ToArray()));
        // a class with few eligible class cards (Death Knight runes) still gets three buckets
        var dk = new DuelsRunState(); dk.HeroClasses.Add("DEATHKNIGHT"); dk.Wins = 3;
        foreach (var m in hb.Eligible(dk).Where(m => m.Card.Class == "DEATHKNIGHT" && m.Card.RuneBlood >= 2).Take(4)) if (pool.FitsRunes(dk.Deck, m.Id)) dk.Deck.Add(m.Id);
        Check(hb.Offer(Copy(dk), 3, 4400).Count == 3, "rune-restricted Death Knight offer");
    }

    static void QOverride()
    {
        var target = hb.Index().First(m => m.Card.Type == "MINION" && !m.Archetypes.Contains("demon") && m.Card.Class == "NEUTRAL");
        var data = BucketData.Load(name => name == "card-overrides.tsv" ? "cardId\tadd_archetypes\tremove_archetypes\tadd_roles\tremove_roles\texclude\n" + target.Id + "\tdemon\t\tpayoff\t\tno\n"
            : File.ReadAllText(Path.Combine(Path.Combine(dataDir, "buckets"), name)), null);
        var gen = new HybridBucketGenerator(pool, data, DuelsRules.Default()) { CardText = hb.CardText };
        var m2 = gen.Index().First(m => m.Id == target.Id);
        Check(m2.Archetypes.Contains("demon") && m2.Roles.Contains("payoff"), "override not applied");
    }

    static void QPassives()
    {
        var run = RogueRun();
        Func<string, TreasureFitResult> fit = id => TreasureFit.Evaluate(id, run, pool, RewardGenerator.TreasureText);
        Check(fit(FinalTreasures.CorruptedFelstone).Dead, "Corrupted Felstone not dead for a Rogue without Fel spells: " + fit(FinalTreasures.CorruptedFelstone).Explain);
        Check(fit(FinalTreasures.SpreadingSaplings).Dead, "Spreading Saplings not dead without Nature spells: " + fit(FinalTreasures.SpreadingSaplings).Explain);
        foreach (var broad in new[] { TreasureContent.BattleStance, FinalTreasures.RocketBackpacks, TreasureContent.SmallBackpacks, FinalTreasures.UnholyGift })
            Check(!fit(broad).Dead, "broad passive " + broad + " marked dead: " + fit(broad).Explain);
        Check(!fit(TreasureContent.PureCold).Dead, "Pure Cold (an effect that freezes) treated as needing Freeze");
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        int dead = 0;
        foreach (var pool2 in new[] { 1, 3 })
            for (int seed = 1; seed <= 40; seed++)
            {
                var offer = gen.Treasures(Copy(run), "Passive", pool2, 5000 + seed);
                Check(offer != null && offer.Treasures.Count == 3, "passive offer size");
                dead += offer.Treasures.Count(id => fit(id).Dead);
            }
        Check(dead == 0, dead + " dead passives offered to the Rogue in 80 offers");
        var lines = gen.LastFits.Select(f => f.Id + " " + f.Usability.ToString("0.0") + " (" + f.Explain + ")").Take(6).ToArray();
        report_line("     rogue passive fits (last offer, first 6): " + string.Join(" | ", lines));
    }

    static void QSpellRogue()
    {
        var run = RogueRun();
        var spells = hb.Eligible(run).Where(m => m.Card.Type == "SPELL" && m.Card.Class == "ROGUE").Take(10).Select(m => m.Id).ToList();
        run.Deck.AddRange(spells);
        var f = TreasureFit.Evaluate(FinalTreasures3.IdolsOfElune, run, pool, RewardGenerator.TreasureText);
        Check(!f.Dead && f.Usability >= 1.0, "Idols of Elune usability " + f.Usability + " (" + f.Explain + ")");
        var empty = new DuelsRunState(); empty.HeroClasses.Add("ROGUE");
        Check(TreasureFit.Evaluate(FinalTreasures3.IdolsOfElune, empty, pool, RewardGenerator.TreasureText).Dead, "Idols of Elune usable with no spells");
    }

    static void QTrace()
    {
        var run = RogueRun();
        var sb = new StringBuilder();
        sb.AppendLine("# Hybrid Buckets 1.1 - diagnostic trace of the user's Rogue run (saved run of 2026-11-15)");
        sb.AppendLine();
        sb.AppendLine("Hero Lilian (ROGUE), Hero Power Connections `PVPDR_DMF_Roguep1`, Signature Nerubian Peddler `PVPDR_DMF_Roguet1`, passives Unholy Gift + Idols of Elune, active Pure Cold; 21 deck cards; 1-2.");
        sb.AppendLine();
        sb.AppendLine("Profile: " + hb.Profile(run).Describe());
        for (int seed = 1; seed <= 3; seed++)
        {
            sb.AppendLine(); sb.AppendLine("## Offer, seed " + seed);
            foreach (var p in hb.Offer(Copy(run), 3, 1000 + seed))
            {
                sb.AppendLine("- **" + p.Title + "** [" + p.Category + "] class cards " + p.Cards.Count(c => c.Card.Class == "ROGUE") + ", score " + p.Score.ToString("0.00"));
                sb.AppendLine("  - components: " + string.Join(", ", p.Parts.Select(k => k.Key + " " + k.Value.ToString("0.00")).ToArray()));
                foreach (var c in p.Cards) sb.AppendLine("  - `" + c.Id + "` " + c.Card.Name + " (" + c.Card.Class + ", " + c.Card.Cost + " mana; " + string.Join("/", c.AllArchetypes.ToArray()) + ")");
            }
        }
        sb.AppendLine(); sb.AppendLine("## Passive Treasure fit (Pool 1 and Pool 2 candidates)");
        foreach (var id in registry.TreasurePool("Passive1").Concat(registry.TreasurePool("Passive2")).Where(registry.IsPlayable))
        {
            var f = TreasureFit.Evaluate(id, run, pool, RewardGenerator.TreasureText);
            sb.AppendLine("- `" + id + "` " + catalog.Card(id).Name + ": usability " + f.Usability.ToString("0.0") + (f.Dead ? " **DEAD - not offered**" : "") + " - " + f.Explain);
        }
        File.WriteAllText(Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "hybrid-buckets-rogue-trace.md"), sb.ToString());
    }
}
