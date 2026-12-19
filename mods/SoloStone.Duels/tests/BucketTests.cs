using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Buckets;
using SoloStoneMods.Duels.Engine;

/// <summary>Hybrid Buckets 1.0 tests (engine card data, no client). Writes docs\hybrid-buckets-samples.md (real offers).</summary>
public static partial class DuelsTests
{
    static HybridBucketGenerator hb;

    static void RunBucketTests()
    {
        hb = RewardGenerator.HybridFactory(pool, DuelsRules.Default());
        Run("hybrid buckets: data loads (archetypes, templates, stages, overrides), every label is a client bucket card", HbData, null);
        Run("hybrid buckets: every category builds a legal 3-card package when the pool allows it", HbCategories, null);
        Run("hybrid buckets: legality (class, Standard, implemented, deny list / Rafaam, no Quests, no tokens, no Fabled singles, owned Legendary)", HbLegality, null);
        Run("hybrid buckets: Death Knight packages keep the deck within 3 runes together", HbRunes, null);
        Run("hybrid buckets: synergy scenarios score the matching strategy above an unrelated one", HbSynergy, null);
        Run("hybrid buckets: hero power / signature / passive signals reach the profile", HbSignals, null);
        Run("hybrid buckets: stage weights by wins; Legendary Boom at most once per run and not before 3 wins", HbProgression, null);
        Run("hybrid buckets: a new expansion is picked up from card data alone, and disappears when disabled", HbNewExpansion, null);
        Run("hybrid buckets: custom cards (registered, valid, class, disabled, missing script/identity, duplicates)", HbCustom, null);
        Run("hybrid buckets: offers - three distinct packages of three cards, claimed once, saved without reroll", HbOffers, null);
        Run("hybrid buckets: a pre-1.0 run (no history fields) loads and gets hybrid offers", HbMigration, null);
        Run("hybrid buckets: determinism and performance (no exhaustive combinations)", HbPerformance, null);
        RunBucketQualityTests();   // 0.23.1 (tests\BucketQualityTests.cs)
        RunAutoWinTests();         // DebugToolkit 0.4.0 Auto Win through Duels (tests\AutoWinTests.cs)
        RunSynergyBucketTests();   // 0.24 validated synergy links (tests\SynergyBucketTests.cs)
        Run("treasure audit 0.26: mechanic census and manifest inventory (docs/treasure-audit-raw.md)", TreasureAudit, null);
        RunTreasureOverhaulTests();   // 0.26 treasure eligibility and custom treasures (tests/TreasureOverhaulTests.cs)
        RunActiveTreasureTests();
        RunRewardTests();             // 0.29 reroll, reward ledger, SoloStone progression (tests/RewardTests.cs)     // 0.28 the 24 custom actives (tests/ActiveTreasureTests.cs)
        RunOpponentTests();        // 0.25 virtual opponents (tests\OpponentTests.cs)
        RunOpponentAiTests();      // 0.25 opponent in-match AI (tests\OpponentAiTests.cs)
        Run("hybrid buckets: sample offers for five heroes (docs\\hybrid-buckets-samples.md)", HbSamples, null);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------

    static DuelsRunState HbRun(string hero, string cls, string power, string signature, string arch, int count, int wins)
    {
        var run = new DuelsRunState { HeroCardId = hero, HeroPowerId = power, SignatureTreasureId = signature, Wins = wins, Seed = 4242 };
        run.HeroClasses.Add(cls);
        var eligible = hb.Eligible(run);
        bool runes = CardPool.UsesRunes(run.HeroClasses);
        foreach (var m in eligible.Where(m => arch != null && m.Touches(arch)).OrderBy(m => m.Card.Class == cls ? 0 : 1).ThenBy(m => m.Id, StringComparer.Ordinal))
        { if (run.Deck.Count >= count) break; if (!runes || pool.FitsRunes(run.Deck, m.Id)) run.Deck.Add(m.Id); }
        foreach (var m in eligible.Where(m => !run.Deck.Contains(m.Id) && m.Card.Type == "MINION" && m.Archetypes.Count == 0).OrderBy(m => m.Id, StringComparer.Ordinal))
        { if (run.Deck.Count >= 15) break; if (!runes || pool.FitsRunes(run.Deck, m.Id)) run.Deck.Add(m.Id); }
        return run;
    }

    static void CheckPackage(Package p, DuelsRunState run, string what)
    {
        Check(p != null, what + ": no package");
        Check(p.Cards.Count == 3 && p.Cards.Select(c => c.Id).Distinct().Count() == 3, what + ": not 3 distinct cards");
        var ok = new HashSet<string>(hb.Eligible(run).Select(m => m.Id));
        foreach (var c in p.Cards) Check(ok.Contains(c.Id), what + ": " + c.Id + " not eligible");
        Check(!string.IsNullOrEmpty(p.Label) && catalog.Card(p.Label) != null, what + ": label " + p.Label + " is not a client card");
    }

    // ---- tests ----------------------------------------------------------------------------------------------------------

    static void HbData()
    {
        var d = hb.Data;
        Check(d.Archetypes.Count >= 25 && d.Templates.Count >= 10 && d.SupportTemplates.Count >= 5 && d.Stages.Count == 4, "data counts " + d.Archetypes.Count + "/" + d.Templates.Count + "/" + d.Stages.Count);
        Check(d.Log.Count == 0, "data log: " + string.Join("; ", d.Log.ToArray()));
        foreach (var a in d.Archetypes)
        {
            Check(catalog.Card(a.Label) != null, a.Id + " label " + a.Label);
            foreach (var l in a.ClassLabels.Values) Check(catalog.Card(l) != null, a.Id + " class label " + l);
        }
        foreach (var t in d.Templates.Concat(d.SupportTemplates)) Check(t.Slots.Count == 3 && (t.Label == null || catalog.Card(t.Label) != null), "template " + t.Id);
        Check(d.Overrides.ContainsKey("TIME_005") && d.Overrides["TIME_005"].Exclude, "Rafaam override");
        int described = hb.Index().Count;
        Check(described > 500 && hb.Index().Count(m => m.Archetypes.Count > 0) > described / 2, "index " + described);
    }

    static void HbCategories()
    {
        var run = HbRun("PVPDR_Hero_Willow", "WARLOCK", "TB_LEAGUE_REVIVAL_TekahnAIHp", "PVPDR_DMF_Warlockt3", "temporary", 6, 6);
        var lines = new List<string>();
        foreach (var cat in new[] { "Archetype", "Expansion", "Support", "Core", "LegendaryBoom", "Wildcard", "HeroSynergy" })
        {
            Package p = null;
            for (int s = 1; s <= 8 && p == null; s++) p = hb.BuildCategory(run, cat, 5, s);
            CheckPackage(p, run, cat);
            Check(p.Category == cat, cat + " built as " + p.Category);
            lines.Add(cat + ": " + p.Title);
        }
        report_line("     categories: " + string.Join(" | ", lines.ToArray()));
        // Legendary Boom: its first card is a Legendary and the other two share its strategy
        var lb = hb.BuildCategory(run, "LegendaryBoom", 5, 3);
        Check(lb.Cards[0].Card.IsLegendary && lb.Cards.Skip(1).All(c => c.AllArchetypes.Intersect(lb.Cards[0].AllArchetypes).Any()), "legendary boom coherence: " + lb.Explain());
    }

    static void report_line(string s) { Console.WriteLine(s); }

    static void HbLegality()
    {
        foreach (var cls in new[] { "WARLOCK", "HUNTER", "PALADIN", "DEATHKNIGHT", "MAGE" })
        {
            var run = new DuelsRunState(); run.HeroClasses.Add(cls); run.Wins = 7;
            var el = hb.Eligible(run);
            Check(el.All(m => m.Card.Class == "NEUTRAL" || m.Card.Class == cls || m.Card.AllowedFor.Contains(cls)), cls + ": off-class card");
            Check(el.All(m => m.Card.Collectible && m.Card.Implemented && m.Card.StandardLegal), cls + ": token/unimplemented/Wild card");
            Check(el.All(m => !pool.Format.Deny.Contains(m.Id) && m.Id != "TIME_005"), cls + ": denied card (Rafaam)");
            Check(el.All(m => !m.Card.IsQuest), cls + ": Quest in buckets");
            var singles = new HashSet<string>(pool.EligibleSingles(run.HeroClasses).Select(c => c.Id));
            Check(el.All(m => singles.Contains(m.Id)), cls + ": not a Duels single (Fabled)");
            for (int s = 0; s < 6; s++)
                foreach (var p in hb.Offer(MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(run)), 3, 100 + s))
                    foreach (var c in p.Cards) Check(c.Id != "TIME_005" && !c.Card.IsQuest, "offered " + c.Id);
        }
        // an owned Legendary is not offered again
        var r2 = new DuelsRunState(); r2.HeroClasses.Add("WARLOCK");
        var leg = hb.Eligible(r2).First(m => m.Card.IsLegendary);
        r2.Deck.Add(leg.Id);
        Check(!hb.Eligible(r2).Any(m => m.Id == leg.Id), "owned legendary still eligible");
    }

