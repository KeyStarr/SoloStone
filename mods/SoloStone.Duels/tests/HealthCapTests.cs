using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Core.Opponents;
using SoloStoneMods.Duels.Engine;

/// <summary>0.33.1: the starting health grows by 5 per round only up to 40, for the player and for opponents; nothing inside a match is limited.</summary>
public static partial class DuelsTests
{
    static void RunHealthCapTests()
    {
        Run("health 0.33.1: progression 20, 25, 30, 35, 40 and then 40 in every later round; other settings and no limit", CapTable, null);
        Run("health 0.33.1: whole runs (12 wins; losses too) - run, match setup and opponent never start above 40 and grow as before below it", CapRuns, null);
        Run("health 0.33.1: virtual and legacy opponents at every record have the player's starting health", CapOpponents, null);
        Run("health 0.33.1: an older run saved with 60 to 85 health continues with 40 (waiting, reward and interrupted match); nothing else changes", CapOldSaves, null);
        Run("health 0.33.1: in the match 40 is the start - Armor, healing, damage and effects that raise or set maximum Health work above and below it", CapInMatch, null);
        Run("health 0.33.1: the client gets 40 (hero entity HEALTH at the start of the game, both seats)", CapClientRows, null);
    }

    static void CapTable()
    {
        var r = DuelsRules.Default(); int[] want = { 20, 25, 30, 35, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40, 40 };
        for (int i = 0; i < want.Length; i++) Check(r.MaxHealthAfterRounds(i) == want[i], "round " + i + ": " + r.MaxHealthAfterRounds(i));
        Check(r.MaxHealthAfterRounds(-3) == 20 && r.MaxHealthAfterRounds(1000) == 40, "limits");
        Check(r.Describe().Contains("health=20+5/round max 40"), r.Describe());
        r.HealthPerRound = 7; Check(r.MaxHealthAfterRounds(2) == 34 && r.MaxHealthAfterRounds(3) == 40, "7 per round stops exactly at 40");
        r.StartingHealth = 55; Check(r.MaxHealthAfterRounds(0) == 40 && r.CapHealth(55) == 40 && r.CapHealth(12) == 12, "a higher configured start");
        r = DuelsRules.Default(); r.MaxStartingHealth = 0; Check(r.MaxHealthAfterRounds(13) == 85 && r.CapHealth(85) == 85 && !r.Describe().Contains(" max "), "0 = no limit (the 0.33.0 progression)");
        r.MaxStartingHealth = 30; Check(r.MaxHealthAfterRounds(1) == 25 && r.MaxHealthAfterRounds(2) == 30 && r.MaxHealthAfterRounds(9) == 30, "another limit");
    }

    static void CapRuns()
    {
        OpponentGenerator.VirtualSettings = null;
        foreach (bool losing in new[] { false, true })
        {
            var m = ReadyRun(Work("cap-run-" + losing), 8800); var seen = new List<int>(); Check(m.Current.MaxHealth == 20, "start " + m.Current.MaxHealth);
            for (int g = 0; g < 14 && !m.Current.IsOver; g++)
            {
                int want = Math.Min(40, 20 + 5 * m.Current.RoundsPlayed); var s = m.PrepareMatch(); seen.Add(s.PlayerHealth);
                Check(m.Current.MaxHealth == want && s.PlayerHealth == want && s.Opponent.Health == want, "round " + m.Current.RoundsPlayed + ": run " + m.Current.MaxHealth + " player " + s.PlayerHealth + " opponent " + s.Opponent.Health);
                if (g % 4 == 1) { var re = Reopen(Work("cap-run-" + losing)); re.LoadCurrent(); Check(re.Current.MaxHealth == want, "after a restart " + re.Current.MaxHealth); m = re; s = m.PrepareMatch(); }
                m.MarkMatchStarted(s); m.RecordResult(losing && (g == 5 || g == 8) ? "LOST" : "WON");
                while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
            }
            Check(m.Current.IsOver && m.Current.Wins == 12 && m.Current.MaxHealth == 40, "end " + m.Current.Wins + "-" + m.Current.Losses + " health " + m.Current.MaxHealth);
            Check(seen.Take(5).SequenceEqual(new[] { 20, 25, 30, 35, 40 }) && seen.Skip(5).All(h => h == 40) && seen.Count == (losing ? 14 : 12), string.Join(",", seen.Select(x => x.ToString()).ToArray()));
        }
    }

