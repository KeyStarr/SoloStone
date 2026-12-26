using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;
// SoloStone AI types (BotDriver, BotSearch, FairBotState, PilotDecision, BotBudget, DeckStyle) live in the global namespace of SoloStone.Plugin.dll.

/// <summary>
/// Headless Duels suite. Runs inside the game's own Mono (RunMono, cwd = game root) against the real engine.
/// args: catalogPath statusOutPath workFolder
/// Writes data\duels-content-status.tsv: a content card is "yes" only when every test naming it passed.
/// These are ENGINE/LOGIC tests. They do not prove anything about the client UI (see docs\05-implementation-report.md).
/// </summary>
public static partial class DuelsTests
{
    static int passed, failed;
    static readonly List<string> failures = new List<string>();
    static readonly Dictionary<string, bool> contentResult = new Dictionary<string, bool>(StringComparer.Ordinal);
    static DuelsCatalog catalog;
    static ContentRegistry registry;
    static CardPool pool;
    static string filler;          // a vanilla neutral minion for padding test decks

    static string dataDir;

    public static int Main(string[] args)
    {
        string catalogPath = args[args.Length - 3], statusOut = args[args.Length - 2], work = args[args.Length - 1];
        dataDir = System.IO.Path.GetDirectoryName(catalogPath);
        catalog = DuelsCatalog.Parse(File.ReadAllText(catalogPath));
        CustomTreasures.Load(File.ReadAllText(Path.Combine(dataDir, "custom-treasures.json")));   // 0.26, before the registry
        CustomActiveTreasures.Load(File.ReadAllText(Path.Combine(dataDir, "custom-active-treasures.json")));   // 0.28
        registry = new ContentRegistry(catalog);
        manifest = TreasureManifest.Parse(File.ReadAllText(Path.Combine(dataDir, "duels-treasures-master.json")));   // 0.20
        registry.Manifest = manifest;
        // Hybrid Buckets 1.0 data straight from data\buckets (as the plugin loads its embedded copies)
        RewardGenerator.TreasureText = id => { var c = catalog.Card(id); if (c != null) return c.Text; var e = EngineCards.Get(id); return e == null ? null : e.Text; };
        // 0.26 treasure eligibility straight from data\treasure-eligibility.json (as the plugin loads its embedded copy)
        TreasureEligibility.Load(File.ReadAllText(Path.Combine(dataDir, "treasure-eligibility.json")));
        TreasureEligibility.Diagnostics = false;
        RewardGenerator.HybridFactory = (cardPool, rules) => new SoloStoneMods.Duels.Core.Buckets.HybridBucketGenerator(cardPool,
            SoloStoneMods.Duels.Core.Buckets.BucketData.Load(name => { var f = Path.Combine(Path.Combine(dataDir, "buckets"), name); return File.Exists(f) ? File.ReadAllText(f) : null; }, null), rules)
        {
            CardText = id => { var c = catalog.Card(id); if (c != null) return c.Text; var e = EngineCards.Get(id); return e == null ? null : e.Text; },
            ResolveCustom = id => { var e = EngineCards.Get(id); return e == null || !e.Implemented ? null : EnginePool.Describe(e, false); }
        };
        int registered = registry.RegisterAll();
        // the engine hook Stelina's cards rely on (edge plays, Outcast this turn), as the plugin installs it
        if (!DuelsEngineHooks.Install(new HarmonyLib.Harmony("duels-tests"))) Console.WriteLine("engine hook not installed: " + DuelsEngineHooks.InstallError);
        if (!DuelsUpgradeHooks.Install(new HarmonyLib.Harmony("duels-tests-upgrades"))) Console.WriteLine("upgrade hook not installed: " + DuelsUpgradeHooks.InstallError);
        foreach (var line in registry.Log) Console.WriteLine("  registry: " + line);
        pool = EnginePool.Build(new DuelsFormat());
        TreasureEligibilityHooks.Install(pool);   // 0.26
        DuelsGenerationPool.Configure(pool.Format.Deny);
        filler = pool.All.Where(c => c.Type == "MINION" && c.Class == "NEUTRAL" && string.IsNullOrEmpty(c.Text) && c.Cost == 2 && c.Implemented)
            .Select(c => c.Id).OrderBy(id => id).First();
        Console.WriteLine("catalog heroes=" + catalog.Heroes.Count + " cards=" + catalog.Cards.Count + " registered=" + registered + " filler=" + filler);

        Run("catalog: final season structure", Catalog, null);
        Run("overlay: Duels cards registered, non-collectible, outside Standard pools", Overlay, null);
        Run("hero: Turalyon starts with chosen power and run health", HeroSetup, TuralyonContent.Hero);
        Run("hero power: Bring on Recruits", BringOnRecruits, TuralyonContent.BringOnRecruits);
        Run("hero power: From Golden Light", FromGoldenLight, TuralyonContent.FromGoldenLight);
        if (Environment.GetEnvironmentVariable("DUELS_VERBOSE") == "1") Run("probe: enchantment application", Probe, null);
        // Development aid: DUELS_FIND="name;name" lists engine cards whose name or id contains each term, then exits.
        var find = Environment.GetEnvironmentVariable("DUELS_FIND");
        if (!string.IsNullOrEmpty(find))
        {
            foreach (var term in find.Split(';'))
                foreach (var c in Cards.All.Where(c => c != null && ((c.Name ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 || c.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).Take(40))
                    Console.WriteLine("FIND " + term + " | " + c.Id + " | " + c.Name + " | " + c.Type + " | cost " + c.Cost + " | " + c.Class + " | coll " + c.Collectible + " | impl " + c.Implemented
                        + " | " + c.ATK + "/" + c.Health + " | outcast " + c[GameTag.OUTCAST] + " | " + (c.Text ?? "").Replace("\n", " "));
            return 0;
        }
        Run("hero power: Modest Aspirations", ModestAspirations, TuralyonContent.ModestAspirations);
        Run("treasure: Royal Greatsword", RoyalGreatsword, TuralyonContent.RoyalGreatsword);
        Run("treasure: Drocomurchanicas", Drocomurchanicas, TuralyonContent.Drocomurchanicas);
        Run("treasure: Su Leadfoot", SuLeadfoot, TuralyonContent.SuLeadfoot);

        Run("passive: Small Pouches", TestSmallPouches, TreasureContent.SmallPouches);
        Run("passive: Small Backpacks", TestSmallBackpacks, TreasureContent.SmallBackpacks);
        Run("active: Necrotic Poison (+ passive Recycling)", TestRecycling, TreasureContent.NecroticPoison);
        Run("passive: Recycling", TestRecycling, TreasureContent.Recycling);
        Run("active: Pure Cold", TestPureCold, TreasureContent.PureCold);
        Run("passive: Robe of the Apprentice", TestRobe, TreasureContent.RobeOfTheApprentice);
        Run("passive: Fireshaper (+ active Bag of Coins)", TestFireshaper, TreasureContent.Fireshaper);
        Run("active: Bag of Coins", TestFireshaper, TreasureContent.BagOfCoins);
        Run("passive: Crystal Gem", TestCrystalGem, TreasureContent.CrystalGem);
        Run("passive: Battle Stance", TestBattleStance, TreasureContent.BattleStance);
        Run("active: Mage Armor", TestMageArmor, TreasureContent.MageArmor);
        Run("passive: Invigorating Light", TestInvigoratingLight, TreasureContent.InvigoratingLight);
        Run("passive: Cannibalism", TestCannibalism, TreasureContent.Cannibalism);
        Run("active: Hunter's Insight", TestHuntersInsight, TreasureContent.HuntersInsight);
        Run("active: Supercharge", () => TestSuperchargeBloodMoon("supercharge"), TreasureContent.Supercharge);
        Run("active: Blood Moon", () => TestSuperchargeBloodMoon("bloodmoon"), TreasureContent.BloodMoon);
        Run("active: Mindpocalypse", TestMindpocalypse, TreasureContent.Mindpocalypse);
        Run("active: Sow the Seeds", TestSowTheSeeds, TreasureContent.SowTheSeeds);
        Run("active: Wand of Disintegration", TestWand, TreasureContent.WandOfDisintegration);
        Run("active: Bag of Stuffing", TestBagOfStuffing, TreasureContent.BagOfStuffing);
        Run("active: Astral Portal", TestAstralPortal, TreasureContent.AstralPortal);
        Run("active: Embers of Ragnaros", TestEmbers, TreasureContent.EmbersOfRagnaros);

        RunHeroContentTests();     // 0.7: Turalyon's last treasures, Stelina (tests\HeroTests.cs)
        DumpPowers();              // diagnostics only (DUELS_DUMP_HP=1)
        RunMozakiContentTests();   // 0.8: Mozaki (tests\MozakiTests.cs)
        RunIlluciaContentTests();
        RunV011BugTests();         // 0.11: fixes from the user client session
        RunOmuContentTests();
        RunV012BugTests();         // 0.12: Choose One matcher, Standard generation pool, passive lifecycle (tests\V012Tests.cs)
        RunSlateContentTests();    // 0.12: Professor Slate (tests\SlateTests.cs)
        RunWillowContentTests();   // 0.13: Archwitch Willow (tests\WillowTests.cs)
        RunFireheartContentTests(); // 0.14: Instructor Fireheart (tests\FireheartTests.cs)
        RunRattlegoreContentTests(); // 0.18: Rattlegore (tests\RattlegoreTests.cs)
        RunSaiContentTests();      // 0.16: Sai Shadestorm (tests\SaiTests.cs)
        RunV017BugTests();    // 0.17: Willow softlock, Quest completion, Quests in generation (tests\V017Tests.cs)
        RunLilianContentTests();
        RunRenoContentTests();     // 0.35: Reno Jackson (tests\RenoTests.cs)   // 0.11: Lilian (tests\LilianTests.cs)      // 0.10: Mozaki presentation, Omu  // 0.9: Illucia (tests\IlluciaTests.cs)

        RunTreasureContentTests(); // 0.20: one behaviour test per final-season treasure (tests\TreasureTests.cs)

        // From here on, content proven above is playable for the run tests.
        // 0.25 development aid: a DUELS_ONLY run skipped those content tests; it reads the last full run's results instead.
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DUELS_ONLY")) && File.Exists(statusOut))
            foreach (var line in File.ReadAllLines(statusOut).Skip(1))
            { var c = line.Split('\t'); if (c.Length >= 7 && c[1] == "yes" && !contentResult.ContainsKey(c[0])) contentResult[c[0]] = true; }
        foreach (var kv in contentResult) if (kv.Value) registry.MarkTested(kv.Key);
        foreach (var e in registry.Entries.Where(e => e.Kind == "Support")) if (e.Requires.Length == 0) registry.MarkTested(e.Id);

        Run("pool: Duels Standard eligibility for Paladin", PoolEligibility, null);
        Run("deck: starting deck validation", DeckValidation, null);
        Run("deck 0.36.1: expansion set filters and player starter recipes", StarterRecipeCompatibility, null);
        Run("deck: cosmetic versions survive loading and respect owned copies", DeckCosmeticVersions, null);
        Run("run: new run → hero → power → treasure → deck", Loadout, null);
        Run("run: two real engine matches with buckets, save and resume", TwoMatches, null);
        Run("run: health progression and reward schedule", HealthAndSchedule, null);
        Run("rewards: passive and active treasure rounds, persistence, next match uses them", TreasureRewards, null);
        RunHeroRunTests();
        RunMozakiRunTests();
        RunIlluciaRunTests();
        RunOmuRunTests();
        RunLilianRunTests();
        RunSlateRunTests();
        RunWillowRunTests();
        RunFireheartRunTests();
        RunSaiRunTests();
        RunRattlegoreRunTests();
        RunRenoRunTests();         // 0.35
        RunV019Tests();            // 0.19: Fabled in Duels, shuffle presentation (tests\V019Tests.cs)
        RunHeroSelectTests();      // 0.15: free hero selection (tests\HeroSelectTests.cs)
        RunUpgradeTests();         // 0.8: "(Improves during run)" (tests\UpgradeTests.cs)
        Run("start of game: no Passive Treasures -> no source, no reveal block", () => StartOfGamePassives(new string[0], new string[0], 1), null);
        Run("start of game: one player Passive revealed and applied", () => StartOfGamePassives(new[] { TreasureContent.SmallPouches }, new string[0], 1), null);
        Run("start of game: one opponent Passive revealed and applied", () => StartOfGamePassives(new string[0], new[] { TreasureContent.RobeOfTheApprentice }, 1), null);
        Run("start of game: one Passive on each side, opponent first when it starts", () => StartOfGamePassives(new[] { TreasureContent.SmallPouches }, new[] { TreasureContent.SmallBackpacks }, 2), null);
        Run("start of game: several Passives on each side (stats, draws, triggers)", () => StartOfGamePassives(
            new[] { TreasureContent.SmallPouches, TreasureContent.BattleStance, TreasureContent.RobeOfTheApprentice },
            new[] { TreasureContent.Recycling, TreasureContent.SmallBackpacks }, 1), null);
        Run("start of game: passives last all match and do not leak into the next match", PassivesDoNotLeak, null);
        Run("opponents: Passive and Active Treasures on the run schedule, valid and persisted", OpponentTreasures, null);
        Run("run: reaching 12 wins ends the run", TwelveWins, null);
        Run("run: reaching 3 losses ends the run", ThreeLosses, null);
        Run("run: abandon and history", AbandonAndHistory, null);
        Run("run: retiring at 2-1 is a retirement, not a defeat", RetireWithRecord, null);
        Run("saves: a backup left by a finished run (0.4) is never restored as a live run", StaleBackup, null);
        Run("retire 0.6: Back, idle screen and client 'retired' saves never end a run", BackIsNotRetire, null);
        Run("retire 0.6: closing and reopening Duels, returning after a match keep the run", ReopenKeepsRun, null);
        Run("retire 0.6: explicit confirmed retirement, cancelled retirement, duplicate callbacks", ConfirmedRetire, null);
        Run("retire 0.6: a retirement without a verified origin is refused", RetireNeedsOrigin, null);
        Run("recovery 0.6: a run retired by 0.5 without the player can be restored once, files kept", RecoverRetired, null);
        Run("end sequence 0.6: steps per ending (12 wins / 3 losses / retired), duplicate callbacks, skips", EndSequenceSteps, null);
        Run("end sequence 0.6: interrupted presentation never revives the run or grants anything", EndSequenceInterrupted, null);
        Run("end sequence 0.6: simulated chests (count by record, deterministic, visual only)", SimulatedChests, null);
        Run("loot 0.6.1: a saved 2-bucket offer is rebuilt with 3 when the run loads", IncompleteLootRebuilt, null);
        Run("recovery: crash mid-match is not a loss; the identical match is replayed", CrashRecovery, null);
        Run("recovery: plugin exception mid-match, then replay and finish, no duplicate reward", InterruptThenFinish, null);
        Run("recovery: concession counts as a loss", Concession, null);
        Run("run: determinism (same seed, same offers)", Determinism, null);
        Run("buckets: three themed buckets of three eligible cards", BucketRules, null);
        Run("saves: atomic write, backup restore, corrupt quarantine", Saves, null);
        Run("isolation: match effects do not leak into card definitions or the next match", Isolation, null);
        Run("ai: complete Duels matches with growing decks (random legal play, both seats)", CompleteMatches, null);
        Run("ai(real): SoloStone BotDriver+BotSearch plays both seats of Duels matches to the end", RealAi, null);

        RunHealthCapTests();       // 0.33.1 (tests/HealthCapTests.cs)
        RunRewardOrderTests();     // 0.31.1 (tests/RewardOrderTests.cs)
        RunDeckConditionTests();   // 0.31: Start of Game protection (tests\DeckConditionTests.cs)
        RunV030Tests();            // 0.30: Rewind, treasure playability, Assemble, build-aware opponents (tests\V030Tests.cs)
        RunTreasureSystemTests();  // 0.20: combinations, manifest pools, coverage gate (tests\TreasureTests.cs) - last: the gate reads every result
        bool filtered = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DUELS_ONLY"));   // 0.25: a filtered run never rewrites the data files
        if (!filtered) WriteStatus(statusOut);
        if (!filtered) WriteAvailability(Path.Combine(Path.GetDirectoryName(statusOut), "treasure-availability.tsv"));
        if (!filtered) File.WriteAllText(Path.Combine(Path.GetDirectoryName(statusOut), "hero-registry.tsv"),
            HeroRegistry.Tsv(HeroRegistry.Build(catalog, registry, id => EnginePool.HeroClasses(catalog.Card(id)))));
        Console.WriteLine();
        Console.WriteLine("PASSED " + passed + "  FAILED " + failed);
        foreach (var f in failures) Console.WriteLine("  FAIL " + f);
        return failed == 0 ? 0 : 1;
    }

    // ---- harness -------------------------------------------------------------------------------------------------------

    static void Run(string name, Action test, string contentId)
    {
        // Development aid (0.25): DUELS_ONLY="term;term" runs only tests whose name contains a term (others are not counted).
        var only = Environment.GetEnvironmentVariable("DUELS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(';').Any(t => t.Length > 0 && name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)) return;
        try
        {
            test();
            passed++;
            Console.WriteLine("ok   " + name);
            if (contentId != null && !contentResult.ContainsKey(contentId)) contentResult[contentId] = true;
        }
        catch (Exception e)
        {
            failed++;
            string why = e.GetBaseException().GetType().Name + ": " + e.GetBaseException().Message;
            failures.Add(name + " — " + why);
            Console.WriteLine("FAIL " + name + " — " + why);
            if (Environment.GetEnvironmentVariable("DUELS_VERBOSE") == "1") Console.WriteLine(e.GetBaseException().StackTrace);
            if (contentId != null) contentResult[contentId] = false;
        }
    }

    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    static void WriteStatus(string path)
    {
        var lines = new List<string> { "cardId\ttested\tkind\tname\ttype\timplemented\tplayable" };
        var sigOrPower = new HashSet<string>(contentResult.Keys);
        foreach (var e in registry.Entries.OrderBy(e => e.Kind).ThenBy(e => e.Id))
        {
            bool ok;
            bool tested = contentResult.TryGetValue(e.Id, out ok) ? ok : e.Kind == "Support" && registry.IsTested(e.Id);
            var c = catalog.Card(e.Id);
            lines.Add(e.Id + "\t" + (tested ? "yes" : "no") + "\t" + e.Kind + "\t" + (c == null ? "" : c.Name) + "\t" + (c == null ? "" : TypeName(c.CardType))
                + "\tyes\t" + (tested && e.Kind != "Support" ? "yes" : "no"));
        }
        File.WriteAllText(path, string.Join("\n", lines.ToArray()) + "\n");
    }

    /// <summary>0.7 treasure metadata, kept apart: historically available (final Duels season data), present in the client
    /// (card data and art in this client), gameplay implemented (scripted), eligible for selection (implemented AND passing
    /// its headless test; there are no unlock conditions offline), and known issues (script notes).</summary>
    static void WriteAvailability(string path)
    {
        var lines = new List<string> { "cardId\tname\tkind\thero\thistorically_available\tin_client\timplemented\teligible\tnotes" };
        var signature = new Dictionary<string, string>();
        foreach (var h in catalog.Heroes) foreach (var t in h.Treasures) signature[t] = h.HeroCardId;
        var ids = new SortedSet<string>(signature.Keys, StringComparer.Ordinal);
        foreach (var e in registry.Entries.Where(e => e.Kind == "Passive" || e.Kind == "Active")) ids.Add(e.Id);
        foreach (var id in ids)
        {
            var c = catalog.Card(id);
            var e = registry.Entry(id);
            string kind = signature.ContainsKey(id) ? "Signature" : e != null ? e.Kind : "?";
            lines.Add(id + "\t" + (c == null ? "" : c.Name) + "\t" + kind + "\t" + (signature.ContainsKey(id) ? signature[id] : "") + "\t"
                + (signature.ContainsKey(id) ? "yes (final season loadout)" : "yes (PVPDR treasure card)") + "\t" + (c != null ? "yes" : "no") + "\t"
                + (registry.IsImplemented(id) ? "yes" : "no") + "\t" + (registry.IsPlayable(id) ? "yes" : "no") + "\t"
                + (e == null ? "not scripted yet" : (e.Notes ?? "").Replace("\t", " ")));
        }
        File.WriteAllText(path, string.Join("\n", lines.ToArray()) + "\n");
    }

    static string TypeName(int t) { return t == 3 ? "HERO" : t == 4 ? "MINION" : t == 5 ? "SPELL" : t == 7 ? "WEAPON" : t == 10 ? "HERO_POWER" : t == 6 ? "ENCHANTMENT" : t.ToString(); }

    // ---- Passive and Active Treasures ---------------------------------------------------------------------------------

    static Game TreasureGame()
    {
        var deck = Enumerable.Repeat(filler, 25).ToList();
        return NewGame(TuralyonContent.BringOnRecruits, 30, deck, deck);
    }

    static void EndTurn(Game g) { Process(g, EndTurnTask.Any(g.CurrentPlayer)); }

    /// <summary>Puts the card in hand and plays it (on 'target' when given; else the first legal play).</summary>
    static IPlayable Play(Game g, Controller p, string id, ICharacter target)
    {
        Mana(p, 10);
        var card = ToHand(p, id);
        var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && (target == null || o.Target == target));
        Check(option != null, "no play option for " + id + (target == null ? "" : " on " + target.Card.Id));
        Process(g, option);
        return card;
    }

    /// <summary>Casts any simple spell of the given school that the engine lets the player cast without a target.</summary>
    static string CastSpellOfSchool(Game g, Controller p, string school)
    {
        // SoloStone 0.3.0 gave ~540 older spells their school back: try Standard spells first and do not stop at 40.
        foreach (var c in pool.All.Where(c => c.Type == "SPELL" && c.SpellSchool == school && c.Implemented && c.Cost <= 4)
            .OrderBy(c => c.StandardLegal ? 0 : 1).ThenBy(c => (c.Text ?? "").Length).ThenBy(c => c.Id))
        {
            Mana(p, 10);
            var card = ToHand(p, c.Id);
            var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && o.Target == null);
            if (option == null || !g.Process(option)) continue;
            for (int guard = 0; guard < 5 && g.GetPendingDecisions().Any(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options); guard++)
            {
                var d = g.GetPendingDecisions().First(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
                string error; g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, new[] { d.Options[0].OptionId }), out error);
            }
            return c.Id;
        }
        throw new Exception("no castable " + school + " spell found in the pool");
    }

