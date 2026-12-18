using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Enums;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.15: free hero selection. A new run offers EVERY playable hero (no random 6), any of them can be picked,
/// the native picker pages when the client has no layout for the whole roster.</summary>
public static partial class DuelsTests
{
    static void RunHeroSelectTests()
    {
        Run("hero select 0.15: a new run offers every playable hero, once each, the same for every seed; no unfinished hero", HeroRosterComplete, null);
        Run("hero select 0.15: every hero can be picked; class, Hero Powers, treasures, deck rules, engine game and save/load follow it", EveryHeroSelectable, null);
        Run("hero select 0.15: unfinished or unknown heroes are refused; picking is only possible while choosing a hero", HeroSelectRefusals, null);
        Run("hero select 0.15: runs saved by 0.14 (6-hero offer, or a hero already chosen) load unchanged; any hero may still be picked", OldRunsUnchanged, null);
        Run("hero select 0.15: AI opponent heroes are generated exactly as before (independent of the player's roster)", OpponentHeroesUnaffected, null);
        Run("hero select 0.15: a hero that becomes playable joins the roster by itself (no fixed count)", FutureHeroesJoin, null);
        Run("hero select 0.15: native picker pages (9, 11, 16, 30 heroes; supported layouts or not; every hero reachable)", HeroPagerPages, null);
    }

    /// <summary>Content view for the 'future hero' test: the real registry plus extra ids treated as tested.</summary>
    sealed class ExtraContent : IDuelsContent
    {
        readonly ContentRegistry inner; readonly HashSet<string> extra;
        public ExtraContent(ContentRegistry inner, IEnumerable<string> extra) { this.inner = inner; this.extra = new HashSet<string>(extra, StringComparer.Ordinal); }
        public bool IsPlayable(string id) { return extra.Contains(id) || inner.IsPlayable(id); }
        public IList<string> TreasurePool(string pool) { return inner.TreasurePool(pool); }
    }

    static readonly string[] KnownHeroes = { TuralyonContent.Hero, StelinaContent.Hero, MozakiContent.Hero, IlluciaContent.Hero, OmuContent.Hero,
        LilianContent.Hero, SlateContent.Hero, WillowContent.Hero, FireheartContent.Hero, SaiContent.Hero, RattlegoreContent.Hero, RenoContent.Hero };   // 0.35: Reno

    static void HeroRosterComplete()
    {
        var m = Manager(Work("roster"));
        var roster = m.HeroRoster();
        var playable = m.PlayableHeroes().Select(h => h.HeroCardId).ToList();
        Check(roster.SequenceEqual(playable), "roster != playable heroes");
        Check(KnownHeroes.All(roster.Contains), "missing " + string.Join(",", KnownHeroes.Where(h => !roster.Contains(h)).ToArray()));
        Check(roster.Distinct().Count() == roster.Count, "duplicates");
        Check(roster.All(h => registry.IsPlayable(h) && catalog.Hero(h).Powers.Any(registry.IsPlayable) && catalog.Hero(h).Treasures.Any(registry.IsPlayable)), "an unplayable hero in the roster");
        var unfinished = catalog.Heroes.Select(h => h.HeroCardId).Where(h => !registry.IsPlayable(h)).ToList();
        Check(unfinished.Count > 0 && !unfinished.Any(roster.Contains), "unfinished heroes offered");
        Check(roster.Count == KnownHeroes.Length, "roster " + roster.Count + " (update KnownHeroes when a hero is added)");
        var run = m.NewRun(5);
        Check(run.HeroOffer.SequenceEqual(roster), "new run offer " + string.Join(",", run.HeroOffer.ToArray()));
        for (long seed = 1; seed < 40; seed++)
        {
            var mm = Manager(Work("roster-seed"));
            Check(mm.NewRun(seed * 7919).HeroOffer.SequenceEqual(roster), "seed " + seed + " offers a different list");
        }
        Check(DuelsRules.Default().Describe().Contains("heroes=all"), "rules description");
        Console.WriteLine("     roster (" + roster.Count + "): " + string.Join(", ", roster.Select(h => catalog.Hero(h).Name).ToArray()));
    }