    static void CapOpponents()
    {
        var gen = new OpponentGenerator(catalog, pool, DuelsRules.Default(), registry, id => EnginePool.HeroClasses(catalog.Card(id))); int n = 0;
        var dir = Path.Combine(dataDir, "opponents");
        try
        {
            OpponentGenerator.VirtualSettings = OpponentSettings.Load(File.ReadAllText(Path.Combine(dir, "config.json"))); OpponentGenerator.VirtualArchetypesTsv = File.ReadAllText(Path.Combine(dir, "archetypes.tsv")); OpponentGenerator.VirtualNamesText = File.ReadAllText(Path.Combine(dir, "names.txt"));
            foreach (int w in new[] { 0, 1, 3, 4, 7, 11 }) foreach (int l in new[] { 0, 2 })
            {
                var run = new DuelsRunState { Seed = 900 + w * 10 + l, Wins = w, Losses = l, MaxHealth = DuelsRules.Default().MaxHealthAfterRounds(w + l), HeroClasses = new List<string> { "MAGE" } };
                var o = gen.Generate(run, w + l + 1); Check(o.Health == run.MaxHealth && o.Health <= 40 && o.VirtualPlayerId != null, "virtual " + w + "-" + l + ": " + o.Health);
                var old = gen.Legacy(run, w + l + 1); Check(old.Health == run.MaxHealth && old.Health <= 40, "legacy " + old.Health); n++;
            }
            var mm = gen.Matchmaker; var vr = mm.Builder.Build(mm.Population.Players[0], mm.Settings.Mode, DuelsRandom.For(1, "cap", 0), "MAGE", null); Check(vr.MaxHealth == 20, "fresh virtual run " + vr.MaxHealth);
            mm.Simulator.Advance(vr, 10, 2, mm.Settings.Mode); Check(vr.MaxHealth == 40, "simulated run at 10-2: " + vr.MaxHealth);
        }
        finally { OpponentGenerator.VirtualSettings = null; OpponentGenerator.VirtualArchetypesTsv = null; OpponentGenerator.VirtualNamesText = null; }
        report_line("     health cap: " + n + " opponents of each generator");
    }