    static void ApplyPassive(Game g, string passive)
    {
        var applied = registry.ApplyPassivesNow(g.Player1, new[] { passive }, false);
        Check(applied.Count == 1, passive + " not applied: " + string.Join("; ", registry.Log.ToArray()));
    }

    static void TestSmallPouches()
    {
        var g = TreasureGame(); var p = g.Player1; int hand = p.HandZone.Count;
        ApplyPassive(g, TreasureContent.SmallPouches);
        Check(p.HandZone.Count == hand + 1, "Small Pouches drew " + (p.HandZone.Count - hand));
    }

    static void TestSmallBackpacks()
    {
        var g = TreasureGame(); var p = g.Player1; int hand = p.HandZone.Count;
        ApplyPassive(g, TreasureContent.SmallBackpacks);
        Check(p.HandZone.Count == hand + 2, "Small Backpacks drew " + (p.HandZone.Count - hand));
    }

    static void TestRobe()
    {
        var g = TreasureGame(); var p = g.Player1; int before = p.CurrentSpellPower;
        ApplyPassive(g, TreasureContent.RobeOfTheApprentice);
        Check(p.CurrentSpellPower == before + 1, "spell power " + p.CurrentSpellPower);
        int hp = g.Player2.Hero.Health;
        Play(g, p, TreasureContent.PureCold, null);
        Check(g.Player2.Hero.Health == hp - 9, "Pure Cold with Spell Damage +1 dealt " + (hp - g.Player2.Hero.Health));
    }

    static void TestRecycling()
    {
        var g = TreasureGame(); var p = g.Player1;
        ApplyPassive(g, TreasureContent.Recycling);
        var m = ToBoard(p, filler); int armor = p.Hero.Armor;
        Play(g, p, TreasureContent.NecroticPoison, m);
        Check(m.Zone != p.BoardZone, "minion survived");
        Check(p.Hero.Armor == armor + 1, "armor " + armor + " -> " + p.Hero.Armor);
        var m2 = ToBoard(p, filler);
        Play(g, p, TreasureContent.NecroticPoison, m2);
        Check(p.Hero.Armor == armor + 2, "second death armor " + p.Hero.Armor);
        var e = ToBoard(g.Player2, filler);
        Play(g, p, TreasureContent.NecroticPoison, e);
        Check(e.Zone != g.Player2.BoardZone, "Necrotic Poison did not destroy the enemy minion");
        Check(p.Hero.Armor == armor + 2, "enemy death gave armor");
    }

    static void TestFireshaper()
    {
        var g = TreasureGame(); var p = g.Player1;
        ApplyPassive(g, TreasureContent.Fireshaper);
        int hp = g.Player2.Hero.Health;
        int coins = p.HandZone.Count(c => c.Card.Id == TreasureContent.Coin);
        Play(g, p, TreasureContent.BagOfCoins, null);
        Check(g.Player2.Hero.Health == hp - 1, "Fireshaper dealt " + (hp - g.Player2.Hero.Health));
        Check(p.HandZone.Count(c => c.Card.Id == TreasureContent.Coin) == coins + 3, "Bag of Coins gave " + (p.HandZone.Count(c => c.Card.Id == TreasureContent.Coin) - coins));
    }

    static void TestCrystalGem()
    {
        var g = TreasureGame(); var p = g.Player1;
        ApplyPassive(g, TreasureContent.CrystalGem);
        p.BaseMana = 2; g.Player2.BaseMana = 2;
        EndTurn(g); EndTurn(g);
        Check(p.RemainingMana == p.BaseMana + 1, "1st turn: " + p.RemainingMana + " of " + p.BaseMana);
        EndTurn(g); EndTurn(g);
        Check(p.RemainingMana == p.BaseMana + 1, "2nd turn: " + p.RemainingMana + " of " + p.BaseMana);
        EndTurn(g); EndTurn(g);
        Check(p.RemainingMana == p.BaseMana, "3rd turn: " + p.RemainingMana + " of " + p.BaseMana);
    }

    static void TestBattleStance()
    {
        var g = TreasureGame(); var p = g.Player1;
        ApplyPassive(g, TreasureContent.BattleStance);
        EndTurn(g); EndTurn(g);
        Check(p.Hero.AttackDamage == 2, "hero attack on own turn " + p.Hero.AttackDamage);
        EndTurn(g);
        Check(p.Hero.AttackDamage == 0, "hero attack on enemy turn " + p.Hero.AttackDamage);
        EndTurn(g);
        Check(p.Hero.AttackDamage == 2, "hero attack on the next own turn " + p.Hero.AttackDamage);
    }

    static void TestInvigoratingLight()
    {
        var g = TreasureGame(); var p = g.Player1;
        ApplyPassive(g, TreasureContent.InvigoratingLight);
        var m = ToBoard(p, filler);
        int minionHp = m.Health, heroHp = p.Hero.Health;
        string holy = CastSpellOfSchool(g, p, "HOLY");
        Check(m.Zone == p.BoardZone && m.Health == minionHp + 1, "minion health " + minionHp + " -> " + m.Health + " after " + holy);
        int now = m.Health;
        Play(g, p, TreasureContent.MageArmor, null);
        Check(m.Health == now, "non-Holy spell triggered Invigorating Light");
    }