    static void EveryHeroSelectable()
    {
        int n = 0;
        foreach (var heroId in Manager(Work("roster-all")).HeroRoster())
        {
            string folder = Work("pick-" + heroId);
            var m = Manager(folder);
            m.NewRun(100 + n);
            m.ChooseHero(heroId);
            var hero = catalog.Hero(heroId);
            var classes = EnginePool.HeroClasses(catalog.Card(heroId));
            Check(m.Current.HeroCardId == heroId && m.Current.HeroName == hero.Name && m.Current.HeroClasses.SequenceEqual(classes), heroId + " hero/class");
            Check(m.Current.PowerOffer.SequenceEqual(hero.Powers.Where(registry.IsPlayable)) && m.Current.PowerOffer.Count == 3, heroId + " powers " + string.Join(",", m.Current.PowerOffer.ToArray()));
            // back from the Hero Power step (the client's Back): the hero can be changed to any other one
            var other = m.HeroRoster().First(h => h != heroId);
            m.Back();
            Check(m.Current.Phase == RunPhase.HeroSelect, heroId + " back");
            m.ChooseHero(other);
            Check(m.Current.HeroCardId == other, "re-pick after back");
            m.Back();
            m.ChooseHero(heroId);
            m.ChoosePower(m.Current.PowerOffer[n % 3]);
            Check(m.Current.TreasureOffer.SequenceEqual(hero.Treasures.Where(registry.IsPlayable)) && m.Current.TreasureOffer.Count == 6, heroId + " treasures");
            m.ChooseSignatureTreasure(m.Current.TreasureOffer[n % 6]);
            var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
            Check(eligible.All(c => c.Class == "NEUTRAL" || classes.Contains(c.Class) || c.AllowedFor.Any(classes.Contains)), heroId + " deck rules");
            var deck = AutoDeck(m, 200 + n);
            m.ConfirmDeck(deck);
            var setup = m.PrepareMatch();
            Check(setup.PlayerHeroCardId == heroId, heroId + " setup");
            var g = GameFor(setup);
            Check(g.Player1.Hero.Card.Id == heroId && g.Player1.Hero.HeroPower.Card.Id == m.Current.HeroPowerId
                && g.Player1.HeroClass.ToString() == classes[0], heroId + " engine game " + g.Player1.HeroClass);
            // restart twice: the same hero, power, treasure and deck
            for (int i = 0; i < 2; i++)
            {
                var st = Reopen(folder).LoadCurrent();
                Check(st.HeroCardId == heroId && st.HeroPowerId == m.Current.HeroPowerId && st.SignatureTreasureId == m.Current.SignatureTreasureId && st.Deck.SequenceEqual(deck), heroId + " reload " + i);
            }
            n++;
        }
        Check(n == KnownHeroes.Length, "picked " + n);
    }

    static void HeroSelectRefusals()
    {
        var m = Manager(Work("refuse"));
        m.NewRun(9);
        var unfinished = catalog.Heroes.Select(h => h.HeroCardId).First(h => !registry.IsPlayable(h));
        foreach (var bad in new[] { unfinished, "PVPDR_Hero_DoesNotExist", WillowContent.DarkArts })
        {
            bool threw = false;
            try { m.ChooseHero(bad); } catch (ArgumentException) { threw = true; }
            Check(threw && m.Current.Phase == RunPhase.HeroSelect && m.Current.HeroCardId == null, "accepted " + bad);
        }
        m.ChooseHero(FireheartContent.Hero);
        bool late = false;
        try { m.ChooseHero(WillowContent.Hero); } catch (InvalidOperationException) { late = true; }
        Check(late && m.Current.HeroCardId == FireheartContent.Hero, "hero changed outside the hero step");
    }

