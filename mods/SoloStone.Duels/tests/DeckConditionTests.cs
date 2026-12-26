using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Buckets;
using SoloStoneMods.Duels.Core.Opponents;
using SoloStoneMods.Duels.Engine;

/// <summary>0.31: deck conditions (Chef Neth'rek, Hamuul, Mug'Zee, no duplicates ...): the model equals the engine, rewards keep a
/// met condition, scarce pools mark what breaks it, bots build around it or without it.</summary>
public static partial class DuelsTests
{
    static void RunDeckConditionTests()
    {
        Run("deck conditions 0.31: the model says what the engine does at the Start of Game (deck + Signature + Actives)", ConditionsMatchEngine, null);
        Run("deck conditions 0.31: buckets keep a met condition (Chef, Hamuul, Mug, Zee, no duplicates, no spells, no minions, no neutrals)", ConditionBuckets, null);
        Run("deck conditions 0.31: an unmet condition restricts nothing (same offer as without the card's rule)", ConditionUnmet, null);
        Run("deck conditions 0.31: Active Treasures keep a met condition, also after a reroll; Quel'Delar counts as forged", ConditionActives, null);
        Run("deck conditions 0.31: scarce pools - breaking buckets are named, last and the first to become the empty bucket; no crash", ConditionScarce, null);
        Run("deck conditions 0.31: whole runs with rerolls and reloads keep the condition; saves without the new field load", ConditionRuns, null);
        Run("deck conditions 0.31: bots - Chef and Hamuul decks meet their condition from the start through 11 rounds; Mug'Zee is left out", ConditionBots, null);
    }

    static readonly string[] CondIds = { "chef", "hamuul", "mug", "zee" };

    static string CondCard(string id) { return id == "chef" ? DeckConditions.Chef : id == "hamuul" ? DeckConditions.Hamuul : DeckConditions.MugZee; }
    static string CondClass(string id) { return id == "mug" || id == "zee" ? "SHAMAN" : "DRUID"; }
    static DeckCondition Cond(string id) { return DeckConditions.Of(pool.Get(CondCard(id))).First(k => k.Id == id); }