    static void TestCannibalism()
    {
        var g = TreasureGame(); var p = g.Player1;
        ApplyPassive(g, TreasureContent.Cannibalism);
        var a = ToBoard(p, filler); var b = ToBoard(p, filler); var c = ToBoard(p, filler); var far = ToBoard(p, filler);
        int atk = a.AttackDamage;
        Play(g, p, TreasureContent.NecroticPoison, b);
        Check(a.AttackDamage == atk + 1 && c.AttackDamage == atk + 1, "neighbours " + a.AttackDamage + "/" + c.AttackDamage);
        Check(far.AttackDamage == atk, "non-adjacent minion buffed");
    }

    static void TestHuntersInsight()
    {
        var g = TreasureGame(); var p = g.Player1;
        var other = ToHand(p, filler); int cost = other.Cost;
        Play(g, p, TreasureContent.HuntersInsight, null);
        Check(other.Cost == cost - 1, "Hunter's Insight cost " + cost + " -> " + other.Cost);
    }

    static void TestSuperchargeBloodMoon(string which)
    {
        var g = TreasureGame(); var p = g.Player1;
        var m = ToBoard(p, filler); int hp = m.Health, at = m.AttackDamage;
        if (which == "supercharge")
        {
            Play(g, p, TreasureContent.Supercharge, null);
            Check(m.Health == hp + 2 && m.AttackDamage == at, "Supercharge " + m.AttackDamage + "/" + m.Health);
        }
        else
        {
            Play(g, p, TreasureContent.BloodMoon, null);
            Check(m.Health == hp + 1 && m.AttackDamage == at + 1 && m[GameTag.LIFESTEAL] == 1, "Blood Moon " + m.AttackDamage + "/" + m.Health + " lifesteal=" + m[GameTag.LIFESTEAL]);
        }
    }

    static void TestMageArmor()
    {
        var g = TreasureGame(); var p = g.Player1; int armor = p.Hero.Armor;
        Play(g, p, TreasureContent.MageArmor, null);
        Check(p.Hero.Armor == armor + 10, "Mage Armor " + p.Hero.Armor);
    }

    static void TestMindpocalypse()
    {
        var g = TreasureGame(); var p = g.Player1; var o = g.Player2;
        p.BaseMana = 5; p.UsedMana = 0; p.TemporaryMana = 0;
        int ph = p.HandZone.Count, oh = o.HandZone.Count, om = o.BaseMana;
        var mind = ToHand(p, TreasureContent.Mindpocalypse);
        Process(g, p.Options().OfType<PlayCardTask>().First(x => x.Source == mind));
        Check(p.HandZone.Count == ph + 2 && o.HandZone.Count == Math.Min(10, oh + 2), "Mindpocalypse hands " + p.HandZone.Count + "/" + o.HandZone.Count);
        Check(p.BaseMana == 6 && o.BaseMana == Math.Min(10, om + 1), "Mindpocalypse mana " + p.BaseMana + "/" + o.BaseMana);
    }

    static void TestSowTheSeeds()
    {
        var g = TreasureGame(); var p = g.Player1;
        var deckMinion = p.DeckZone.OfType<Minion>().First(); int dAtk = deckMinion.AttackDamage, dHp = deckMinion.Health;
        Play(g, p, TreasureContent.SowTheSeeds, null);
        Check(deckMinion.AttackDamage == dAtk + 1 && deckMinion.Health == dHp + 1, "Sow the Seeds " + deckMinion.AttackDamage + "/" + deckMinion.Health);
    }

    static void TestWand()
    {
        var g = TreasureGame(); var o = g.Player2;
        ToBoard(o, filler); ToBoard(o, filler);
        Play(g, g.Player1, TreasureContent.WandOfDisintegration, null);
        Check(o.BoardZone.Count == 0, "Wand left " + o.BoardZone.Count);
    }

    static void TestPureCold()
    {
        var g = TreasureGame(); int hp = g.Player2.Hero.Health;
        Play(g, g.Player1, TreasureContent.PureCold, null);
        Check(g.Player2.Hero.Health == hp - 8 && g.Player2.Hero.IsFrozen, "Pure Cold " + (hp - g.Player2.Hero.Health) + " frozen=" + g.Player2.Hero.IsFrozen);
    }

    static void TestBagOfStuffing()
    {
        var g = TreasureGame(); var p = g.Player1;
        Play(g, p, TreasureContent.BagOfStuffing, null);
        Check(p.HandZone.Count == 10, "Bag of Stuffing hand " + p.HandZone.Count);
    }

    static void TestAstralPortal()
    {
        var g = TreasureGame(); var p = g.Player1; int board = p.BoardZone.Count;
        Play(g, p, TreasureContent.AstralPortal, null);
        Check(p.BoardZone.Count == board + 1 && p.BoardZone[p.BoardZone.Count - 1].Card.Rarity == Rarity.LEGENDARY, "Astral Portal board " + p.BoardZone.Count);
    }

    static void TestEmbers()
    {
        var g = TreasureGame(); var o = g.Player2; int before = o.Hero.Health + o.Hero.Armor;
        Play(g, g.Player1, TreasureContent.EmbersOfRagnaros, null);
        int dealt = before - (o.Hero.Health + o.Hero.Armor);
        Check(dealt == 24 || o.Hero.Health <= 0, "Embers dealt " + dealt);
    }

    /// <summary>Treasure rounds are no longer skipped: a passive after round 1, an active after round 2; the passive is
    /// carried into every later match setup, the active is added to the match deck, both survive save and resume.</summary>
    static void TreasureRewards()
    {
        string folder = Work("treasures");
        var m = ReadyRun(folder, 4321);
        var s1 = m.PrepareMatch(); m.MarkMatchStarted(s1); m.RecordResult("WON");
        Check(m.Current.PendingOffers.Count == 1 && m.Current.BucketDue == 1 && m.CurrentOffer.Kind == "Passive" && m.CurrentOffer.Treasures.Count == 3,   // 0.31.1: buckets follow the treasure
            "round 1 offers: " + string.Join(",", m.Current.PendingOffers.Select(o => o.Kind + "(" + o.Treasures.Count + ")").ToArray()));
        Check(m.CurrentOffer.Treasures.All(registry.IsPlayable) && m.CurrentOffer.Pool == "Passive1", "passive offer pool " + m.CurrentOffer.Pool);
        string passive = m.CurrentOffer.Treasures[0];
        m.ChooseReward(0);
        Check(m.Current.PassiveTreasures.SequenceEqual(new[] { passive }) && m.CurrentOffer.Kind == "Bucket", "passive kept, bucket next");
        Check(m.CurrentOffer.Buckets.All(b => !string.IsNullOrEmpty(b.LabelCardId) && catalog.Card(b.LabelCardId) != null),
            "bucket without an original label: " + string.Join(",", m.CurrentOffer.Buckets.Select(b => b.Theme + "=" + (b.LabelCardId ?? "-")).ToArray()));
        m.ChooseReward(2);
        var s2 = m.PrepareMatch();
        Check(s2.PlayerPassives.SequenceEqual(new[] { passive }), "match 2 passives");
        var g2 = GameFor(s2);
        Check(registry.ApplyPassivesNow(g2.Player1, s2.PlayerPassives).Count == 1, "passive not applied in match 2");
        m.MarkMatchStarted(s2); m.RecordResult("LOST");
        Check(m.CurrentOffer != null && m.CurrentOffer.Kind == "Active" && m.CurrentOffer.Pool == "Active1" && m.CurrentOffer.Treasures.All(registry.IsPlayable),
            "round 2 offer " + (m.CurrentOffer == null ? "none" : m.CurrentOffer.Kind + "/" + m.CurrentOffer.Pool));
        string active = m.CurrentOffer.Treasures[1];
        m.ChooseReward(1);
        Check(m.Current.ActiveTreasures.SequenceEqual(new[] { active }), "active not kept");
        Check(m.CurrentOffer.Kind == "Bucket", "bucket after the active");
        m.ChooseReward(0);
        // save and restart: everything survives, the next match uses it, nothing is granted twice
        var resumed = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        var state = resumed.LoadCurrent();
        Check(state.PassiveTreasures.SequenceEqual(new[] { passive }) && state.ActiveTreasures.SequenceEqual(new[] { active }) && state.RewardHistory.Count == 4,
            "resume lost treasures / history " + state.RewardHistory.Count);
        Check(state.Phase == RunPhase.Ready && state.PendingOffers.Count == 0, "resume phase " + state.Phase);
        var s3 = resumed.PrepareMatch();
        Check(s3.PlayerDeck.Count == 15 + 6 + 1 + 1 && s3.PlayerDeck.Contains(active) && s3.PlayerPassives.Contains(passive) && s3.PlayerHealth == 30,
            "match 3 setup deck " + s3.PlayerDeck.Count + " health " + s3.PlayerHealth);
        var g3 = GameFor(s3);
        Check(g3.Player1.DeckZone.Count + g3.Player1.HandZone.Count == s3.PlayerDeck.Count, "engine deck " + (g3.Player1.DeckZone.Count + g3.Player1.HandZone.Count));
        Check(g3.Player1.DeckZone.Concat(g3.Player1.HandZone).Any(c => c.Card.Id == active), "active treasure not in the engine deck");
        // round 3 is a passive round again (Pool 2), round 4 an Active Pool 2 round
        resumed.MarkMatchStarted(s3); resumed.RecordResult("WON");
        Check(resumed.CurrentOffer != null, "no offer after round 3: " + string.Join(" | ", resumed.Log.Skip(Math.Max(0, resumed.Log.Count - 6)).ToArray()));
        Check(resumed.CurrentOffer.Kind == "Passive" && resumed.CurrentOffer.Pool == "Passive2" && !resumed.CurrentOffer.Treasures.Contains(passive),
            "round 3 offer " + resumed.CurrentOffer.Kind + "/" + resumed.CurrentOffer.Pool);

    }

    // ---- start of game (0.5) -----------------------------------------------------------------------------------------

    /// <summary>A real opening: History on, mulligan on. The passives are added the way MatchBridge does it (before
    /// MainBegin), then both mulligans are answered and the engine's own MainBegin resolves them.</summary>
    static Game OpeningGame(int startPlayer)
    {
        var deck = Enumerable.Repeat(filler, 25).ToList();
        var config = new GameConfig
        {
            Player1HeroCard = EngineCards.HeroForMatch(catalog.Card(TuralyonContent.Hero), catalog.Card(TuralyonContent.BringOnRecruits), 30),
            Player1HeroClass = CardClass.PALADIN, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = MatchConfigurator.Cards(deck), Player2Deck = MatchConfigurator.Cards(deck),
            FormatType = FormatType.FT_WILD, StartPlayer = startPlayer, Shuffle = false, SkipMulligan = false,
            History = true, Logging = false, RandomSeed = 11
        };
        config.Player1HeroCard.Implemented = true;
        var g = new Game(config);
        g.StartGame();
        return g;
    }

    static void AnswerMulligans(Game g)
    {
        // As SoloStone answers them (NativeMatch: ChooseTask through Game.Process), keeping every card.
        foreach (var p in new[] { g.Player1, g.Player2 })
            if (p.MulliganState == Mulligan.INPUT) Process(g, ChooseTask.Mulligan(p, new List<int>()));
        Check(g.Player1.MulliganState == Mulligan.DONE && g.Player2.MulliganState == Mulligan.DONE, "mulligan not done: " + g.Player1.MulliganState + "/" + g.Player2.MulliganState + " step " + g.Step);
        // SoloStone (NativeMatch.ResolveHumanChoice) then calls MainBegin itself: the Start of Game step.
        if (g.Step == Step.BEGIN_MULLIGAN) g.MainBegin();
    }