    static void OldRunsUnchanged()
    {
        // a run saved by 0.14 while choosing a hero: random 6-hero offer
        string folder = Work("old-heroselect");
        var m = Manager(folder);
        m.NewRun(77);
        var oldOffer = new List<string> { TuralyonContent.Hero, StelinaContent.Hero, MozakiContent.Hero, IlluciaContent.Hero, OmuContent.Hero, LilianContent.Hero };
        m.Current.HeroOffer = oldOffer;
        m.Current.RulesVersion = m.Current.RulesVersion.Replace("heroes=all", "heroes=6");
        m.Store.Save(m.Current);
        var bytes = File.ReadAllBytes(m.Store.CurrentPath);
        var r = Reopen(folder);
        var st = r.LoadCurrent();
        Check(File.ReadAllBytes(r.Store.CurrentPath).SequenceEqual(bytes), "loading changed the saved run");
        Check(st.HeroOffer.SequenceEqual(oldOffer) && st.Phase == RunPhase.HeroSelect, "old offer");
        r.ChooseHero(FireheartContent.Hero);   // not in the old 6
        Check(r.Current.HeroCardId == FireheartContent.Hero && Reopen(folder).LoadCurrent().HeroCardId == FireheartContent.Hero, "old run: a hero outside its 6");
        // a run whose hero was chosen by 0.14 (ready to play): untouched by loading, same hero after restarts
        string ready = Work("old-ready");
        var a = Manager(ready);
        a.NewRun(78);
        a.Current.HeroOffer = oldOffer;
        a.ChooseHero(OmuContent.Hero);
        a.ChoosePower(a.Current.PowerOffer[0]);
        a.ChooseSignatureTreasure(a.Current.TreasureOffer[0]);
        a.ConfirmDeck(AutoDeck(a, 78));
        var before = File.ReadAllBytes(a.Store.CurrentPath);
        for (int i = 0; i < 3; i++)
        {
            var b = Reopen(ready);
            var s2 = b.LoadCurrent();
            Check(s2.HeroCardId == OmuContent.Hero && s2.HeroOffer.SequenceEqual(oldOffer) && s2.Phase == a.Current.Phase, "ready run reload " + i);
            Check(File.ReadAllBytes(b.Store.CurrentPath).SequenceEqual(before), "loading changed a ready run");
        }
    }

    static void OpponentHeroesUnaffected()
    {
        var m = Manager(Work("opp-unaffected"));
        m.NewRun(31);
        m.ChooseHero(FireheartContent.Hero);
        m.ChoosePower(m.Current.PowerOffer[0]);
        m.ChooseSignatureTreasure(m.Current.TreasureOffer[0]);
        m.ConfirmDeck(AutoDeck(m, 31));
        var a = m.Opponents.Generate(m.Current, 1);
        var b = m.Opponents.Generate(m.Current, 1);
        // the player's roster/offer is not an input of the opponent generator
        var saved = m.Current.HeroOffer;
        m.Current.HeroOffer = new List<string> { FireheartContent.Hero };
        var c = m.Opponents.Generate(m.Current, 1);
        m.Current.HeroOffer = saved;
        Check(a.HeroCardId == b.HeroCardId && a.HeroCardId == c.HeroCardId && a.Deck.SequenceEqual(c.Deck) && a.Class == c.Class, "opponent depends on the hero offer");
        var seen = new HashSet<string>();
        for (int i = 1; i <= 12; i++) seen.Add(m.Opponents.Generate(m.Current, i).HeroCardId);
        Check(seen.All(h => catalog.Hero(h) != null || h.StartsWith("HERO_")), "opponent heroes " + string.Join(",", seen.ToArray()));
    }