    static void CapOldSaves()
    {
        foreach (int oldHealth in new[] { 45, 60, 85 })
            foreach (string phase in new[] { "ready", "reward", "inmatch" })
            {
                string folder = Work("cap-old-" + oldHealth + phase); var m = ReadyRun(folder, 8900 + oldHealth);
                for (int g = 0; g < 6; g++) { m.MarkMatchStarted(m.PrepareMatch()); m.RecordResult("WON"); if (g < 5 || phase != "reward") while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0); }
                if (phase == "inmatch") m.MarkMatchStarted(m.PrepareMatch());
                // as 0.33.0 saved it
                m.Current.MaxHealth = oldHealth; if (m.Current.NextOpponent != null) m.Current.NextOpponent.Health = oldHealth; m.Store.Save(m.Current);
                var before = MiniJson.ToObject<DuelsRunState>(MiniJson.ToTree(m.Current));
                var re = Reopen(folder); Check(re.LoadCurrent() != null && re.Current.RunId == before.RunId, phase + ": the run did not load: " + string.Join("|", re.Log.ToArray()));
                var c = re.Current; Check(c.MaxHealth == 40, phase + " health " + c.MaxHealth); if (c.NextOpponent != null) Check(c.NextOpponent.Health == 40, phase + " opponent " + c.NextOpponent.Health);
                Check(c.Wins == before.Wins && c.Losses == before.Losses && c.Deck.SequenceEqual(before.Deck) && c.PassiveTreasures.SequenceEqual(before.PassiveTreasures) && c.ActiveTreasures.SequenceEqual(before.ActiveTreasures) && c.HeroPowerId == before.HeroPowerId
                    && c.Seed == before.Seed && c.PendingOffers.Count == before.PendingOffers.Count && (c.NextOpponent == null || c.NextOpponent.Deck.SequenceEqual(before.NextOpponent.Deck)), phase + ": something else changed");
                while (c.Phase == RunPhase.Reward) re.ChooseReward(0);
                var s = re.PrepareMatch(); Check(s.PlayerHealth == 40 && s.Opponent.Health == 40, "match " + s.PlayerHealth + "/" + s.Opponent.Health);
                re.MarkMatchStarted(s); re.RecordResult("WON"); Check(re.Current.MaxHealth == 40, "next round " + re.Current.MaxHealth);
            }
        // a run below the limit is not raised, a finished run keeps its number
        var low = ReadyRun(Work("cap-low"), 8999); var r2 = Reopen(Work("cap-low")); r2.LoadCurrent(); Check(r2.Current.MaxHealth == 20 && !r2.Log.Any(l => l.Contains("starting health")), "a low run changed");
    }

    static Game CapGame(int health, bool history, List<string> deck = null)
    {
        var o = new OpponentSetup { HeroCardId = TuralyonContent.Hero, HeroPowerId = null, Class = "PALADIN", Name = "x", Health = health, Deck = Enumerable.Repeat(filler, 20).ToList() };
        var s = new MatchSetup { RunId = "cap", MatchNumber = 9, Seed = 3, PlayerHeroCardId = TuralyonContent.Hero, PlayerHeroPowerId = null, PlayerHealth = health, PlayerDeck = deck ?? Enumerable.Repeat(filler, 20).ToList(), Opponent = o };
        var config = new SabberStoneCore.Config.GameConfig { FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = history, Logging = false, RandomSeed = 5 };
        MatchConfigurator.Apply(config, s, catalog); config.StartPlayer = 1; var g = new Game(config); g.StartGame(); return g;
    }

    static void CapInMatch()
    {
        var g = CapGame(40, false); var p = g.Player1; Mana(p, 10);
        Check(p.Hero.BaseHealth == 40 && p.Hero.Health == 40 && g.Player2.Hero.Health == 40, "start " + p.Hero.Health + "/" + g.Player2.Hero.Health);
        p.Hero.GainArmor(p.Hero, 12); Check(p.Hero.Armor == 12 && p.Hero.Health == 40, "Armor " + p.Hero.Armor);
        p.Hero.Armor = 0; p.Hero.TakeDamage(p.Hero, 10); Check(p.Hero.Health == 30, "damage " + p.Hero.Health); p.Hero.TakeHeal(p.Hero, 25); Check(p.Hero.Health == 40, "healing stops at the hero's maximum " + p.Hero.Health);
        p.Hero.BaseHealth += 2;   // as Blood Shields ("gain 2 Health")
        Check(p.Hero.Health == 42, "gained Health " + p.Hero.Health); p.Hero.TakeDamage(p.Hero, 5); p.Hero.TakeHeal(p.Hero, 9); Check(p.Hero.Health == 42, "healing to the raised maximum " + p.Hero.Health);
        // a Hero enchantment that adds maximum Health
        var e = new SabberStoneCore.Enchants.Enchant(EngineCards.Effect("SetMaxHealth", 60)); e.ActivateTo(p.Hero); Check(p.Hero.Health == 60, "maximum Health set to 60: " + p.Hero.Health);
        // Story of Amara: "Set your hero's Health to 40" from a lower start (early round) goes above the progression, as printed
        if (Cards.FromId("TLC_835") != null && Cards.FromId("TLC_835").Implemented)
        {
            var h = CapGame(25, false); Mana(h.Player1, 10); var card = ToHand(h.Player1, "TLC_835"); Mana(h.Player1, 10); var t = h.Player1.Options().OfType<PlayCardTask>().FirstOrDefault(x => x.Source == card);
            Check(t != null && h.Process(t) && h.Player1.Hero.Health == 40, "Story of Amara at 25: " + h.Player1.Hero.Health);
        }
        // Arisen Onyxia: "when your hero would lose Health on your turn, gain that much max Health instead"
        if (Cards.FromId("CATA_155") != null && Cards.FromId("CATA_155").Implemented)
        {
            var h = CapGame(40, false); ToBoard(h.Player1, "CATA_155"); h.Player1.Hero.TakeDamage(h.Player1.Hero, 7); Check(h.Player1.Hero.Health == 47, "Arisen Onyxia: " + h.Player1.Hero.Health);
        }
        registry.RegisterAll(); var bs = CapGame(40, false); var pl = bs.Player1; registry.ApplyPassivesNow(pl, new[] { FinalTreasures2.BloodShields }, false); SabberStoneCore.Actions.CorpseRules.Gain(pl, 5); SabberStoneCore.Actions.CorpseRules.TrySpend(pl, 1, pl.Hero); Check(pl.Hero.Health == 42, "Blood Shields at 40: " + pl.Hero.Health);
    }

    static void CapClientRows()
    {
        foreach (int health in new[] { 20, 35, 40 })
        {
            var g = CapGame(health, true);
            foreach (var p in new[] { g.Player1, g.Player2 })
            {
                var rows = g.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>().Where(r => r.Entity.Id == p.Hero.Id).ToList();
                Check(rows.Count > 0 && rows.All(r => !r.Entity.Tags.ContainsKey(GameTag.HEALTH) || r.Entity.Tags[GameTag.HEALTH] == health) && rows.Any(r => r.Entity.Tags.ContainsKey(GameTag.HEALTH)), "hero row of seat " + p.PlayerId + " at " + health);
                Check(p.Hero.Card[GameTag.HEALTH] == health && p.Hero.Health == health, "hero card " + p.Hero.Card[GameTag.HEALTH]);
            }
        }
    }
}