    static bool EngineMeets(string id, List<string> deck)
    {
        var cls = id == "mug" || id == "zee" ? CardClass.SHAMAN : CardClass.DRUID;
        var cfg = new GameConfig { StartPlayer = 1, Player1HeroClass = cls, Player2HeroClass = CardClass.WARRIOR, Player1Deck = deck.Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId(filler), 20).ToList(), FillDecks = false, Shuffle = true, SkipMulligan = true, RandomSeed = 11, Logging = false, History = false, FormatType = FormatType.FT_WILD };
        var g = new Game(cfg);
        g.StartGame();
        var me = g.Player1;
        Func<string, bool> ench = e => me.AppliedEnchantments != null && me.AppliedEnchantments.Any(x => x.Card.Id == e);
        switch (id)
        {
            case "chef": return ench("JAIL_860e");
            case "hamuul": return ench("EDR_845e1");
            case "mug": return me.HeroPowers.Any(p => p.Card.Id == "JAIL_800hp1");
            default: return me.HeroPowers.Any(p => p.Card.Id == "JAIL_800hp2");
        }
    }

    static List<string> CondDeck(string id, int seed, bool meet)
    {
        var k = Cond(id); string cls = CondClass(id);
        var cards = pool.EligibleSingles(new[] { cls }).Where(c => c.Id != k.CardId && !DeckConditions.StartCards.Contains(c.Id) && DeckConditions.Of(c).Count == 0 && !c.IsQuest
            && !SabberStoneCore.Actions.StartOfGameRules.HasEffect(Cards.FromId(c.Id)) && (!meet || k.AllowsCard(c))).ToList();
        DuelsRandom.For(seed, "cond-deck-" + id, meet ? 1 : 0).Shuffle(cards);
        var deck = cards.Take(14).Select(c => c.Id).ToList();
        deck.Add(k.CardId);
        return deck;
    }

    static List<string> CondTreasures(string id, int seed)
    {
        var heroes = catalog.Heroes.Where(h => registry.IsPlayable(h.HeroCardId) && HeroClassesOf(h.HeroCardId).Contains(CondClass(id))).ToList();
        var list = heroes.SelectMany(h => h.Treasures).Where(registry.IsPlayable).Concat(new[] { "Active1", "Active2" }.SelectMany(registry.TreasurePool).Where(registry.IsPlayable)).Distinct().ToList();
        DuelsRandom.For(seed, "cond-treasure", 0).Shuffle(list);
        return list.Where(t => { var c = EngineCards.Get(t); return c != null && c.Type != CardType.HERO_POWER && !SabberStoneCore.Actions.StartOfGameRules.HasEffect(c); }).Take(seed % 3).ToList();
    }

    static void ConditionsMatchEngine()
    {
        int met = 0, not = 0;
        foreach (var id in CondIds)
            for (int s = 0; s < 24; s++)
            {
                var deck = CondDeck(id, s, s % 4 != 3);
                var tr = CondTreasures(id, s);
                bool model = DeckConditions.IsMet(Cond(id), deck, tr, pool);
                bool engine = EngineMeets(id, deck.Concat(tr).ToList());
                Check(model == engine, id + " seed " + s + ": model " + model + ", engine " + engine + " | deck " + string.Join(",", deck.ToArray()) + " | treasures " + string.Join(",", tr.ToArray()));
                if (engine) met++; else not++;
            }
        Check(met >= 30 && not >= 20, "one-sided sample: met " + met + ", not met " + not);
    }

    static DuelsRunState CondRun(string cls, List<string> deck, int wins, string signature)
    {
        var h = catalog.Heroes.First(x => registry.IsPlayable(x.HeroCardId) && HeroClassesOf(x.HeroCardId).Contains(cls));
        var run = new DuelsRunState { RunId = "cond", HeroCardId = h.HeroCardId, HeroPowerId = h.Powers.First(registry.IsPlayable), SignatureTreasureId = signature, Wins = wins, Seed = 5 };
        run.HeroClasses.Add(cls); run.Deck.AddRange(deck);
        return run;
    }

    static List<string> FilteredDeck(string cls, string seedCard, Func<PoolCard, bool> ok, int seed, CardPool from)
    {
        var cards = from.EligibleSingles(new[] { cls }).Where(c => c.Id != seedCard && ok(c) && !DeckConditions.StartCards.Contains(c.Id)).ToList();
        DuelsRandom.For(seed, "cond-filter", 0).Shuffle(cards);
        var deck = new List<string>();
        foreach (var c in cards.OrderBy(c => c.Class == cls ? 0 : 1)) { if (deck.Count == 14) break; if (CardPool.UsesRunes(new[] { cls }) && !from.FitsRunes(deck, c.Id)) continue; deck.Add(c.Id); }
        deck.Add(seedCard);
        return deck;
    }

    static void ConditionBuckets()
    {
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        // a "no duplicates" card is not in the Duels pool yet: a pool with one (a copy of a real card with that text) proves the rule
        var hl = pool.Get(filler);
        var hlCard = new PoolCard { Id = filler, Name = hl.Name, Text = "<b>Battlecry:</b> If your deck started with\nno duplicates, draw a card.", Class = hl.Class, Cost = hl.Cost, Type = hl.Type, Rarity = hl.Rarity, StandardLegal = true, Implemented = true, Collectible = true, Set = hl.Set };
        foreach (var a in hl.AllowedFor) hlCard.AllowedFor.Add(a);
        var hlPool = new CardPool(pool.All.Select(c => c.Id == filler ? hlCard : c), pool.Format) { RuneCounter = pool.RuneCounter, FabledBundle = pool.FabledBundle, FabledErrors = pool.FabledErrors };
        var hlGen = new RewardGenerator(hlPool, DuelsRules.Default(), registry);
        int screens = 0, buckets = 0, broken = 0;
        Action<string, string, List<string>, CardPool, RewardGenerator, string> play = (id, cls, deck, p, g, sig) =>
        {
            for (int wins = 0; wins <= 8; wins += 2)
            {
                var run = CondRun(cls, deck, wins, sig);
                var met = DeckConditions.Met(run, p);
                Check(met.Any(k => k.Id == id), id + ": the test deck does not meet the condition (" + DeckConditions.Describe(met) + ") " + string.Join(",", deck.ToArray()));
                var o = g.Buckets(run, wins + 1, 600 + wins);
                screens++;
                Check(o.Buckets.Count == 3, id + ": " + o.Buckets.Count + " buckets");
                Check(o.Buckets.Count(RewardGenerator.IsEmptyBucket) == (wins >= 4 ? 1 : 0), id + ": empty buckets at " + wins + " wins");
                foreach (var b in o.Buckets.Where(b => b.Cards.Count > 0))
                {
                    buckets++;
                    Check(!string.IsNullOrEmpty(b.LabelCardId) && catalog.Card(b.LabelCardId) != null, id + ": label " + b.LabelCardId);
                    if (DeckConditions.Broken(met, run, b.Cards, p).Count > 0) { broken++; Check(false, id + " wins " + wins + ": [" + string.Join(",", b.Cards.ToArray()) + "] " + b.Template + " breaks " + DeckConditions.Describe(DeckConditions.Broken(met, run, b.Cards, p))); }
                    Check(b.Breaks.Count == 0, id + ": a safe bucket is marked");
                }
            }
        };
        for (int s = 0; s < 8; s++)
        {
            foreach (var id in CondIds) play(id, CondClass(id), CondDeck(id, 100 + s, true), pool, gen, null);
            play("unique", "MAGE", FilteredDeck("MAGE", filler, c => true, s, hlPool), hlPool, hlGen, null);
            play("nospells", "SHAMAN", FilteredDeck("SHAMAN", "JAIL_806", c => c.Type != "SPELL", s, pool), pool, gen, null);
            play("nominions", "DEMONHUNTER", FilteredDeck("DEMONHUNTER", "TIME_448", c => c.Type != "MINION", s, pool), pool, gen, null);
            play("noneutrals", "PALADIN", FilteredDeck("PALADIN", "JAIL_035", c => c.Class != "NEUTRAL", s, pool), pool, gen, null);
        }
        Console.WriteLine("  condition buckets: " + screens + " screens, " + buckets + " buckets, broken " + broken);
    }

    static void ConditionUnmet()
    {
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        bool minion = false, spell = false, big = false;
        for (int s = 0; s < 12; s++)
            foreach (var id in CondIds)
            {
                var deck = CondDeck(id, 300 + s, false);
                var run = CondRun(CondClass(id), deck, s % 4, null);
                if (DeckConditions.Met(run, pool).Count > 0) continue;
                var o = gen.Buckets(run, 2, 900 + s);
                foreach (var c in o.Buckets.SelectMany(b => b.Cards).Select(pool.Get).Where(c => c != null)) { minion |= c.Type == "MINION"; spell |= c.Type == "SPELL"; big |= c.Cost > 3; }
                Check(o.Buckets.All(b => b.Breaks.Count == 0), "a bucket is marked although nothing is met");
            }
        Check(minion && spell && big, "unmet conditions still restrict the offer");
        // the Signature Treasure counts: a 5+ cost treasure leaves Chef unmet, a 1-cost one keeps it
        var chef = CondDeck("chef", 1, true);
        Check(DeckConditions.Met(CondRun("DRUID", chef, 0, "PVPDR_SCH_Druidt5"), pool).Any(k => k.Id == "chef"), "Marvelous Mycelium (1) breaks Chef");
        Check(!DeckConditions.Met(CondRun("DRUID", chef, 0, "PVPDR_YOP_DruidT1"), pool).Any(k => k.Id == "chef"), "Awakened Ancient (8) keeps Chef");
        Check(DeckConditions.Unmet(CondRun("DRUID", chef, 0, "PVPDR_YOP_DruidT1"), pool).Any(l => l.Contains("Awakened Ancient")), "the log does not name the treasure that breaks Chef");
    }

    static void ConditionActives()
    {
        var gen = new RewardGenerator(pool, DuelsRules.Default(), registry);
        int offers = 0, treasures = 0;
        foreach (var id in CondIds)
            for (int s = 0; s < 10; s++)
                foreach (int round in new[] { 2, 4, 5, 7 })
                {
                    var run = CondRun(CondClass(id), CondDeck(id, 500 + s, true), round, null);
                    var met = DeckConditions.Met(run, pool);
                    var o = gen.Treasures(run, "Active", round, 70 + s);
                    if (o == null) continue;
                    offers++;
                    Check(o.Treasures.Count == 3 && o.Treasures.Distinct().Count() == 3, id + ": " + o.Treasures.Count + " treasures");
                    var again = gen.Treasures(run, "Active", round, 71 + s, o.Treasures);   // a reroll
                    foreach (var t in o.Treasures.Concat(again == null ? new List<string>() : again.Treasures))
                    {
                        treasures++;
                        Check(DeckConditions.BrokenByActive(met, run, t, pool).Count == 0, id + " round " + round + ": " + t + " " + EngineCards.Get(t).Name + " breaks the deck; note " + o.Note);
                    }
                }
        // runs without a condition draw exactly as before: the offer does not depend on DeckConditions
        var plain = CondRun("MAGE", FilteredDeck("MAGE", filler, c => DeckConditions.Of(c).Count == 0, 3, pool), 4, null);
        Check(DeckConditions.Met(plain, pool).Count == 0, "the plain deck meets a condition");
        // Quel'Delar: the second part is judged as the forged sword
        var q = CondRun("DRUID", CondDeck("chef", 2, true), 4, null);
        var chefMet = DeckConditions.Met(q, pool);
        var parts = new[] { QuelDelar.Blade, QuelDelar.Hilt }.Where(x => EngineCards.Get(x) != null).ToList();
        if (parts.Count == 2)
        {
            q.ActiveTreasures.Add(QuelDelar.Blade);
            bool sword = EngineCards.Get(QuelDelar.Sword).Cost > 3;
            if (EngineCards.Get(QuelDelar.Blade).Cost <= 3) Check((DeckConditions.BrokenByActive(chefMet, q, QuelDelar.Hilt, pool).Count > 0) == sword, "Hilt beside Blade is not judged as Quel'Delar");
        }
        Console.WriteLine("  condition actives: " + offers + " offers, " + treasures + " treasures checked");
    }

    static PoolCard NotOfferable(PoolCard c)
    {
        var n = new PoolCard { Id = c.Id, Name = c.Name, Text = c.Text, Class = c.Class, Cost = c.Cost, Type = c.Type, Rarity = c.Rarity, SpellSchool = c.SpellSchool, Set = c.Set, Collectible = true, Implemented = false, StandardLegal = true };
        foreach (var a in c.AllowedFor) n.AllowedFor.Add(a);
        return n;
    }

    static void ConditionScarce()
    {
        // Chef deck; the pool has only n cards that cost 3 or less, and many that do not
        var chef = CondDeck("chef", 7, true);
        var safe = pool.EligibleSingles(new[] { "DRUID" }).Where(c => c.Cost <= 3 && !chef.Contains(c.Id) && DeckConditions.Of(c).Count == 0).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        var big = pool.EligibleSingles(new[] { "DRUID" }).Where(c => c.Cost > 3).OrderBy(c => c.Id, StringComparer.Ordinal).Take(60).ToList();
        int marked = 0;
        foreach (int n in new[] { 0, 1, 2, 3, 5, 6, 8, 9, 14 })
            foreach (int wins in new[] { 0, 5 })
                foreach (bool hybrid in new[] { true, false })
                {
                    // cards already in the deck may be offered again (duplicates are legal for Chef): here the deck's own cards are not offerable
                    var p = new CardPool(chef.Select(id => NotOfferable(pool.Get(id))).Concat(safe.Take(n)).Concat(big), pool.Format) { FabledBundle = id => new List<string>() };
                    var g = new RewardGenerator(p, DuelsRules.Default(), registry);
                    if (!hybrid) g.Hybrid = null;
                    var run = CondRun("DRUID", chef, wins, null);
                    var met = DeckConditions.Met(run, p);
                    Check(met.Any(k => k.Id == "chef"), "chef not met");
                    var o = g.Buckets(run, 3, 40 + n);
                    bool seenBreaking = false;
                    foreach (var b in o.Buckets)
                    {
                        bool breaks = b.Cards.Count > 0 && DeckConditions.Broken(met, run, b.Cards, p).Count > 0;
                        Check(breaks == RewardGenerator.Breaking(b), "n " + n + " wins " + wins + " hybrid " + hybrid + ": mark " + RewardGenerator.Breaking(b) + " but breaks " + breaks + " [" + string.Join(",", b.Cards.ToArray()) + "]");
                        if (breaks) { marked++; seenBreaking = true; Check(b.LabelCardId == BucketLabels.Breaks && b.Title == BucketLabels.BreaksName, "breaking bucket title " + b.Title); }
                        else Check(!seenBreaking, "a safe bucket after a breaking one");
                    }
                    if (o.Buckets.Count == 3) Check(o.Buckets.Count(RewardGenerator.IsEmptyBucket) == (wins >= 4 ? 1 : 0), "empty buckets");
                    if (wins >= 4 && o.Buckets.Count == 3 && o.Buckets.Any(RewardGenerator.Breaking)) Check(o.Buckets.Count(b => b.Cards.Count > 0 && !RewardGenerator.Breaking(b)) <= 1, "the empty bucket replaced a safe bucket");
                    Check(catalog.Card(BucketLabels.Breaks) != null && BucketLabels.NameOf(BucketLabels.Breaks) == BucketLabels.BreaksName, "label card");
                }
        Check(marked >= 40, "the scarce pools produced only " + marked + " breaking buckets: the test proves nothing");
        // an almost empty pool: nothing to offer, no exception
        var none = new RewardGenerator(new CardPool(chef.Select(pool.Get), pool.Format) { FabledBundle = id => new List<string>() }, DuelsRules.Default(), registry);
        none.Buckets(CondRun("DRUID", chef, 5, null), 3, 1);
        // bots never take a breaking bucket while another choice exists
        OppSetup("Standard");
        try
        {
            var vr = oppMm.Builder.Build(oppMm.Population.Players[3], OpponentGenerator.VirtualSettings.Mode, DuelsRandom.For(9, "cond", 0), "DRUID", "ARC-DRUID_CHEF");
            var sim = DeckAnalyzer.AsRunState(vr);
            var offer = new RewardOffer { Kind = "Bucket", Round = 3 };
            offer.Buckets.Add(new Bucket { Title = "big", Category = "Core", Cards = big.Take(3).Select(c => c.Id).ToList(), Breaks = new List<string> { "chef" } });
            offer.Buckets.Add(new Bucket { Title = "safe", Category = "Core", Cards = safe.Take(3).Select(c => c.Id).ToList() });
            offer.Buckets.Add(new Bucket { Title = "big2", Category = "Core", Cards = big.Skip(3).Take(3).Select(c => c.Id).ToList(), Breaks = new List<string> { "chef" } });
            for (int s = 0; s < 60; s++) Check(oppMm.Simulator.PickBucket(sim, offer, vr, OpponentGenerator.VirtualSettings.Mode, DuelsRandom.For(s, "cond-pick", 0)) == 1, "a bot took a breaking bucket");
        }
        finally { OppTeardown(); }
        Console.WriteLine("  scarce pools: " + marked + " breaking buckets, all named and last");
    }

    static void ConditionRuns()
    {
        OpponentGenerator.VirtualSettings = null;
        int kept = 0, runs = 0;
        foreach (var id in CondIds)
            for (int s = 0; s < 3; s++)
            {
                string folder = Work("cond-run-" + id + s);
                var m = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), x => EnginePool.HeroClasses(catalog.Card(x)));
                m.NewRun(8800 + s);
                var hero = m.HeroRoster().First(h => HeroClassesOf(h).Contains(CondClass(id)));
                m.ChooseHero(hero); m.ChoosePower(m.Current.PowerOffer[s % m.Current.PowerOffer.Count]);
                var k = Cond(id);
                var sig = m.Current.TreasureOffer.First(t => DeckConditions.IsMet(k, CondDeck(id, 700 + s, true), new[] { t }, pool));
                m.ChooseSignatureTreasure(sig);
                m.ConfirmDeck(CondDeck(id, 700 + s, true));
                Check(m.Log.Any(l => l.StartsWith("deck condition met")), id + ": the confirmed deck is not logged as met");
                runs++;
                for (int g = 0; g < 13 && !m.Current.IsOver; g++)
                {
                    m.MarkMatchStarted(m.PrepareMatch());
                    m.RecordResult(g % 6 == 5 ? "LOST" : "WON");
                    while (m.Current.Phase == RunPhase.Reward)
                    {
                        if (g == 4) { var re = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), x => EnginePool.HeroClasses(catalog.Card(x))); re.LoadCurrent(); m = re; }
                        var o = m.CurrentOffer;
                        if (o.Kind == "Bucket" && g % 2 == 0 && m.RerollsLeft > 0) m.RerollBuckets(o.Round);
                        o = m.CurrentOffer;
                        // the greediest choice: always the most cards
                        m.ChooseReward(o.Kind == "Bucket" ? Enumerable.Range(0, o.Buckets.Count).OrderByDescending(i => o.Buckets[i].Cards.Count).First() : g % o.Treasures.Count);
                        Check(DeckConditions.IsMet(k, m.Current.Deck, DeckConditions.TreasuresOf(m.Current), pool), id + " run " + s + " round " + (g + 1) + ": broken by " + m.Current.RewardHistory.Last().Chosen + " " + string.Join(",", m.Current.RewardHistory.Last().CardsAdded.ToArray()));
                    }
                }
                if (EngineMeets(id, m.Current.Deck.Concat(DeckConditions.TreasuresOf(m.Current)).Where(x => !SabberStoneCore.Actions.StartOfGameRules.HasEffect(Cards.FromId(x)) || x == k.CardId).ToList())) kept++;
            }
        Check(kept == runs, "the engine accepts " + kept + " of " + runs + " finished decks");
        // a save written before 0.31 has no "Breaks"
        var tree = MiniJson.Write(MiniJson.ToTree(new Bucket { Title = "x", Cards = new List<string> { "CS2_024" } }), false);
        var old = MiniJson.ToObject<Bucket>(MiniJson.Parse(System.Text.RegularExpressions.Regex.Replace(tree, "\"Breaks\":\\[\\],?", "").Replace(",}", "}")));
        Check(old.Title == "x" && !RewardGenerator.Breaking(old), "a pre-0.31 bucket does not load");
        var nul = new Bucket { Breaks = null };
        Check(!RewardGenerator.Breaking(nul), "a null list is treated as breaking");
        Console.WriteLine("  condition runs: " + kept + "/" + runs + " finished decks still meet the condition in the engine");
    }

    static void ConditionBots()
    {
        OppSetup("Standard");
        try
        {
            var mode = OpponentGenerator.VirtualSettings.Mode;
            Func<VirtualRun, string, bool> ok = (r, id) => DeckConditions.IsMet(Cond(id), r.Deck, new[] { r.SignatureTreasure }.Where(x => x != null).Concat(r.Actives), pool);
            int chef = 0, hamuul = 0, others = 0;
            foreach (var a in oppMm.Builder.Archetypes.Where(x => x.KeyCards.Contains(DeckConditions.Chef) || x.KeyCards.Contains(DeckConditions.Hamuul)))
                for (int s = 0; s < 14; s++)
                {
                    string id = a.KeyCards.Contains(DeckConditions.Chef) ? "chef" : "hamuul";
                    var vr = oppMm.Builder.Build(oppMm.Population.Players[(s * 11) % 200], mode, DuelsRandom.For(4000 + s, "cond-bot", 0), a.Class, a.Id);
                    CheckLegalStart(vr);
                    Check(vr.StartingDeck.Contains(CondCard(id)) || !vr.LegalKeys.Contains(CondCard(id)) || vr.StartingDeck.Count(vr.LegalKeys.Contains) >= 3, a.Id + ": keys");
                    if (!vr.StartingDeck.Contains(CondCard(id))) continue;
                    Check(ok(vr, id), a.Id + " seed " + s + ": the starting deck breaks " + id + " | " + string.Join(",", vr.StartingDeck.ToArray()) + " sig " + vr.SignatureTreasure);
                    if (s < 4) { oppMm.Simulator.Advance(vr, 9, 2, mode); Check(ok(vr, id), a.Id + " seed " + s + ": broken after 11 rounds | " + string.Join(" / ", vr.RewardLog.ToArray())); }
                    if (id == "chef") chef++; else hamuul++;
                }
            Check(chef >= 30 && hamuul >= 10, "few decks hold the card: chef " + chef + ", hamuul " + hamuul);
            // every other deck: the Start of Game cards are never fillers
            for (int s = 0; s < 120; s++)
            {
                string cls = s % 2 == 0 ? "DRUID" : "SHAMAN";
                var vr = oppMm.Builder.Build(oppMm.Population.Players[s], mode, DuelsRandom.For(6000 + s, "cond-bot", 1), cls, null);
                CheckLegalStart(vr);
                foreach (var c in DeckConditions.StartCards.Where(vr.StartingDeck.Contains))
                    Check(DeckConditions.Of(pool.Get(c)).Any(k => DeckConditions.IsMet(k, vr.StartingDeck, new[] { vr.SignatureTreasure }.Where(x => x != null), pool)), cls + " bot holds a useless " + c + " (" + (vr.Archetype == null ? "-" : vr.Archetype.Id) + ")");
                others++;
            }
            var herald = oppMm.Builder.Build(oppMm.Population.Players[5], mode, DuelsRandom.For(1, "cond-bot", 2), "SHAMAN", "ARC-SHAMAN_HERALD");
            Check(!herald.StartingDeck.Contains(DeckConditions.MugZee), "Herald Shaman still plays a useless Mug'Zee");
            Console.WriteLine("  condition bots: chef " + chef + ", hamuul " + hamuul + ", other Druid/Shaman decks " + others);
        }
        finally { OppTeardown(); }
    }
}