    static void StartOfGamePassives(string[] mine, string[] theirs, int startPlayer)
    {
        var g = OpeningGame(startPlayer);
        Check(g.GetPendingDecisions().Any(d => d.Kind == SabberStoneCore.Model.Decisions.DecisionKind.Mulligan), "no mulligan pending");
        int hand1 = g.Player1.HandZone.Count, hand2 = g.Player2.HandZone.Count, sp2 = g.Player2.CurrentSpellPower;
        var a = registry.AddPassiveSources(g.Player1, mine, false);
        var b = registry.AddPassiveSources(g.Player2, theirs, false);
        Check(a.Count == mine.Length && b.Count == theirs.Length, "sources " + a.Count + "/" + b.Count + " " + string.Join("; ", registry.Log.ToArray()));
        Check(a.All(x => x.Controller == g.Player1) && b.All(x => x.Controller == g.Player2), "source owner");
        Check(a.Concat(b).All(x => x.Zone == x.Controller.SetasideZone && x[StartOfGameRules.Pending] == 1), "sources must wait in SETASIDE, pending");
        int mark = g.PowerHistory.Full.Count;
        AnswerMulligans(g);
        Check(g.GetPendingDecisions().All(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Mulligan) && g.Turn >= 1, "game did not leave the mulligan: " + g.Step);
        var all = a.Concat(b).ToList();
        Check(all.All(x => x[StartOfGameRules.Pending] != 1), "a source was not resolved: " + string.Join(",", all.Select(x => x.Card.Id + "=" + x[StartOfGameRules.Pending] + "@" + x.Zone).ToArray()));
        // Each passive card: created (FULL_ENTITY) and resolved in a TRIGGER block sourced by itself, effect index -1,
        // no keyword: the shape SoloStone presents as the client Start of Game reveal + history tile.
        var history = g.PowerHistory.Full;
        var created = new HashSet<int>(history.OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>().Select(f => f.Entity.Id));
        Check(all.All(x => created.Contains(x.Id)), "a passive card was never created in the history");
        var blocks = history.Skip(mark).OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Where(x => x.BlockType == BlockType.TRIGGER && all.Any(p => p.Id == x.Source)).ToList();
        Check(blocks.Count == all.Count, "Start of Game blocks " + blocks.Count + " for " + all.Count + " passives");
        Check(blocks.All(x => (x.EffectIndex ?? -1) == -1 && !x.TriggerKeyword.HasValue), "block shape");
        var order = blocks.Select(x => all.First(p => p.Id == x.Source)).ToList();
        var first = g.FirstPlayer;
        int firstCount = order.TakeWhile(p => p.Controller == first).Count();
        Check(firstCount == all.Count(p => p.Controller == first), "first player's passives must resolve first");
        // effects (the first player also drew for turn 1)
        int draw1 = mine.Count(x => x == TreasureContent.SmallPouches) + 2 * mine.Count(x => x == TreasureContent.SmallBackpacks);
        int draw2 = theirs.Count(x => x == TreasureContent.SmallPouches) + 2 * theirs.Count(x => x == TreasureContent.SmallBackpacks);
        int turnDraw1 = g.CurrentPlayer == g.Player1 ? 1 : 0, turnDraw2 = g.CurrentPlayer == g.Player2 ? 1 : 0;
        Check(g.Player1.HandZone.Count == Math.Min(10, hand1 + draw1 + turnDraw1), "player hand " + g.Player1.HandZone.Count + " expected " + (hand1 + draw1 + turnDraw1));
        Check(g.Player2.HandZone.Count == Math.Min(10, hand2 + draw2 + turnDraw2), "opponent hand " + g.Player2.HandZone.Count + " expected " + (hand2 + draw2 + turnDraw2));
        if (theirs.Contains(TreasureContent.RobeOfTheApprentice)) Check(g.Player2.CurrentSpellPower == sp2 + 1, "opponent Spell Damage " + g.Player2.CurrentSpellPower);
        if (mine.Contains(TreasureContent.BattleStance))
            Check(g.Player1.AppliedEnchantments != null && g.Player1.AppliedEnchantments.Any(e => e.Card.Id == TreasureContent.BattleStanceE), "Battle Stance enchantment missing");
        if (theirs.Contains(TreasureContent.Recycling))
        {
            int recyclingId = b.First(x => x.Card.Id == TreasureContent.Recycling).Id;
            Check(g.Player2.AppliedEnchantments != null && g.Player2.AppliedEnchantments.Any(e => e.Card.Id == TreasureContent.RecyclingE && e.Creator != null && e.Creator.Id == recyclingId),
                "Recycling enchantment missing or not created by the passive card");
        }
        if (all.Count == 0)
            Check(!g.IdEntityDic.Values.Any(e => e.Card.Id.Contains("_Passive")), "no passive may be invented");
    }

    static void PassivesDoNotLeak()
    {
        var g = OpeningGame(1);
        registry.AddPassiveSources(g.Player1, new[] { TreasureContent.BattleStance, TreasureContent.Recycling }, false);
        AnswerMulligans(g);
        // Battle Stance still works several turns later (enchantment kept for the whole match)
        if (g.CurrentPlayer != g.Player1) EndTurn(g);
        EndTurn(g); EndTurn(g);
        Check(g.CurrentPlayer == g.Player1 && g.Player1.Hero.AttackDamage >= 2, "Battle Stance on a later turn: attack " + g.Player1.Hero.AttackDamage);
        // next match without passives: nothing carried over
        var g2 = OpeningGame(1);
        AnswerMulligans(g2);
        Check(g2.Player1.AppliedEnchantments == null || !g2.Player1.AppliedEnchantments.Any(e => e.Card.Id.StartsWith("PVPDR_")), "passive leaked into the next match");
        Check(!g2.IdEntityDic.Values.Any(e => e.Card.Id.Contains("_Passive")), "passive card leaked");
        Check(g2.Player1.Hero.AttackDamage == 0, "hero attack leaked");
    }

    static void OpponentTreasures()
    {
        string folder = Work("opp-treasures");
        var m = ReadyRun(folder, 9876);
        var s1 = m.PrepareMatch();
        Check(s1.Opponent.Passives.Count == 0 && s1.Opponent.ActiveTreasures.Count == 0, "match 1 opponent must have no treasures yet");
        m.MarkMatchStarted(s1); m.RecordResult("WON");
        while (m.CurrentOffer != null) m.ChooseReward(0);
        var s2 = m.PrepareMatch();
        Check(s2.Opponent.Passives.Count == 1 && registry.IsPlayable(s2.Opponent.Passives[0]) && registry.Entry(s2.Opponent.Passives[0]).Kind == "Passive"
            && s2.Opponent.Passives[0].StartsWith("PVPDR_"), "match 2 opponent passive: " + string.Join(",", s2.Opponent.Passives.ToArray()));
        // persisted with the run (NextOpponent) and identical after a restart
        var resumed = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        resumed.LoadCurrent();
        var r2 = resumed.PrepareMatch();
        Check(r2.Opponent.Passives.SequenceEqual(s2.Opponent.Passives), "opponent passives not persisted");
        // the engine game accepts them: sources are created and resolved for the AI seat
        var g = OpeningGameFor(r2);
        var sources = registry.AddPassiveSources(g.Player2, r2.Opponent.Passives);
        Check(sources.Count == 1, "opponent source " + string.Join("; ", registry.Log.ToArray()));
        AnswerMulligans(g);
        Check(sources[0][StartOfGameRules.Pending] != 1, "opponent passive not resolved");
        // after round 2 an Active Treasure is part of the opponent's deck
        resumed.MarkMatchStarted(r2); resumed.RecordResult("LOST");
        while (resumed.CurrentOffer != null) resumed.ChooseReward(0);
        var s3 = resumed.PrepareMatch();
        Check(s3.Opponent.ActiveTreasures.Count == 1 && s3.Opponent.Deck.Contains(s3.Opponent.ActiveTreasures[0]) && registry.IsPlayable(s3.Opponent.ActiveTreasures[0]),
            "match 3 opponent active: " + string.Join(",", s3.Opponent.ActiveTreasures.ToArray()));
        Check(s3.Opponent.Passives.Count == 1, "match 3 opponent passives " + s3.Opponent.Passives.Count);
    }

    static Game OpeningGameFor(MatchSetup setup)
    {
        var config = new GameConfig { FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = true, SkipMulligan = false, History = true, Logging = false };
        MatchConfigurator.Apply(config, setup, catalog);
        var g = new Game(config);
        g.StartGame();
        return g;
    }

    // ---- engine helpers ----------------------------------------------------------------------------------------------

    /// <summary>true = games are built with Power History on, as in the client (the default headless games have it off).</summary>
    static bool HistoryGames;

    static Game NewGame(string power, int health, IList<string> p1Deck, IList<string> p2Deck)
    {
        var config = new GameConfig
        {
            Player1HeroCard = EngineCards.HeroForMatch(catalog.Card(TuralyonContent.Hero), catalog.Card(power), health),
            Player1HeroClass = CardClass.PALADIN,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = MatchConfigurator.Cards(p1Deck ?? Enumerable.Repeat(filler, 20)),
            Player2Deck = MatchConfigurator.Cards(p2Deck ?? Enumerable.Repeat(filler, 20)),
            FormatType = FormatType.FT_WILD,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            History = HistoryGames,
            Logging = false,
            RandomSeed = 7
        };
        config.Player1HeroCard.Implemented = true;
        var game = new Game(config);
        game.StartGame();
        Mana(game.Player1, 10);
        return game;
    }

    static void Mana(Controller p, int crystals) { p.BaseMana = crystals; p.TemporaryMana = 0; p.UsedMana = 0; p.OverloadLocked = 0; p.OverloadOwed = 0; }

    static IPlayable Create(Controller player, string id, IZone zone)
    {
        var card = Cards.FromId(id);
        int eid = -1, pos = -1; IEntity creator = null;
        return Entity.FromCard(ref player, ref card, null, ref zone, ref eid, ref pos, ref creator);
    }

    static IPlayable ToHand(Controller p, string id) { return Create(p, id, p.HandZone); }

    static Minion ToBoard(Controller p, string id)
    {
        var m = (Minion)Create(p, id, null);
        Generic.SummonBlock(p.Game, m, -1, p.Hero);
        return m;
    }

    static void Process(Game g, PlayerTask t) { Check(g.Process(t), "engine refused " + t); }

    static string Legendary(string cls)
    {
        return pool.All.Where(c => c.Type == "MINION" && c.IsLegendary && c.Implemented && c.Collectible && (c.Class == "NEUTRAL" || c.Class == cls) && c.Cost <= 8)
            .Select(c => c.Id).OrderBy(id => id).First();
    }

    static string OfRace(string race) // a simple minion of a race
    {
        return pool.All.Where(c => c.Type == "MINION" && c.Races.Count == 1 && c.Races[0] == race && c.Implemented && c.Collectible && c.Class == "NEUTRAL")
            .OrderBy(c => (c.Text ?? "").Length).ThenBy(c => c.Id).Select(c => c.Id).First();
    }

    // ---- content ---------------------------------------------------------------------------------------------------------

    static void Catalog()
    {
        Check(catalog.MaxWins == 12 && catalog.MaxLosses == 3 && catalog.MaxHeroesOffered == 6, "season limits");
        Check(catalog.Heroes.Count == 20, "20 heroes, got " + catalog.Heroes.Count);
        Check(catalog.Heroes.All(h => h.Powers.Count == 3 && h.Treasures.Count == 6), "3 powers + 6 treasures per hero");
        var t = catalog.Hero(TuralyonContent.Hero);
        Check(t != null && t.Powers.Contains(TuralyonContent.BringOnRecruits) && t.Treasures.Contains(TuralyonContent.SuLeadfoot), "Turalyon loadout ids");
    }

    static void Overlay()
    {
        foreach (var e in registry.Entries)
        {
            var card = EngineCards.Get(e.Id);
            Check(card != null, e.Id + " not registered");
            Check(!card.Collectible, e.Id + " must not be collectible");
            // 0.20: engine-scripted treasures (Deathcharger, Golden Kobold) are offered as they are, not rebuilt from the catalog
            var cc = catalog.Card(e.Id);
            Check(cc != null ? card.AssetId == cc.Dbf : e.Configure == null && card.Implemented, e.Id + " database id differs from the client / engine card not scripted");
        }
        Check(!Cards.All.Where(c => c.Collectible).Any(c => c.Id.StartsWith("PVPDR")), "a PVPDR card is collectible in the engine");
        Check(!SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds.Any(id => id.StartsWith("PVPDR")), "PVPDR leaked into Standard");
    }

    static void HeroSetup()
    {
        var g = NewGame(TuralyonContent.ModestAspirations, 35, null, null);
        Check(g.Player1.Hero.Card.Id == TuralyonContent.Hero, "hero id " + g.Player1.Hero.Card.Id);
        Check(g.Player1.Hero.Health == 35 && g.Player1.Hero.BaseHealth == 35, "health " + g.Player1.Hero.Health);
        Check(g.Player1.Hero.HeroPower.Card.Id == TuralyonContent.ModestAspirations, "power " + g.Player1.Hero.HeroPower.Card.Id);
        Check(EngineCards.Get(TuralyonContent.Hero).Health == 20, "registered hero definition was modified");
    }