    static void FutureHeroesJoin()
    {
        var current = Manager(Work("future-a")).HeroRoster();
        // a hero of the final season that is not playable yet becomes playable (hero card, one power, one treasure tested)
        var next = catalog.Heroes.FirstOrDefault(h => !registry.IsPlayable(h.HeroCardId) && h.Powers.Count > 0 && h.Treasures.Count > 0
            && pool.EligibleSingles(EnginePool.HeroClasses(catalog.Card(h.HeroCardId))).Count >= 15);
        Check(next != null, "no unfinished hero to simulate");
        var content = new ExtraContent(registry, new[] { next.HeroCardId, next.Powers[0], next.Treasures[0] });
        string folder = Work("future-b");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var m = new RunManager(catalog, DuelsRules.Default(), pool, content, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        var roster = m.HeroRoster();
        Check(roster.Count == current.Count + 1 && roster.Contains(next.HeroCardId) && current.All(roster.Contains), "future hero " + next.HeroCardId + ": roster " + roster.Count);
        m.NewRun(1);
        Check(m.Current.HeroOffer.Contains(next.HeroCardId), "not offered");
        m.ChooseHero(next.HeroCardId);
        Check(m.Current.PowerOffer.SequenceEqual(new[] { next.Powers[0] }), "only its tested power is offered");
        // and the reverse: a hero whose content is not tested (here: Fireheart's hero card) drops out
        var without = new RunManager(catalog, DuelsRules.Default(), pool, new MinusContent(registry, FireheartContent.Hero), new SaveStore(Work("future-c")), id => EnginePool.HeroClasses(catalog.Card(id)));
        Check(!without.HeroRoster().Contains(FireheartContent.Hero) && without.HeroRoster().Count == current.Count - 1, "untested hero offered");
    }

    sealed class MinusContent : IDuelsContent
    {
        readonly ContentRegistry inner; readonly string minus;
        public MinusContent(ContentRegistry inner, string minus) { this.inner = inner; this.minus = minus; }
        public bool IsPlayable(string id) { return id != minus && inner.IsPlayable(id); }
        public IList<string> TreasurePool(string pool) { return inner.TreasurePool(pool); }
    }

    static void HeroPagerPages()
    {
        Func<int, bool> upTo6 = c => c >= 1 && c <= 6;
        Func<int, bool> all = c => c >= 1 && c <= 40;
        Func<int, bool> gaps = c => c == 3 || c == 5 || c == 8;
        foreach (int count in new[] { 1, 5, 6, 9, 11, 16, 30 })
        {
            var heroes = Enumerable.Range(0, count).Select(i => "H" + i).ToList();
            foreach (var support in new[] { all, upTo6, gaps, null })
            {
                string what = count + " heroes, " + (support == all ? "all layouts" : support == upTo6 ? "layouts <= 6" : support == gaps ? "layouts 3/5/8" : "unknown layouts") + ": ";
                int size = HeroPager.PageSize(count, support);
                Check(size >= 1 && size <= count, what + "size " + size);
                if (support != null && support(count)) Check(size == count, what + "a supported count must be one page");
                if (support != null && size < count) Check(support(size) || size == Math.Min(count, HeroPager.KnownGoodPageSize), what + "unsupported page size " + size);
                int pages = HeroPager.PageCount(count, size);
                var seen = new HashSet<string>();
                for (int p = 0; p < pages; p++)
                {
                    var page = HeroPager.Page(heroes, size, p);
                    Check(page.Count == size, what + "page " + p + " has " + page.Count);
                    Check(page.Distinct().Count() == page.Count, what + "duplicate on page " + p);
                    foreach (var h in page) seen.Add(h);
                }
                Check(seen.Count == count, what + "reachable " + seen.Count);
                for (int i = 0; i < count; i++) Check(HeroPager.Page(heroes, size, HeroPager.PageOf(count, size, i)).Contains(heroes[i]), what + "PageOf " + i);
                Check(HeroPager.Page(heroes, size, -3).SequenceEqual(HeroPager.Page(heroes, size, 0)) && HeroPager.Page(heroes, size, 99).SequenceEqual(HeroPager.Page(heroes, size, pages - 1)), what + "clamp");
            }
        }
        Check(HeroPager.PageSize(9, upTo6) == 6 && HeroPager.PageCount(9, 6) == 2 && HeroPager.PageSize(11, gaps) == 8 && HeroPager.PageSize(9, null) == 6 && HeroPager.PageSize(4, null) == 4, "sizes");
        Check(HeroPager.Page(Enumerable.Range(0, 9).ToList(), 6, 1).SequenceEqual(new[] { 3, 4, 5, 6, 7, 8 }), "last page is filled from the end");
    }
}