    static void HbRunes()
    {
        var run = new DuelsRunState(); run.HeroClasses.Add("DEATHKNIGHT"); run.Wins = 4;
        var single = hb.Eligible(run).Where(m => m.Card.Class == "DEATHKNIGHT").Take(6).ToList();
        foreach (var m in single) if (pool.FitsRunes(run.Deck, m.Id)) run.Deck.Add(m.Id);
        for (int round = 1; round <= 8; round++)
        {
            var offer = hb.Offer(run, round, 900 + round);
            Check(offer.Count > 0, "no package at round " + round);
            foreach (var p in offer) Check(pool.Runes(run.Deck.Concat(p.Cards.Select(c => c.Id)).ToList()).Sum() <= 3, "package breaks the runes: " + p.Explain());
            run.Deck.AddRange(offer[0].Cards.Select(c => c.Id));
        }
    }

    static void HbSynergy()
    {
        var scenarios = new[]
        {
            new { Hero = "PVPDR_Hero_Willow", Cls = "WARLOCK", Power = "TB_LEAGUE_REVIVAL_TekahnAIHp", Sig = "PVPDR_DMF_Warlockt3", Arch = "temporary" },
            new { Hero = "PVPDR_Hero_Slate", Cls = "HUNTER", Power = "PVPDR_YOP_HunterP1", Sig = "PVPDR_DMF_Huntert2", Arch = "beast" },
            new { Hero = "PVPDR_Hero_Rattlegore", Cls = "WARRIOR", Power = "PVPDR_SCH_Warriorp1", Sig = "PVPDR_SCH_Warriort1", Arch = "armor" },
            new { Hero = "PVPDR_Hero_Fireheart", Cls = "SHAMAN", Power = "PVPDR_SCH_Shamanp1", Sig = "PVPDR_DMF_Shamant1", Arch = "overload" },
            new { Hero = "PVPDR_Hero_Sai", Cls = "DEATHKNIGHT", Power = "PVPDR_RLK_Sai_HP2", Sig = "PVPDR_Sai_T1", Arch = "corpse" },
            new { Hero = "PVPDR_Hero_Mozaki", Cls = "MAGE", Power = "PVPDR_SCH_Magep3", Sig = "PVPDR_042", Arch = "spelldamage" },
            new { Hero = "PVPDR_Hero_Lilian", Cls = "ROGUE", Power = "PVPDR_SCH_Roguep1", Sig = "PVPDR_DMF_Roguet1", Arch = "combo" },
            new { Hero = "PVPDR_Hero_Illucia", Cls = "PRIEST", Power = "PVPDR_SCH_Priestp1", Sig = "PVPDR_DMF_Priestt1", Arch = "deathrattle" },
            new { Hero = "PVPDR_Hero_Turalyon", Cls = "PALADIN", Power = "PVPDR_SCH_Paladinp1", Sig = "PVPDR_DMF_Paladint1", Arch = "divineshield" },
        };
        var lines = new List<string>();
        foreach (var s in scenarios)
        {
            var run = HbRun(s.Hero, s.Cls, s.Power, s.Sig, s.Arch, 8, 4);
            var match = hb.BuildArchetype(run, s.Arch, "Archetype", 3, 77);
            Check(match != null, s.Cls + ": no " + s.Arch + " package");
            // an unrelated archetype that this class can build, absent from the deck
            var profile = hb.Profile(run);
            var other = hb.Data.Archetypes.Select(a => a.Id).Where(a => a != s.Arch && profile.DeckOf(a) == 0 && profile.HeroOf(a) == 0)
                .Select(a => hb.BuildArchetype(run, a, "Archetype", 3, 77)).Where(p => p != null).OrderByDescending(p => p.Score).FirstOrDefault();
            Check(other != null, s.Cls + ": no unrelated package");
            Check(match.Score > other.Score, s.Cls + ": " + s.Arch + " " + match.Score.ToString("0.00") + " <= " + other.Archetype + " " + other.Score.ToString("0.00") + " || " + match.Explain() + " || " + other.Explain());
            // other strategies stay possible: across seeds the offer is not always only that archetype
            var cats = new HashSet<string>();
            for (int seed = 1; seed <= 6; seed++) foreach (var p in hb.Offer(MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(run)), 3, seed)) cats.Add(p.Archetype ?? p.Category);
            Check(cats.Count >= 3, s.Cls + ": offers collapsed to " + string.Join(",", cats.ToArray()));
            lines.Add(s.Cls + " " + s.Arch + " " + match.Score.ToString("0.0") + " > " + other.Archetype + " " + other.Score.ToString("0.0"));
        }
        report_line("     synergy: " + string.Join(" | ", lines.ToArray()));
    }

    static void HbSignals()
    {
        var willow = new DuelsRunState { HeroPowerId = "TB_LEAGUE_REVIVAL_TekahnAIHp" }; willow.HeroClasses.Add("WARLOCK");
        Check(hb.Profile(willow).HeroOf("temporary") >= 3, "Forbidden Bargain -> temporary " + hb.Profile(willow).HeroOf("temporary"));
        var slate = new DuelsRunState { HeroPowerId = "PVPDR_YOP_HunterP1" }; slate.HeroClasses.Add("HUNTER");
        Check(hb.Profile(slate).HeroOf("beast") > 0, "Savage Instincts -> beast");
        var sai = new DuelsRunState { HeroPowerId = "PVPDR_RLK_Sai_HP2" }; sai.HeroClasses.Add("DEATHKNIGHT");
        Check(hb.Profile(sai).HeroOf("corpse") > 0, "Gathering Storm -> corpse");
        var rattle = new DuelsRunState { HeroPowerId = "PVPDR_SCH_Warriorp1" }; rattle.HeroClasses.Add("WARRIOR");
        Check(hb.Profile(rattle).HeroOf("selfdamage") > 0, "No Guts, No Glory -> self-damage");
        var pas = new DuelsRunState(); pas.HeroClasses.Add("WARRIOR"); pas.PassiveTreasures.Add(FinalTreasures2.AllTogetherNow);
        Check(hb.Profile(pas).HeroOf("battlecry") > 0, "All Together Now passive -> battlecry");
        var sig = new DuelsRunState { SignatureTreasureId = "PVPDR_DMF_Huntert2" }; sig.HeroClasses.Add("HUNTER");
        Check(hb.Profile(sig).HeroOf("beast") > 0, "Stalking Pride signature -> beast");
    }

    static void HbProgression()
    {
        var d = hb.Data;
        Check(d.Stage(0).Name == "early" && d.Stage(2).Name == "early" && d.Stage(3).Name == "mid-early" && d.Stage(6).Name == "mid-late" && d.Stage(9).Name == "late" && d.Stage(11).Name == "late", "stages");
        Check(d.Stage(1).Weights["Core"] > d.Stage(7).Weights["Core"] && d.Stage(7).Weights["HeroSynergy"] > d.Stage(1).Weights["HeroSynergy"] && d.Stage(1).Weights["LegendaryBoom"] == 0, "stage weights");
        var run = HbRun("PVPDR_Hero_Willow", "WARLOCK", "TB_LEAGUE_REVIVAL_TekahnAIHp", "PVPDR_DMF_Warlockt3", "demon", 6, 2);
        Check(hb.BuildCategory(run, "LegendaryBoom", 2, 1) == null, "Legendary Boom before 3 wins");
        run.Wins = 7;
        int booms = 0;
        for (int round = 1; round <= 40; round++) booms += hb.Offer(run, round, 7000 + round).Count(p => p.Category == "LegendaryBoom");
        Check(booms <= 1 && run.LegendaryBoomOffers == booms, "Legendary Boom offered " + booms + " times / recorded " + run.LegendaryBoomOffers);
        Check(hb.BuildCategory(run, "LegendaryBoom", 50, 1) == null || run.LegendaryBoomOffers == 0, "Legendary Boom after its offer");
        report_line("     legendary boom offers in 40 rounds: " + booms);
    }

    static PoolCard Clone(PoolCard c, string set)
    {
        var n = new PoolCard { Id = c.Id, Name = c.Name, Text = c.Text, Class = c.Class, Cost = c.Cost, Type = c.Type, Rarity = c.Rarity, SpellSchool = c.SpellSchool,
            StandardLegal = c.StandardLegal, Implemented = c.Implemented, Collectible = c.Collectible, RuneBlood = c.RuneBlood, RuneFrost = c.RuneFrost, RuneUnholy = c.RuneUnholy, Set = set ?? c.Set, IsQuest = c.IsQuest };
        n.Races.AddRange(c.Races); foreach (var k in c.Keywords) n.Keywords.Add(k); foreach (var a in c.AllowedFor) n.AllowedFor.Add(a);
        return n;
    }

    static void HbNewExpansion()
    {
        // a "future expansion": 20 real implemented Warlock/neutral cards re-labelled to a new set in the card data only
        var moved = new HashSet<string>(pool.All.Where(c => c.Implemented && c.Collectible && c.StandardLegal && (c.Class == "WARLOCK" || c.Class == "NEUTRAL") && !c.IsLegendary)
            .OrderBy(c => c.Id, StringComparer.Ordinal).Where((c, i) => i % 7 == 0).Take(20).Select(c => c.Id));
        var future = new CardPool(pool.All.Select(c => Clone(c, moved.Contains(c.Id) ? "FUTURE_SET" : null)), pool.Format);
        future.RuneCounter = pool.RuneCounter;
        var data = BucketData.Load(name => { var f = Path.Combine(Path.Combine(dataDir, "buckets"), name); return File.Exists(f) ? File.ReadAllText(f) : null; }, null);
        var gen = new HybridBucketGenerator(future, data, DuelsRules.Default()) { CardText = hb.CardText };
        var run = new DuelsRunState(); run.HeroClasses.Add("WARLOCK"); run.Wins = 4;
        bool expansion = false, elsewhere = false;
        for (int s = 1; s <= 40 && !(expansion && elsewhere); s++)
        {
            var p = gen.BuildCategory(run, "Expansion", 3, s);
            if (p != null && p.Archetype == "FUTURE_SET") expansion = true;
            foreach (var q in gen.Offer(MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(run)), 3, s))
                if (q.Category != "Expansion" && q.Cards.Any(c => moved.Contains(c.Id))) elsewhere = true;
        }
        Check(expansion, "the new set never formed an Expansion bucket");
        Check(elsewhere, "the new set's cards never appeared in other categories");
        data.DisabledSets.Add("FUTURE_SET");
        var gen2 = new HybridBucketGenerator(future, data, DuelsRules.Default()) { CardText = hb.CardText };
        Check(!gen2.Eligible(run).Any(m => moved.Contains(m.Id)), "disabled set still eligible");
    }

    static void HbCustom()
    {
        // synthetic custom expansion of real, scripted, client-known engine cards that are NOT in the Duels Standard pool
        var outside = Cards.All.Where(c => c != null && c.Collectible && c.Implemented && c.Class == CardClass.WARLOCK && c.Type == CardType.MINION && (pool.Get(c.Id) == null || !pool.Get(c.Id).StandardLegal))
            .OrderBy(c => c.Id, StringComparer.Ordinal).Take(5).Select(c => c.Id).ToList();
        Check(outside.Count >= 4, "no outside cards for the custom test");
        var unscripted = Cards.All.First(c => c != null && !c.Implemented && c.Collectible).Id;
        string json = "{\"expansions\":[{\"id\":\"test_custom\",\"name\":\"Test\",\"enabled\":true,\"cards\":["
            + string.Join(",", outside.Select(id => "{\"cardId\":\"" + id + "\",\"archetypes\":[\"demon\"],\"roles\":[\"payoff\"],\"mechanics\":[\"summon\"]}").ToArray())
            + ",{\"cardId\":\"" + unscripted + "\",\"archetypes\":[\"demon\"]},{\"cardId\":\"NOT_A_CARD_123\",\"archetypes\":[\"demon\"]},{\"cardId\":\"" + outside[0] + "\",\"archetypes\":[\"demon\"]}]},"
            + "{\"id\":\"off_custom\",\"enabled\":false,\"cards\":[{\"cardId\":\"" + Cards.All.First(c => c != null && c.Collectible && c.Implemented && c.Class == CardClass.WARLOCK && (pool.Get(c.Id) == null || !pool.Get(c.Id).StandardLegal) && !outside.Contains(c.Id)).Id + "\"}]}]}";
        var data = BucketData.Load(name => name == "custom-expansions.json" ? json : File.ReadAllText(Path.Combine(Path.Combine(dataDir, "buckets"), name)), null);
        Check(data.Log.Any(l => l.Contains("registered twice")), "duplicate registration not reported");
        var gen = new HybridBucketGenerator(pool, data, DuelsRules.Default()) { CardText = hb.CardText, ResolveCustom = hb.ResolveCustom };
        var warlock = new DuelsRunState(); warlock.HeroClasses.Add("WARLOCK"); warlock.Wins = 6;
        var custom = gen.Eligible(warlock).Where(m => m.Custom).ToList();
        Check(custom.Count == outside.Count && custom.All(m => m.Archetypes.Contains("demon") && m.Roles.Contains("payoff")), "custom eligible " + custom.Count);
        Check(!custom.Any(m => m.Id == unscripted) && gen.Log.Any(l => l.Contains(unscripted)) && gen.Log.Any(l => l.Contains("NOT_A_CARD_123")), "unscripted / unknown custom card not excluded");
        var p = gen.BuildCategory(warlock, "Custom", 6, 1);
        Check(p != null && p.Cards.All(m => m.Custom) && p.Category == "Custom", "no Custom bucket");
        var hunter = new DuelsRunState(); hunter.HeroClasses.Add("HUNTER");
        Check(!gen.Eligible(hunter).Any(m => m.Custom), "Warlock custom cards offered to a Hunter");
        Check(!hb.Eligible(warlock).Any(m => m.Custom) && hb.BuildCategory(warlock, "Custom", 6, 1) == null, "Custom category without custom content");
    }

    static void HbOffers()
    {
        string folder = Work("hybrid-offers");
        var m = ReadyRun(folder, 8181);
        Check(m.Rewards.Hybrid != null, "hybrid generator not active");
        var s1 = m.PrepareMatch(); m.MarkMatchStarted(s1); m.RecordResult("WON");
        while (m.CurrentOffer != null && m.CurrentOffer.Kind != "Bucket") m.ChooseReward(0);
        var offer = m.CurrentOffer;
        Check(offer != null && offer.Buckets.Count == 3 && offer.Buckets.All(b => b.Cards.Count == 3), "offer shape");
        Check(offer.Buckets.All(b => b.Category != null && b.Category != "Classic"), "classic fallback used: " + string.Join(",", offer.Buckets.Select(b => b.Category).ToArray()));
        Check(offer.Buckets.Select(b => b.Category + ":" + b.Archetype).Distinct().Count() == 3, "three identical strategies");
        Check(offer.Buckets.SelectMany(b => b.Cards).Distinct().Count() == 9, "a card in two buckets");
        // save / reload: the same offer, no reroll
        var again = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        var st = again.LoadCurrent();
        Check(st.PendingOffers[0].Buckets.Select(b => string.Join(",", b.Cards.ToArray())).SequenceEqual(offer.Buckets.Select(b => string.Join(",", b.Cards.ToArray()))), "offer rerolled on load");
        Check(st.BucketHistory.Count >= 3, "bucket history not saved");
        int deck = st.Deck.Count;
        var chosen = st.PendingOffers[0].Buckets[1].Cards.ToList();
        again.ChooseReward(1);
        Check(again.Current.Deck.Count == deck + 3 && chosen.All(again.Current.Deck.Contains), "chosen cards not in the run deck");
        bool second = false; try { again.ChooseReward(0); second = true; } catch (Exception) { }
        Check(!second || again.Current.Deck.Count == deck + 3, "a second claim added cards");
        var third = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id))).LoadCurrent();
        Check(third.Deck.Count == deck + 3 && third.Phase == RunPhase.Ready, "after reload: deck " + third.Deck.Count + " phase " + third.Phase);
    }

    static void HbMigration()
    {
        var run = HbRun("PVPDR_Hero_Slate", "HUNTER", "PVPDR_YOP_HunterP1", "PVPDR_DMF_Huntert2", "beast", 5, 3);
        var tree = MiniJson.ToTree(run) as Dictionary<string, object>;
        tree.Remove("BucketHistory"); tree.Remove("LegendaryBoomOffers");
        var old = MiniJson.ToObject<DuelsRunState>(MiniJson.Parse(MiniJson.Write(tree, false)));
        Check(old.BucketHistory != null && old.LegendaryBoomOffers == 0, "defaults for a pre-1.0 run");
        Check(hb.Offer(old, 4, 11).Count == 3, "pre-1.0 run gets no hybrid offer");
    }

    static void HbPerformance()
    {
        var run = HbRun("PVPDR_Hero_Fireheart", "SHAMAN", "PVPDR_SCH_Shamanp1", "PVPDR_DMF_Shamant1", "overload", 8, 5);
        var a = hb.Offer(MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(run)), 5, 31337);
        var b = hb.Offer(MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(run)), 5, 31337);
        Check(a.Select(p => string.Join(",", p.Cards.Select(c => c.Id).ToArray())).SequenceEqual(b.Select(p => string.Join(",", p.Cards.Select(c => c.Id).ToArray()))), "not deterministic");
        var sw = Stopwatch.StartNew();
        int n = 30;
        for (int i = 0; i < n; i++) hb.Offer(MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(run)), 5, 1000 + i);
        sw.Stop();
        double ms = sw.Elapsed.TotalMilliseconds / n;
        report_line("     performance: " + ms.ToString("0.0") + " ms per offer (" + n + " offers, " + hb.Index().Count + " indexed cards)");
        Check(ms < 1500, "too slow: " + ms + " ms");
    }

    static void HbSamples()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Hybrid Buckets 1.0 - sample offers (generated by the headless suite, real cards)");
        sb.AppendLine();
        sb.AppendLine("Each run: the hero, its Hero Power and Signature Treasure, 8 deck cards of the named strategy (first eligible by id) plus plain minions to 15; 4 wins. Explanation = category / strategy / template | score (components) | cards [slot role].");
        var samples = new[]
        {
            new { Title = "Archwitch Willow - Temporary", Hero = "PVPDR_Hero_Willow", Cls = "WARLOCK", Power = "TB_LEAGUE_REVIVAL_TekahnAIHp", Sig = "PVPDR_DMF_Warlockt3", Arch = "temporary" },
            new { Title = "Professor Slate - Beasts", Hero = "PVPDR_Hero_Slate", Cls = "HUNTER", Power = "PVPDR_YOP_HunterP1", Sig = "PVPDR_DMF_Huntert2", Arch = "beast" },
            new { Title = "Rattlegore - self-damage / Armor", Hero = "PVPDR_Hero_Rattlegore", Cls = "WARRIOR", Power = "PVPDR_SCH_Warriorp1", Sig = "PVPDR_SCH_Warriort1", Arch = "armor" },
            new { Title = "Instructor Fireheart - Overload", Hero = "PVPDR_Hero_Fireheart", Cls = "SHAMAN", Power = "PVPDR_SCH_Shamanp1", Sig = "PVPDR_DMF_Shamant1", Arch = "overload" },
            new { Title = "Sai Shadestorm - Corpses / Undead", Hero = "PVPDR_Hero_Sai", Cls = "DEATHKNIGHT", Power = "PVPDR_RLK_Sai_HP2", Sig = "PVPDR_Sai_T1", Arch = "corpse" },
        };
        foreach (var s in samples)
        {
            var run = HbRun(s.Hero, s.Cls, s.Power, s.Sig, s.Arch, 8, 4);
            var offer = hb.Offer(run, 5, 2026);
            Check(offer.Count == 3, s.Title + ": " + offer.Count + " buckets");
            sb.AppendLine(); sb.AppendLine("## " + s.Title);
            sb.AppendLine("Hero Power `" + s.Power + "` (" + Name(s.Power) + "), Signature `" + s.Sig + "` (" + Name(s.Sig) + "). Profile: " + hb.Profile(run).Describe());
            foreach (var p in offer)
            {
                sb.AppendLine(); sb.AppendLine("**" + p.Title + "** - category " + p.Category + ", title card `" + p.Label + "` (\"" + Name(p.Label) + "\")");
                if (p.Cards.Count != 3) { sb.AppendLine("- " + (p.CardIds.Count == 0 ? "no cards (empty bucket)" : string.Join(", ", p.CardIds.ToArray()))); continue; }
                for (int i = 0; i < 3; i++) sb.AppendLine("- `" + p.Cards[i].Id + "` " + p.Cards[i].Card.Name + " (" + p.Cards[i].Card.Cost + " mana, " + p.SlotRoles[i] + "; archetypes " + string.Join("/", p.Cards[i].AllArchetypes.ToArray()) + ")");
                sb.AppendLine("- why: " + string.Join(", ", p.Parts.Select(k => k.Key + " " + k.Value.ToString("0.00")).ToArray()) + "; total " + p.Score.ToString("0.00"));
            }
        }
        File.WriteAllText(Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "hybrid-buckets-samples.md"), sb.ToString());
    }

    static string Name(string id) { var c = catalog.Card(id); if (c != null) return c.Name; var e = EngineCards.Get(id); return e == null ? id : e.Name; }
}