    static void BringOnRecruits()
    {
        var g = NewGame(TuralyonContent.BringOnRecruits, 20, null, null);
        var p = g.Player1;
        int hand = p.HandZone.Count;
        Process(g, HeroPowerTask.Any(p));
        Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Id == TuralyonContent.Recruit, "recruit not summoned");
        Check(p.HandZone.Count == hand + 1 && p.HandZone[p.HandZone.Count - 1].Card.Id == TuralyonContent.Recruit, "recruit not added to hand");
        Check(p.RemainingMana == 8, "cost 2, remaining " + p.RemainingMana);
    }

    static void FromGoldenLight()
    {
        var g = NewGame(TuralyonContent.FromGoldenLight, 20, null, null);
        var p = g.Player1;
        Check(!p.Options().Any(o => o is HeroPowerTask), "usable before any friendly minion died");
        var m = ToBoard(p, filler);
        m.ToBeDestroyed = true;
        g.DeathProcessingAndAuraUpdate();
        Check(p.BoardZone.Count == 0, "minion should be dead");
        Check(p.Options().Any(o => o is HeroPowerTask), "not usable after a friendly minion died");
        Process(g, HeroPowerTask.Any(p));
        Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Id == filler, "minion not resurrected");
        Check(p.BoardZone[0].Health == 1, "health " + p.BoardZone[0].Health);
    }

    static void Probe()
    {
        var e = EngineCards.Get(TuralyonContent.ModestAspirationsEnchant);
        Console.WriteLine("  probe enchant type=" + e.Type + " power=" + (e.Power != null) + " enchant=" + (e.Power != null && e.Power.Enchant != null)
            + " effects=" + (e.Power != null && e.Power.Enchant != null ? e.Power.Enchant.Effects.Length : -1));
        var hp = EngineCards.Get(TuralyonContent.ModestAspirations);
        Console.WriteLine("  probe power task=" + (hp.Power == null || hp.Power.PowerTask == null ? "null" : hp.Power.PowerTask.GetType().Name) + " mustTarget=" + hp.MustHaveTargetToPlay);
        var g = NewGame(TuralyonContent.ModestAspirations, 20, null, null);
        var m = ToBoard(g.Player2, filler);
        Console.WriteLine("  probe before " + m.AttackDamage + "/" + m.Health);
        IPlayable creator = g.Player1.Hero; IEntity target = m; Game game = g;
        Generic.AddEnchantmentBlock(ref game, ref e, ref creator, target, -1, -1, 0);
        Console.WriteLine("  probe direct " + m.AttackDamage + "/" + m.Health + " effects=" + string.Join(";", e.Power.Enchant.Effects.Select(x => x.ToString()).ToArray())
            + " useScript=" + e.Power.Enchant.UseScriptTag + " oneTurn=" + e.Power.Enchant.IsOneTurnEffect + " native=" + string.Join(",", m.NativeTags.Select(kv => kv.Key + "=" + kv.Value).ToArray()));
        var bless = Cards.FromId("CS2_087e"); var m3 = ToBoard(g.Player2, filler); IEntity t3 = m3;
        Generic.AddEnchantmentBlock(ref game, ref bless, ref creator, t3, -1, -1, 0);
        Console.WriteLine("  probe blessing of might " + m3.AttackDamage + "/" + m3.Health);
        var m2 = ToBoard(g.Player2, filler);
        g.Process(HeroPowerTask.Any(g.Player1, m2));
        Console.WriteLine("  probe via power " + m2.AttackDamage + "/" + m2.Health + " exhausted=" + g.Player1.Hero.HeroPower.IsExhausted);
    }

    static void ModestAspirations()
    {
        var g = NewGame(TuralyonContent.ModestAspirations, 20, null, null);
        var p = g.Player1;
        var enemy = ToBoard(g.Player2, Legendary("WARRIOR"));
        enemy[GameTag.DAMAGE] = Math.Min(1, enemy.Health - 1);
        Check(p.Options().OfType<HeroPowerTask>().Any(t => t.Target == enemy), "no hero power option targeting the minion: "
            + string.Join(",", p.Options().OfType<HeroPowerTask>().Select(t => t.Target == null ? "none" : t.Target.Card.Id).ToArray()));
        Process(g, HeroPowerTask.Any(p, enemy));
        Check(enemy.AttackDamage == 3 && enemy.Health == 3, "stats " + enemy.AttackDamage + "/" + enemy.Health + " ench=" +
            string.Join(",", enemy.AppliedEnchantments == null ? new string[0] : enemy.AppliedEnchantments.Select(x => x.Card.Id).ToArray()));
        Check(!p.Options().Any(o => o is HeroPowerTask), "usable twice in a turn");
    }

    static void RoyalGreatsword()
    {
        string legend = Legendary("PALADIN");
        var g = NewGame(TuralyonContent.BringOnRecruits, 20, null, null);
        var p = g.Player1;
        Create(p, legend, p.DeckZone);
        int deckBefore = p.DeckZone.Count;
        Process(g, PlayCardTask.Any(p, ToHand(p, TuralyonContent.RoyalGreatsword)));
        Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == TuralyonContent.RoyalGreatsword, "weapon not equipped");
        Process(g, HeroAttackTask.Any(p, g.Player2.Hero));
        Check(p.BoardZone.Any(m => m.Card.Id == legend), "legendary not summoned; board=" + string.Join(",", p.BoardZone.Select(m => m.Card.Id).ToArray())
            + " deckLegends=" + p.DeckZone.Count(c => c.Card.Rarity == Rarity.LEGENDARY) + " weaponPower=" + (p.Hero.Weapon == null ? "gone" : (p.Hero.Weapon.Card.Power != null && p.Hero.Weapon.Card.Power.Trigger != null).ToString()));
        Check(p.DeckZone.Count == deckBefore - 1, "legendary not taken from the deck");
    }

    static void Drocomurchanicas()
    {
        string dragon = OfRace("DRAGON"), murloc = OfRace("MURLOC"), mech = OfRace("MECHANICAL");
        var g = NewGame(TuralyonContent.BringOnRecruits, 20, null, null);
        var p = g.Player1;
        foreach (var id in new[] { dragon, murloc, mech }) Create(p, id, p.DeckZone);
        var droco = ToBoard(p, TuralyonContent.Drocomurchanicas);
        int hand = p.HandZone.Count;
        droco.ToBeDestroyed = true;
        g.DeathProcessingAndAuraUpdate();
        var drawn = p.HandZone.Skip(hand).ToList();
        Check(drawn.Count == 3, "drew " + drawn.Count);
        foreach (var id in new[] { dragon, murloc, mech })
        {
            var card = drawn.FirstOrDefault(c => c.Card.Id == id);
            Check(card != null, id + " not drawn");
            Check(card.Cost == Math.Max(0, card.Card.Cost - 3), id + " cost " + card.Cost + " from " + card.Card.Cost);
        }
    }

    static void SuLeadfoot()
    {
        var g = NewGame(TuralyonContent.BringOnRecruits, 20, null, null);
        var p = g.Player1;
        ToBoard(g.Player2, filler);
        Process(g, PlayCardTask.Any(p, ToHand(p, TuralyonContent.SuLeadfoot)));
        var su = p.BoardZone.First(m => m.Card.Id == TuralyonContent.SuLeadfoot);
        Check(!su.HasDivineShield || su.Card.DivineShield, "Su Leadfoot buffed itself");
        Process(g, PlayCardTask.Any(p, ToHand(p, filler)));
        var summoned = p.BoardZone.Last();
        Check(summoned.Card.Id == filler, "played minion missing");
        Check(summoned.HasDivineShield, "no Divine Shield");
        Check(summoned[GameTag.RUSH] == 1, "no Rush");
        Check(p.Options().OfType<MinionAttackTask>().Any(t => t.Source == summoned), "summoned minion cannot attack a minion this turn");
        Process(g, HeroPowerTask.Any(p));
        var recruit = p.BoardZone.Last();
        Check(recruit.Card.Id == TuralyonContent.Recruit && recruit.HasDivineShield, "hero power summon not buffed");
    }

    // ---- core / run ---------------------------------------------------------------------------------------------------

    static RunManager Manager(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        return new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder),
            id => EnginePool.HeroClasses(catalog.Card(id)));
    }

    /// <summary>Opens an existing save folder (like a game restart); Manager() starts from an empty folder.</summary>
    static RunManager Reopen(string folder)
    {
        return new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder),
            id => EnginePool.HeroClasses(catalog.Card(id)));
    }

    static string workRoot;
    static string Work(string name)
    {
        if (workRoot == null) workRoot = Path.Combine(Path.GetTempPath(), "SoloStone.Duels.tests");
        return Path.Combine(workRoot, name);
    }

    static List<string> AutoDeck(RunManager m, int seed)
    {
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        if (CardPool.UsesRunes(m.Current.HeroClasses))   // 0.16: a Death Knight test deck stays within one rune set
        {
            var sets = CardPool.AllRuneSets();
            var set = sets[Math.Abs(seed) % sets.Count];
            eligible = eligible.Where(c => m.Pool.FitsRuneSet(c.Id, set)).ToList();
        }
        var rng = DuelsRandom.For(seed, "testdeck", 0);
        return rng.WeightedDistinct(eligible, c => c.Cost <= 5 ? 1.0 : 0.3, 15).Select(c => c.Id).ToList();
    }

    /// <summary>The first seed from 'seed' on whose 3-hero offer contains 'hero' (0.12: the offer is drawn from all
    /// playable heroes, so it changes whenever a hero is added; tests that need a given hero ask for it this way).</summary>
    static long SeedOffering(string hero, long seed, string also = null)
    {
        for (long s = seed; s < seed + 400; s++)
        {
            var probe = Manager(Work("seed-probe-" + s));
            var offer = probe.NewRun(s).HeroOffer;
            if (offer.Contains(hero) && (also == null || offer.Contains(also))) return s;
        }
        throw new Exception(hero + " is never offered near seed " + seed);
    }

    static RunManager ReadyRun(string folder, long seed)
    {
        var m = Manager(folder);
        m.NewRun(SeedOffering(TuralyonContent.Hero, seed));
        m.ChooseHero(TuralyonContent.Hero);
        m.ChoosePower(m.Current.PowerOffer[0]);
        m.ChooseSignatureTreasure(m.Current.TreasureOffer[0]);
        m.ConfirmDeck(AutoDeck(m, (int)seed));
        return m;
    }

    static void PoolEligibility()
    {
        var paladin = pool.EligibleSingles(new[] { "PALADIN" });
        Check(paladin.Count >= 150, "too few Paladin cards: " + paladin.Count);
        Check(paladin.All(c => c.StandardLegal && c.Implemented && c.Collectible), "ineligible card in pool");
        Check(paladin.All(c => c.Class == "PALADIN" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("PALADIN")), "wrong class in pool");
        Check(!paladin.Any(c => c.Id.StartsWith("PVPDR")), "Duels card in deck pool");
        var token = pool.All.FirstOrDefault(c => !c.Collectible);
        Check(token == null || pool.Ineligible(token.Id, new[] { "PALADIN" }) != null, "non-collectible eligible");
    }

    static void DeckValidation()
    {
        var m = Manager(Work("deck"));
        m.NewRun(SeedOffering(TuralyonContent.Hero, 11));   // 0.14: the 3-hero offer changes as heroes are added
        m.ChooseHero(TuralyonContent.Hero);
        m.ChoosePower(m.Current.PowerOffer[0]);
        m.ChooseSignatureTreasure(m.Current.TreasureOffer[0]);
        var deck = AutoDeck(m, 3);
        Check(m.ValidateDeck(deck).Count == 0, "valid deck rejected: " + string.Join("; ", m.ValidateDeck(deck).ToArray()));
        Check(m.ValidateDeck(deck.Take(14).ToList()).Count > 0, "14 cards accepted");
        var dup = deck.Take(14).ToList(); dup.Add(deck[0]);
        Check(m.ValidateDeck(dup).Any(p => p.Contains("duplicate")), "duplicate accepted");
        var mage = pool.EligibleSingles(new[] { "MAGE" }).First(c => c.Class == "MAGE").Id;
        var wrong = deck.Take(14).ToList(); wrong.Add(mage);
        Check(m.ValidateDeck(wrong).Count > 0, "Mage card accepted for Paladin");
        bool threw = false;
        try { m.ConfirmDeck(dup); } catch (InvalidOperationException) { threw = true; }
        Check(threw && m.Current.Phase == RunPhase.DeckBuild, "invalid deck confirmed");
    }

    static void DeckCosmeticVersions()
    {
        var manager = ReadyRun(Work("deck-cosmetic-versions"), 350);
        var cards = new List<string>(manager.Current.StartingDeck);
        var choices = Enumerable.Repeat(0, cards.Count).ToList();
        choices[1] = 1;
        choices[2] = 2;
        choices[3] = 3;
        manager.Current.Phase = RunPhase.DeckBuild;
        manager.ConfirmDeck(cards, choices);
        var loaded = manager.Store.Load(null);
        Check(loaded.StartingDeck.SequenceEqual(cards) && loaded.StartingDeckPremiums.SequenceEqual(choices),
            "version choices or their card order changed on reload");

        var withRewards = cards.Take(4).Concat(new[] { cards[1], cards[1] }).ToList();
        Func<string, int, int> owned = (id, premium) =>
            (id == cards[0] && premium == 2) || (id == cards[1] && (premium == 1 || premium == 3))
            || (id == cards[2] && premium == 2) || (id == cards[3] && premium == 3) ? 1 : 0;
        Check(DeckPremiums.Resolve(loaded, withRewards, owned).SequenceEqual(new[] { 0, 1, 2, 3, 3, 0 }),
            "explicit Normal or selected premium lost, or a reward exceeded the owned copy count");
        Check(DeckPremiums.Resolve(loaded, withRewards, (id, premium) => id == cards[1] && premium == 1 ? 0 : owned(id, premium))
            .SequenceEqual(new[] { 0, 3, 2, 3, 0, 0 }), "an unavailable selection did not fall back");

        var legacy = MiniJson.ToObject<DuelsRunState>(MiniJson.Parse("{\"StartingDeck\":[]}"));
        Check(legacy.StartingDeckPremiums == null &&
            DeckPremiums.Resolve(legacy, withRewards, owned).SequenceEqual(new[] { 2, 3, 2, 3, 1, 0 }),
            "legacy runs must use owned versions without a save migration");
    }

    static void Loadout()
    {
        var m = Manager(Work("loadout"));
        var run = m.NewRun(SeedOffering(TuralyonContent.Hero, 42));
        Check(run.HeroOffer.Contains(TuralyonContent.Hero), "Turalyon not offered");
        Check(run.HeroOffer.All(h => registry.IsPlayable(h)), "unplayable hero offered");
        m.ChooseHero(TuralyonContent.Hero);
        Check(run.HeroClasses.SequenceEqual(new[] { "PALADIN" }), "hero classes " + string.Join(",", run.HeroClasses.ToArray()));
        Check(run.PowerOffer.Count > 0 && run.PowerOffer.All(registry.IsPlayable), "power offer");
        m.ChoosePower(run.PowerOffer[0]);
        Check(run.TreasureOffer.Count > 0 && run.TreasureOffer.All(registry.IsPlayable), "treasure offer");
        m.Back();
        Check(run.Phase == RunPhase.PowerSelect, "back");
        m.ChoosePower(run.PowerOffer[run.PowerOffer.Count - 1]);
        m.ChooseSignatureTreasure(run.TreasureOffer[0]);
        m.ConfirmDeck(AutoDeck(m, 42));
        Check(run.Phase == RunPhase.Ready && run.Deck.Count == 15 && run.MaxHealth == 20 && run.NextOpponent != null, "ready state");
    }

    /// <summary>Random legal play for both seats: tries options in random order, skips ones the engine refuses,
    /// answers pending choices for whichever player owns them, ends the turn when nothing else works.</summary>
    static string PlayRandomMatch(Game g, int seed, int maxTurns)
    {
        var rng = new Random(seed);
        int actions = 0, refusedInARow = 0;
        while (g.State != State.COMPLETE && g.Turn <= maxTurns)
        {
            if (++actions > 8000) throw new Exception("softlock: 8000 actions without finishing (turn " + g.Turn + ")");
            // Pending decisions (Discover, choose-one, etc.) are answered through the engine's decision API.
            var open = g.GetPendingDecisions().FirstOrDefault(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
            if (open != null)
            {
                bool answered = false;
                foreach (var option in open.Options.OrderBy(o => rng.Next()))
                {
                    string error;
                    if (g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(open.Id, open.ControllerId, new[] { option.OptionId }), out error))
                    { answered = true; break; }
                }
                if (!answered) throw new Exception("softlock: no answer accepted for " + open.Kind + " on turn " + g.Turn);
                continue;
            }
            Controller actor = g.CurrentPlayer;
            var options = actor.Options();
            Check(options.Count > 0, "no options for " + actor.Name + " on turn " + g.Turn);
            var order = options.OrderBy(o => rng.Next()).ToList();
            // End the turn sometimes, and always after many plays in one turn.
            if (actor.Choice == null && (rng.NextDouble() < 0.12 || refusedInARow > 20))
                order = order.OrderBy(o => o is EndTurnTask ? 0 : 1).ToList();
            bool done = false;
            foreach (var option in order)
                if (g.Process(option)) { done = true; break; }
            if (!done) throw new Exception("softlock: engine refused every option for " + actor.Name + " on turn " + g.Turn
                + " choice=" + (actor.Choice == null ? "none" : actor.Choice.ChoiceType + ":" + actor.Choice.Choices.Count)
                + " options=" + string.Join(",", options.Select(o => o.GetType().Name).Distinct().ToArray())
                + " hero=" + actor.Hero.Card.Id + " step=" + g.Step + " current=" + g.CurrentPlayer.Name);
            refusedInARow = 0;
        }
        if (g.State != State.COMPLETE)
            return g.Player1.Hero.Health >= g.Player2.Hero.Health ? "WON" : "LOST";   // turn cap only to bound the test
        return g.Player1.PlayState.ToString();
    }

    static void StarterRecipeCompatibility()
    {
        var priorEnabled = ExtraSets.Enabled.ToArray();
        var priorAdmitted = ExtraSets.Admitted.ToArray();
        try
        {
            ExtraSets.Configure("TITANS,BADLANDS,MARCH");
            ExtraSets.Admitted.Add("TTN_TEST");
            var expanded = ExtraSets.ExpandSetFilter(new[] { 1, 2, 3 });
            Check(expanded.Length == 6 && ExtraSets.Enabled.All(expanded.Contains), "all three extra sets must be in the deck query");
            Check(ExtraSets.ExpandSetFilter(new[] { 1858 }).SequenceEqual(new[] { 1858 }), "specific set must remain selected");
            Check(ExtraSets.ExpandSetFilter(null) == null, "unrestricted query changed");
        }
        finally
        {
            ExtraSets.Enabled.Clear(); ExtraSets.Enabled.UnionWith(priorEnabled);
            ExtraSets.Admitted.Clear(); ExtraSets.Admitted.UnionWith(priorAdmitted);
        }
        var archetypes = SoloStoneMods.Duels.Core.Opponents.OpponentArchetype.Parse(File.ReadAllText(Path.Combine(dataDir, "opponents", "archetypes.tsv")))
            .Concat(SoloStoneMods.Duels.Core.Opponents.ArchetypeProfileCatalog.Parse(File.ReadAllText(Path.Combine(dataDir, "opponents", "profiles-22.json"))).Enabled)
            .Concat(SoloStoneMods.Duels.Core.Opponents.ArchetypeProfileCatalog.Parse(File.ReadAllText(Path.Combine(dataDir, "opponents", "profiles-reno.json"))).Enabled).ToList();
        int total = 0;
        foreach (var cls in EnginePool.DeckClasses.Select(c => c.ToString()))
        {
            var run = new DuelsRunState { HeroClasses = new List<string> { cls } };
            var recipes = SoloStoneMods.Duels.Core.Opponents.StarterRecipes.Build(pool, run, 15, archetypes);
            Check(recipes.Count > 0, cls + " has no legal recipes");
            foreach (var recipe in recipes)
                Check(pool.ValidateStartingDeck(recipe.Cards, run.HeroClasses, 15).Count == 0, cls + " invalid recipe " + recipe.Name);
            Console.WriteLine("     " + cls + " recipes " + recipes.Count);
            total += recipes.Count;
        }
        Check(total > 20, "too few legal player recipes");
    }

    static Game GameFor(MatchSetup setup)
    {
        var config = new GameConfig { FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = true, SkipMulligan = true, History = false, Logging = false };
        MatchConfigurator.Apply(config, setup, catalog);
        var g = new Game(config);
        g.StartGame();
        return g;
    }

    static void TwoMatches()
    {
        string folder = Work("two");
        var m = ReadyRun(folder, 1234);
        var setup = m.PrepareMatch();
        Check(setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Contains(m.Current.SignatureTreasureId), "match 1 deck = 15 + treasure");
        Check(setup.Opponent.Deck.Count >= 15 && setup.Opponent.Health == 20, "opponent setup");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == TuralyonContent.Hero && g.Player1.Hero.HeroPower.Card.Id == setup.PlayerHeroPowerId, "engine hero");
        Check(g.Player1.Hero.Health == 20 && g.Player2.Hero.Health == 20, "start health");
        Check(g.Player1.DeckZone.Count + g.Player1.HandZone.Count == 16, "engine deck size");
        m.MarkMatchStarted(setup);
        string result = PlayRandomMatch(g, 1, 45);
        m.RecordResult(result);
        Check(m.Current.Phase == RunPhase.Reward && m.CurrentOffer != null, "no reward after match 1");
        // round 1 in the final schedule: a Passive Treasure first, then the buckets
        Check(m.CurrentOffer.Kind == "Passive", "round 1 starts with a passive, got " + m.CurrentOffer.Kind);
        m.ChooseReward(0);
        Check(m.CurrentOffer.Kind == "Bucket" && m.CurrentOffer.Buckets.Count == 3, "three buckets");
        int before = m.Current.Deck.Count;
        var chosen = m.CurrentOffer.Buckets[1].Cards.ToList();
        m.ChooseReward(1);
        Check(m.Current.Deck.Count == before + 3 && chosen.All(m.Current.Deck.Contains), "bucket cards not added");
        Check(m.Current.Phase == RunPhase.Ready && m.Current.MaxHealth == 25, "after reward: phase/health");

        // quit and resume
        var resumed = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        var state = resumed.LoadCurrent();
        Check(state != null && state.RunId == m.Current.RunId && state.Deck.SequenceEqual(m.Current.Deck), "resume lost the deck");
        Check(state.Wins + state.Losses == 1 && state.RewardHistory.Count == 2 && state.PassiveTreasures.Count == 1, "resume lost progress");

        var setup2 = resumed.PrepareMatch();
        Check(setup2.PlayerDeck.Count == 19 && setup2.PlayerHealth == 25 && setup2.MatchNumber == 2, "match 2 setup");
        var g2 = GameFor(setup2);
        Check(g2.Player1.DeckZone.Count + g2.Player1.HandZone.Count == 19, "match 2 engine deck");
        resumed.MarkMatchStarted(setup2);
        resumed.RecordResult(PlayRandomMatch(g2, 2, 45));
        Check(resumed.Current.RoundsPlayed == 2, "match 2 not recorded");
    }

    static void HealthAndSchedule()
    {
        var r = DuelsRules.Default();
        Check(r.MaxHealthAfterRounds(0) == 20 && r.MaxHealthAfterRounds(1) == 25 && r.MaxHealthAfterRounds(4) == 40 && r.MaxHealthAfterRounds(13) == 40, "health table");   // 0.33.1: limit 40 (tests\HealthCapTests.cs)
        Check(r.PassiveRounds.SequenceEqual(new[] { 1, 3 }) && r.ActiveRounds.SequenceEqual(new[] { 2, 4, 5, 7, 9, 11, 13 }), "final schedule");
        r.ScheduleVersion = "launch";
        Check(r.PassiveRounds.SequenceEqual(new[] { 1, 2 }) && r.ActiveRounds.SequenceEqual(new[] { 3, 7, 9, 11, 13 }), "launch schedule");
    }

    static void PlayOut(RunManager m, Func<int, string> resultFor)
    {
        int n = 0;
        while (!m.Current.IsOver)
        {
            if (m.Current.Phase == RunPhase.Reward) { m.ChooseReward(0); continue; }
            var s = m.PrepareMatch();
            m.MarkMatchStarted(s);
            m.RecordResult(resultFor(n++));
            Check(n < 40, "run did not end");
        }
    }

    static void TwelveWins()
    {
        var m = ReadyRun(Work("twelve"), 77);
        PlayOut(m, i => i == 3 ? "LOST" : "WON");
        Check(m.Current.Phase == RunPhase.Complete && m.Current.Wins == 12 && m.Current.Losses == 1, "record " + m.Current.Wins + "-" + m.Current.Losses);
        // 0.29.1 (user rule): from 4 wins one bucket per screen is empty, so a pick may add 0 cards; every other pick adds 3
        var picks = m.Current.RewardHistory.Where(h => h.Kind == "Bucket").ToList();
        Check(picks.Count == m.Current.RoundsPlayed - 1 && picks.All(h => h.CardsAdded.Count == 3 || (h.CardsAdded.Count == 0 && h.Chosen != null && h.Chosen.StartsWith("Empty"))), "bucket picks: " + string.Join(",", picks.Select(h => h.CardsAdded.Count.ToString()).ToArray()));
        Check(m.Current.Deck.Count == 15 + picks.Sum(h => h.CardsAdded.Count), "deck growth " + m.Current.Deck.Count + " != 15 + " + picks.Sum(h => h.CardsAdded.Count));
        Check(!File.Exists(m.Store.CurrentPath) && m.Store.History().Any(h => h.RunId == m.Current.RunId), "run not archived");
        EndChecks(m, RunEndKind.MaxWins, "12 Wins", "Run complete: 12 wins.", RunSummary.TierMax);
    }

    /// <summary>0.5: completion reason recorded once, archived once, text by reason, no resume, no second result.</summary>
    static void EndChecks(RunManager m, string kind, string header, string reasonText, string tierKey)
    {
        var run = m.Current;
        Check(run.EndKind == kind && !string.IsNullOrEmpty(run.EndedUtc), "end kind " + run.EndKind);
        Check(m.Store.History().Count(h => h.RunId == run.RunId) == 1, "archived " + m.Store.History().Count(h => h.RunId == run.RunId) + " times");
        var archived = m.Store.History().First(h => h.RunId == run.RunId);
        Check(archived.EndKind == kind && archived.Wins == run.Wins && archived.Losses == run.Losses, "history record " + archived.EndKind + " " + archived.Wins + "-" + archived.Losses);
        string head, body;
        RunSummary.EndOfRunText(run, 12, 3, k => k == RunSummary.TierMax ? "MAX" : k == RunSummary.Tier0 ? "T0" : null, out head, out body);
        Check(head == header, "header '" + head + "'");
        Check(reasonText == null || body.Contains(reasonText), "body '" + body + "'");
        if (tierKey != null)
        {
            string expected = tierKey == RunSummary.TierMax ? "MAX" : tierKey == RunSummary.Tier0 ? "T0" : RunSummary.DefaultText(tierKey);
            Check(body.StartsWith(expected), "tier line '" + body + "'");
        }
        // a finished run can neither start nor record another match, and Retire does nothing
        bool refused = false;
        try { m.PrepareMatch(); } catch (InvalidOperationException) { refused = true; }
        Check(refused, "a finished run prepared another match");
        refused = false;
        try { m.RecordResult("WON"); } catch (InvalidOperationException) { refused = true; }
        Check(refused && m.Current.Wins == run.Wins && m.Current.Losses == run.Losses, "a finished run took another result");
        m.Abandon(RetireOrigin.Test);
        Check(m.Current.EndKind == kind && m.Store.History().Count(h => h.RunId == run.RunId) == 1, "Retire after the end changed the run");
        // a restart never resumes it
        var again = new RunManager(catalog, DuelsRules.Default(), pool, registry, m.Store, id => EnginePool.HeroClasses(catalog.Card(id)));
        Check(again.LoadCurrent() == null, "a finished run came back as the current run");
    }

    static void ThreeLosses()
    {
        var m = ReadyRun(Work("three"), 78);
        PlayOut(m, i => i % 2 == 0 ? "LOST" : "WON");
        Check(m.Current.Phase == RunPhase.Complete && m.Current.Losses == 3 && m.Current.Wins == 2, "record " + m.Current.Wins + "-" + m.Current.Losses);
        Check(m.Current.EndReason == "3 losses", "end reason");
        EndChecks(m, RunEndKind.MaxLosses, "2 Wins", "Run over: 3 losses.", RunSummary.Tier0);
        string head, body;
        RunSummary.EndOfRunText(m.Current, 12, 3, null, out head, out body);
        Check(!body.Contains("Spectacular") && !body.Contains("retired"), "3-loss text must not read as a victory or a retirement: " + body);
    }

    static void AbandonAndHistory()
    {
        var m = ReadyRun(Work("abandon"), 79);
        m.Abandon(RetireOrigin.Test);
        if (m.Store.History().Count != 1 && File.Exists(m.Store.HistoryPath))
        {
            string line = File.ReadAllLines(m.Store.HistoryPath)[0];
            try { MiniJson.ToObject<DuelsRunState>(MiniJson.Parse(line)); } catch (Exception e) { throw new Exception("history line unreadable: " + e.Message + " :: " + line.Substring(0, Math.Min(160, line.Length))); }
        }
        Check(m.Current.Phase == RunPhase.Abandoned && m.Store.History().Count == 1, "abandon");
        EndChecks(m, RunEndKind.Retired, "Run Retired", "You retired this run with 0 wins, 0 losses.", null);
        string head, body;
        RunSummary.EndOfRunText(m.Current, 12, 3, k => "TIER", out head, out body);
        Check(!body.Contains("TIER") && !body.Contains("losses.  Final") && !body.Contains("Run over") && !body.Contains("Run complete"),
            "retirement must not use the loss/victory wording: " + body);
        Check(RunSummary.Title(m.Current, 12) == "Run Retired", "title");
        m.ClearFinished();
        m.NewRun(80);
        Check(m.Current.Phase == RunPhase.HeroSelect, "new run after abandon");
    }

    static void RetireWithRecord()
    {
        var m = ReadyRun(Work("retire21"), 82);
        foreach (var r in new[] { "WON", "LOST", "WON" })
        {
            var s = m.PrepareMatch(); m.MarkMatchStarted(s); m.RecordResult(r);
            while (m.CurrentOffer != null) m.ChooseReward(0);
        }
        m.Abandon(RetireOrigin.Test);
        Check(m.Current.Wins == 2 && m.Current.Losses == 1 && m.Current.EndKind == RunEndKind.Retired, "record " + m.Current.Wins + "-" + m.Current.Losses + " " + m.Current.EndKind);
        string head, body;
        RunSummary.EndOfRunText(m.Current, 12, 3, null, out head, out body);
        Check(head == "Run Retired" && body.Contains("2 wins, 1 loss") && !body.Contains("did your best"), head + " / " + body);
    }

    static void StaleBackup()
    {
        string folder = Work("stale-bak");
        var m = ReadyRun(folder, 83);
        var s1 = m.PrepareMatch(); m.MarkMatchStarted(s1); m.RecordResult("WON");
        while (m.CurrentOffer != null) m.ChooseReward(0);
        string before = File.ReadAllText(m.Store.CurrentPath);
        m.Abandon(RetireOrigin.Test);
        // 0.4 left current-run.json.bak behind: recreate exactly that situation (the user's save of 2026-11-13)
        File.WriteAllText(m.Store.BackupPath, before);
        var again = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        Check(again.LoadCurrent() == null, "the finished run was restored from the stale backup");
        Check(File.Exists(m.Store.BackupPath) && File.ReadAllText(m.Store.BackupPath) == before, "the stale backup must be left untouched");
        again.NewRun(84);
        Check(again.Current.Phase == RunPhase.HeroSelect, "a new run starts cleanly");
    }

    // ---- 0.6 ------------------------------------------------------------------------------------------------------------

    static void BackIsNotRetire()
    {
        var m = ReadyRun(Work("back"), 90);
        var g = new RetireGuard();
        string id = m.Current.RunId;
        // the logs of 2026-11-13: Back, then a "retired" save, with no Retire click: ignored
        Check(g.ConsumeRetiredSave(id) == null, "a 'retired' save without a confirmed Retire was accepted");
        // idle screen for longer than the old ~1 min, then an automatic popup answer (OK, no input): refused
        Check(!g.ButtonPressed(id, false, false, 75f), "a Retire event without input was accepted");
        Check(!g.PopupAnswered(id, false, false, false, 80f), "an OK answer retired the run");
        Check(!g.PopupAnswered(id, false, true, false, 80f), "a programmatic CONFIRM retired the run");
        Check(g.ConsumeRetiredSave(id) == null, "save accepted after refused answers");
        Check(m.Current.Phase == RunPhase.Ready && !m.Current.IsOver, "run changed: " + m.Current.Phase);
        // navigation is not a run operation at all: Back = leaving the screen; the saved run is unchanged
        var again = new RunManager(catalog, DuelsRules.Default(), pool, registry, m.Store, id2 => EnginePool.HeroClasses(catalog.Card(id2)));
        Check(again.LoadCurrent().RunId == id && again.Current.Phase == RunPhase.Ready, "run lost after leaving");
    }

    static void ReopenKeepsRun()
    {
        string folder = Work("reopen");
        var m = ReadyRun(folder, 91);
        var s1 = m.PrepareMatch(); m.MarkMatchStarted(s1); m.RecordResult("WON");
        while (m.CurrentOffer != null) m.ChooseReward(0);
        for (int i = 0; i < 3; i++)
        {
            var reopened = Reopen(folder);
            var st = reopened.LoadCurrent();
            Check(st != null && st.Phase == RunPhase.Ready && st.Wins == 1 && !st.IsOver, "reopen " + i + ": " + (st == null ? "none" : st.Phase + " " + st.Wins));
        }
    }

    static void ConfirmedRetire()
    {
        var m = ReadyRun(Work("confirmed"), 92);
        var g = new RetireGuard();
        string id = m.Current.RunId;
        // cancelled
        Check(g.ButtonPressed(id, false, true, 10f), "real Retire click refused");
        Check(!g.PopupAnswered(id, false, false, true, 11f), "cancel accepted as retire");
        Check(g.ConsumeRetiredSave(id) == null && !m.Current.IsOver, "cancelled retirement ended the run");
        // confirmed
        Check(g.ButtonPressed(id, false, true, 20f) && g.PopupAnswered(id, false, true, true, 21f), "confirmed retirement refused");
        string origin = g.ConsumeRetiredSave(id);
        Check(origin == RetireOrigin.RetireButton, "origin " + origin);
        Check(m.Abandon(origin) && m.Current.EndKind == RunEndKind.Retired && m.Current.RetiredBy == origin, "retire " + m.Current.RetiredBy);
        // duplicate callbacks: the save comes again, Abandon again
        Check(g.ConsumeRetiredSave(id) == null, "second save accepted");
        Check(!m.Abandon(RetireOrigin.RetireButton) && m.Store.History().Count(h => h.RunId == id) == 1, "retired twice");
        // a finished run cannot be retired again through the button either
        Check(!g.ButtonPressed(id, true, true, 30f), "Retire on a finished run");
    }

    static void RetireNeedsOrigin()
    {
        var m = ReadyRun(Work("origin"), 93);
        foreach (var bad in new[] { null, "", "back", "navigation", "client-save" })
        {
            bool refused = false;
            try { m.Abandon(bad); } catch (InvalidOperationException) { refused = true; }
            Check(refused && !m.Current.IsOver, "retired with origin '" + bad + "'");
        }
    }

    static void RecoverRetired()
    {
        string folder = Work("recover");
        var m = ReadyRun(folder, 94);
        foreach (var r in new[] { "WON", "LOST", "WON" })
        {
            var s = m.PrepareMatch(); m.MarkMatchStarted(s); m.RecordResult(r);
            while (m.CurrentOffer != null) m.ChooseReward(0);
        }
        // how 0.5 retired it: no RetiredBy (simulate by clearing it before archiving, exactly the old Abandon)
        string id = m.Current.RunId;
        m.Abandon(RetireOrigin.Test);
        var lines = File.ReadAllLines(m.Store.HistoryPath).ToList();
        lines[lines.Count - 1] = lines[lines.Count - 1].Replace("\"RetiredBy\":\"test\"", "\"RetiredBy\":null").Replace("\"RetiredBy\": \"test\"", "\"RetiredBy\": null");
        File.WriteAllLines(m.Store.HistoryPath, lines.ToArray());
        Check(string.IsNullOrEmpty(m.Store.History().First(h => h.RunId == id).RetiredBy), "test setup: RetiredBy not cleared");
        var finished = Directory.GetFiles(Path.Combine(folder, "finished"));
        var r2 = Reopen(folder);
        r2.LoadCurrent();
        Check(r2.RecoverRetired(id) == null, "not restored");
        Check(r2.Current.RunId == id && r2.Current.Phase == RunPhase.Ready && r2.Current.Wins == 2 && r2.Current.Losses == 1 && !r2.Current.IsOver
            && r2.Current.NextOpponent != null && !string.IsNullOrEmpty(r2.Current.RecoveredUtc), "restored state " + r2.Current.Phase + " " + r2.Current.Wins + "-" + r2.Current.Losses);
        Check(Directory.GetFiles(Path.Combine(folder, "finished")).Length == finished.Length, "archived files changed");
        Check(r2.RecoverRetired(id) != null, "restored twice");
        // the restored run plays on and finishes once in the history
        var s3 = r2.PrepareMatch(); r2.MarkMatchStarted(s3); r2.RecordResult("WON");
        Check(r2.Current.Wins == 3, "restored run does not play on");
        r2.Abandon(RetireOrigin.Test);
        Check(r2.Store.History().Count(h => h.RunId == id) == 1 && r2.Store.History().First(h => h.RunId == id).Wins == 3, "history after the restored run ended");
        // a run retired by a confirmed player action is never offered for recovery
        var r3 = Reopen(folder);
        Check(r3.RecoverRetired(id) != null, "confirmed retirement restored");
    }

    static void EndSequenceSteps()
    {
        var twelve = new DuelsRunState { RunId = "a", Seed = 1, Wins = 12, Losses = 1, Phase = RunPhase.Complete, EndKind = RunEndKind.MaxWins };
        var three = new DuelsRunState { RunId = "b", Seed = 2, Wins = 2, Losses = 3, Phase = RunPhase.Complete, EndKind = RunEndKind.MaxLosses };
        var retired = new DuelsRunState { RunId = "c", Seed = 3, Wins = 2, Losses = 1, Phase = RunPhase.Abandoned, EndKind = RunEndKind.Retired };
        var a = EndSequence.For(twelve, 12); var b = EndSequence.For(three, 12); var c = EndSequence.For(retired, 12);
        Check(string.Join(">", a.Steps.ToArray()) == "Overview>Vault>Chests>Results>Done", "12 wins steps " + string.Join(">", a.Steps.ToArray()));
        Check(string.Join(">", b.Steps.ToArray()) == "Overview>Life>Chests>Results>Done", "3 losses steps " + string.Join(">", b.Steps.ToArray()));
        Check(string.Join(">", c.Steps.ToArray()) == "Overview>Chests>Results>Done", "retired steps (no fabricated life or dial) " + string.Join(">", c.Steps.ToArray()));
        // duplicate / out-of-order callbacks
        Check(!a.Complete(EndSequence.Chests) && a.Step == EndSequence.Overview, "out-of-order completion accepted");
        Check(a.Complete(EndSequence.Overview) && !a.Complete(EndSequence.Overview) && a.Step == EndSequence.Vault, "duplicate completion moved twice");
        // a failed decorative animation is skipped, never fatal
        Check(a.Skip(EndSequence.Vault, "no event") && a.Step == EndSequence.Chests && a.Skipped.Count == 1, "skip");
        Check(a.Complete(EndSequence.Chests) && a.Complete(EndSequence.Results) && a.IsDone && !a.Complete(EndSequence.Results), "finish");
        // persisted and read back
        string folder = Work("seq");
        var store = new SaveStore(folder);
        store.SaveSequence(b);
        var back = store.LoadSequence();
        Check(back != null && back.RunId == "b" && back.Step == b.Step && back.Steps.SequenceEqual(b.Steps) && back.Rewards.Count == b.Rewards.Count, "sequence round trip");
    }

    static void EndSequenceInterrupted()
    {
        string folder = Work("seq-int");
        var m = ReadyRun(folder, 95);
        var script = new[] { "LOST", "WON", "LOST", "LOST" };
        foreach (var r in script)
        {
            if (m.Current.IsOver) break;
            var s = m.PrepareMatch(); m.MarkMatchStarted(s); m.RecordResult(r);
            while (m.CurrentOffer != null) m.ChooseReward(0);
        }
        Check(m.Current.EndKind == RunEndKind.MaxLosses, "setup " + m.Current.EndKind);
        var seq = EndSequence.For(m.Current, 12);
        seq.Complete(EndSequence.Overview);       // the game closes during the heart break
        m.Store.SaveSequence(seq);
        // next launch (DuelsPlugin.EnsureLoaded): the run is not current, the sequence is closed, nothing granted
        var again = Reopen(folder);
        Check(again.LoadCurrent() == null, "finished run came back after the interrupted presentation");
        var saved = again.Store.LoadSequence();
        Check(saved != null && !saved.IsDone && saved.Step == EndSequence.Life, "saved step " + (saved == null ? "-" : saved.Step));
        saved.MarkInterrupted();
        again.Store.SaveSequence(saved);
        var closed = again.Store.LoadSequence();
        Check(closed.IsDone && closed.Interrupted && again.Store.History().Count(h => h.RunId == m.Current.RunId) == 1, "interrupted record");
    }

    static void SimulatedChests()
    {
        foreach (var w in new[] { 0, 2, 3, 6, 7, 11, 12 })
        {
            var run = new DuelsRunState { RunId = "r" + w, Seed = 77, Wins = w, Losses = w >= 12 ? 1 : 3 };
            var a = SimulatedRewards.For(run, 12); var b = SimulatedRewards.For(run, 12);
            Check(a.Count == SimulatedRewards.ChestCount(w, 12) && a.Count >= 2 && a.Count <= 5, w + " wins: " + a.Count + " chests");
            Check(a.Select(x => x.Kind + x.Amount).SequenceEqual(b.Select(x => x.Kind + x.Amount)), "not deterministic");
            Check(a.All(x => (x.Kind == "Gold" || x.Kind == "Dust" || x.Kind == "Pack") && x.Amount > 0), "bad reward");
        }
        Check(SimulatedRewards.ChestCount(12, 12) == 5, "the 12-win reference shows five chests");
    }

    static void IncompleteLootRebuilt()
    {
        string folder = Work("loot2");
        var m = ReadyRun(folder, 96);
        var s1 = m.PrepareMatch(); m.MarkMatchStarted(s1); m.RecordResult("WON");
        while (m.CurrentOffer != null && m.CurrentOffer.Kind != "Bucket") m.ChooseReward(0);
        Check(m.CurrentOffer != null && m.CurrentOffer.Buckets.Count == 3, "setup");
        // the 0.6.0 state: only two buckets saved
        m.CurrentOffer.Buckets.RemoveAt(2);
        m.Store.Save(m.Current);
        var again = Reopen(folder);
        var st = again.LoadCurrent();
        Check(st.Phase == RunPhase.Reward && again.CurrentOffer.Kind == "Bucket" && again.CurrentOffer.Buckets.Count == 3, "not rebuilt: " + again.CurrentOffer.Buckets.Count);
        again.ChooseReward(2);
        Check(again.Current.Phase == RunPhase.Ready, "third bucket cannot be taken");
    }

    static void CrashRecovery()
    {
        string folder = Work("crash");
        var m = ReadyRun(folder, 81);
        var s = m.PrepareMatch();
        m.MarkMatchStarted(s);   // the game "crashes" here: no result is ever recorded
        var again = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        var state = again.LoadCurrent();
        Check(state.Losses == 0 && state.Wins == 0, "crash counted as a result: " + state.Wins + "-" + state.Losses);
        Check(state.Phase == RunPhase.Ready && state.Interruptions == 1, "phase " + state.Phase + " interruptions " + state.Interruptions);
        Check(state.Matches.Last().Result == "INTERRUPTED", "no interruption record");
        var replay = again.PrepareMatch();
        Check(replay.MatchNumber == s.MatchNumber && replay.Seed == s.Seed, "replay is not the same match");
        Check(replay.Opponent.Deck.SequenceEqual(s.Opponent.Deck) && replay.Opponent.HeroCardId == s.Opponent.HeroCardId, "replay opponent differs");
        Check(replay.PlayerDeck.SequenceEqual(s.PlayerDeck), "replay deck differs");
    }

    static void InterruptThenFinish()
    {
        var m = ReadyRun(Work("interrupt"), 82);
        var s = m.PrepareMatch();
        m.MarkMatchStarted(s);
        m.MarkInterrupted("plugin exception (test)");
        Check(m.Current.Phase == RunPhase.Ready && m.Current.PendingOffers.Count == 0 && m.Current.RewardHistory.Count == 0, "interruption granted something");
        var again = m.PrepareMatch();
        m.MarkMatchStarted(again);
        m.RecordResult("WON");
        Check(m.Current.Wins == 1 && m.Current.Losses == 0 && m.Current.PendingOffers.Count == 1 && m.Current.BucketDue == 1, "replay result (passive, then buckets)");
        m.ChooseReward(0);   // passive
        m.ChooseReward(0);   // bucket
        Check(m.Current.RewardHistory.Count == 2 && m.Current.PassiveTreasures.Count == 1 && m.Current.Deck.Count == 18,
            "reward duplicated or missing: " + m.Current.RewardHistory.Count);
        bool threw = false;
        try { m.MarkInterrupted("late"); } catch (InvalidOperationException) { threw = true; }
        Check(threw, "an interruption outside a match was accepted");
    }

    static void Concession()
    {
        var m = ReadyRun(Work("concede"), 83);
        var s = m.PrepareMatch();
        m.MarkMatchStarted(s);
        m.RecordResult("CONCEDED");
        Check(m.Current.Losses == 1 && m.Current.Matches.Last().Result == "CONCEDED", "concession not a loss");
    }

    static void Determinism()
    {
        var a = ReadyRun(Work("detA"), 555);
        var b = ReadyRun(Work("detB"), 555);
        Check(a.Current.HeroOffer.SequenceEqual(b.Current.HeroOffer), "hero offers differ");
        Check(a.Current.NextOpponent.Deck.SequenceEqual(b.Current.NextOpponent.Deck), "opponents differ");
        foreach (var m in new[] { a, b }) { var s = m.PrepareMatch(); m.MarkMatchStarted(s); m.RecordResult("WON"); }
        Check(a.CurrentOffer.Treasures.SequenceEqual(b.CurrentOffer.Treasures), "treasure offers differ for the same seed");
        foreach (var m in new[] { a, b }) m.ChooseReward(0);
        var ba = a.CurrentOffer.Buckets.SelectMany(x => x.Cards).ToList(); var bb = b.CurrentOffer.Buckets.SelectMany(x => x.Cards).ToList();
        Check(ba.Count > 0 && ba.SequenceEqual(bb), "bucket offers differ for the same seed");
    }

    static void BucketRules()
    {
        var m = ReadyRun(Work("buckets"), 90);
        var themesSeen = new List<string>();
        for (int round = 1; round <= 6; round++)
        {
            var offer = m.Rewards.Buckets(m.Current, round, 1000 + round);
            Check(offer.Buckets.Count == 3, "round " + round + ": " + offer.Buckets.Count + " buckets");
            Check(offer.Buckets.Select(b => b.Theme).Distinct().Count() == 3, "duplicate theme in one offer");
            Check(offer.Buckets.SelectMany(b => b.Cards).Distinct().Count() == offer.Buckets.Sum(b => b.Cards.Count), "a card appears in two buckets");
            foreach (var b in offer.Buckets)
            {
                Check(b.Cards.Count == 3 || (b.Category == "Empty" && b.Cards.Count == 0 && round > 6), "bucket size " + b.Cards.Count + " (" + b.Category + ")");
                var companions = b.Category == "Fabled" ? m.Pool.CompanionsIn(b.Cards) : new HashSet<string>();
                foreach (var id in b.Cards) Check(companions.Contains(id) || m.Pool.Ineligible(id, m.Current.HeroClasses) == null, id + " not eligible");
            }
            themesSeen.AddRange(offer.Buckets.Select(b => b.Theme));
            m.Current.Deck.AddRange(offer.Buckets[0].Cards);
            m.Current.RecentThemes.AddRange(offer.Buckets.Select(b => b.Theme));
        }
        Check(themesSeen.Distinct().Count() >= 8, "buckets repeat the same few themes: " + themesSeen.Distinct().Count());
        // 0.6.1 regression (user 2026-11-13: 2 buckets after a passive treasure, loot screen frozen): every seed and round
        // gives exactly three labelled buckets of three distinct cards, also with growing decks and recent themes.
        int offers = 0;
        for (int seed = 1; seed <= 150; seed++)
        {
            var r = ReadyRun(Work("buckets-stress"), 5000 + seed);
            for (int round = 1; round <= 14; round++)
            {
                var offer = r.Rewards.Buckets(r.Current, round, seed * 97 + round);
                offers++;
                Check(offer.Buckets.Count == 3, "seed " + seed + " round " + round + ": " + offer.Buckets.Count + " buckets ("
                    + string.Join(",", offer.Buckets.Select(b => b.Theme).ToArray()) + ")");
                Check(offer.Buckets.All(b => b.Cards.Count == 3 || (b.Category == "Empty" && round > 6)) && offer.Buckets.Count(b => b.Cards.Count == 3) >= 2
                    && offer.Buckets.SelectMany(b => b.Cards).Distinct().Count() == offer.Buckets.Sum(b => b.Cards.Count), "seed " + seed + " round " + round + ": card overlap / bucket size");
                Check(offer.Buckets.All(b => !string.IsNullOrEmpty(b.LabelCardId)), "seed " + seed + " round " + round + ": bucket without an original label ("
                    + string.Join(",", offer.Buckets.Where(b => string.IsNullOrEmpty(b.LabelCardId)).Select(b => b.Theme).ToArray()) + ")");
                r.Current.Deck.AddRange(offer.Buckets[round % 3].Cards);
                r.Current.RecentThemes.AddRange(offer.Buckets.Select(b => b.Theme));
                while (r.Current.RecentThemes.Count > 6) r.Current.RecentThemes.RemoveAt(0);
            }
        }
        Console.WriteLine("  bucket stress: " + offers + " offers, all with three labelled buckets");
    }

    static void Saves()
    {
        string folder = Work("saves");
        var m = ReadyRun(folder, 91);
        var s = m.PrepareMatch(); m.MarkMatchStarted(s); m.RecordResult("WON"); m.ChooseReward(0);
        Check(!File.Exists(m.Store.CurrentPath + ".tmp"), "temp file left");
        Check(File.Exists(m.Store.BackupPath), "no backup kept");
        File.WriteAllText(m.Store.CurrentPath, "{ broken json");
        var again = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        var restored = again.LoadCurrent();
        Check(restored != null && restored.RunId == m.Current.RunId, "backup not restored");
        Check(Directory.GetFiles(folder, "current-run.json.corrupt-*").Length == 1, "corrupt file not quarantined");
        File.WriteAllText(again.Store.CurrentPath, "{\"SchemaVersion\":1,\"RunId\":\"x\",\"Phase\":\"Ready\",\"Wins\":99}");
        File.WriteAllText(again.Store.BackupPath, "garbage");
        var none = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        Check(none.LoadCurrent() == null, "invalid save accepted");
    }

    static void Isolation()
    {
        var registered = EngineCards.Get(TuralyonContent.SuLeadfoot);
        int atk = registered.ATK, hp = registered.Health;
        var g = NewGame(TuralyonContent.ModestAspirations, 30, null, null);
        var p = g.Player1;
        Process(g, PlayCardTask.Any(p, ToHand(p, TuralyonContent.SuLeadfoot)));
        var su = p.BoardZone.First(m => m.Card.Id == TuralyonContent.SuLeadfoot);
        Process(g, HeroPowerTask.Any(p, su));      // set to 3/3 in this match only
        Check(su.AttackDamage == 3 && su.Health == 3, "effect not applied");
        Check(registered.ATK == atk && registered.Health == hp && registered.Tags[GameTag.ATK] == atk, "card definition mutated");
        var hero = EngineCards.Get(TuralyonContent.Hero);
        Check(hero.Health == 20 && hero[GameTag.HERO_POWER] == catalog.Card(TuralyonContent.Hero).Tag(380), "registered hero mutated");
        var g2 = NewGame(TuralyonContent.BringOnRecruits, 20, null, null);
        Check(g2.Player1.Hero.Health == 20 && g2.Player1.BoardZone.Count == 0, "next match inherits state");
    }

    /// <summary>SoloStone's own AI decision path (BotDriver.Decide + BotSearch.Choose, the non-golden NPC brain) for BOTH
    /// seats: Duels heroes, Duels Hero Powers, Signature Treasures, run health and growing decks.</summary>
    static void RealAi()
    {
        var m = ReadyRun(Work("realai"), 93);
        int complete = 0, matches = 0, decisions = 0, fallbacks = 0, heroPowers = 0, treasuresPlayed = 0;
        var budget = BotBudget.ForStars(60).WithoutClock();
        Func<FairBotState, PilotDecision> search = state => PilotDecision.From(BotSearch.Choose(state, budget));
        for (int i = 0; i < 4 && !m.Current.IsOver; i++)
        {
            if (m.Current.Phase == RunPhase.Reward) { m.ChooseReward(i % 3); i--; continue; }
            var s = m.PrepareMatch();
            var g = GameFor(s);
            m.MarkMatchStarted(s);
            matches++;
            int index1 = 0, index2 = 0, guard = 0;
            var treasures = new HashSet<string>(new[] { s.PlayerDeck.Last(), s.Opponent.SignatureTreasure }.Where(x => x != null));
            while (g.State != State.COMPLETE && g.Turn <= 70)
            {
                if (++guard > 4000) throw new Exception("real AI made no progress (turn " + g.Turn + ")");
                var open = g.GetPendingDecisions().FirstOrDefault(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
                if (open != null)
                {
                    string error; bool ok = false;
                    foreach (var option in open.Options)
                        if (g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(open.Id, open.ControllerId, new[] { option.OptionId }), out error)) { ok = true; break; }
                    if (!ok) throw new Exception("choice could not be answered: " + open.Kind);
                    continue;
                }
                var actor = g.CurrentPlayer;
                var result = actor == g.Player1
                    ? BotDriver.Decide(g, actor.PlayerId, DeckStyle.Value, search, ref index1)
                    : BotDriver.Decide(g, actor.PlayerId, DeckStyle.Tempo, search, ref index2);
                decisions++;
                if (result.Item2 != null && result.Item2.Kind == "fallback") fallbacks++;
                var task = result.Item1;
                if (task is HeroPowerTask) heroPowers++;
                if (task is PlayCardTask && task.Source != null && treasures.Contains(task.Source.Card.Id)) treasuresPlayed++;
                if (!g.Process(task))
                {
                    // An AI choice the engine refuses must not stall the match: end the turn and count it.
                    fallbacks++;
                    g.Process(EndTurnTask.Any(actor));
                }
            }
            if (g.State == State.COMPLETE) complete++;
            m.RecordResult(g.State == State.COMPLETE ? g.Player1.PlayState.ToString() : (g.Player1.Hero.Health >= g.Player2.Hero.Health ? "WON" : "LOST"));
        }
        Console.WriteLine("  real AI: matches=" + matches + " completed=" + complete + " decisions=" + decisions + " fallbacks=" + fallbacks
            + " heroPowerUses=" + heroPowers + " treasuresPlayed=" + treasuresPlayed);
        Check(complete == matches, "only " + complete + " of " + matches + " matches ended naturally");
        Check(heroPowers > 0, "the AI never used a Duels Hero Power");
    }

    static void CompleteMatches()
    {
        var m = ReadyRun(Work("ai"), 92);
        int complete = 0;
        for (int i = 0; i < 6 && !m.Current.IsOver; i++)
        {
            if (m.Current.Phase == RunPhase.Reward) { m.ChooseReward(i % 3); i--; continue; }
            var s = m.PrepareMatch();
            var g = GameFor(s);
            m.MarkMatchStarted(s);
            string result = PlayRandomMatch(g, 100 + i, 60);
            if (g.State == State.COMPLETE) complete++;
            m.RecordResult(result);
        }
        Check(complete >= 4, "only " + complete + " of 6 matches reached a natural end");
    }
}
