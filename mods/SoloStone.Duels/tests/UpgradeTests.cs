using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>"(Improves during run)" Signature Treasures. 0.8: DuelsTreasureUpgradeService + DuelsUpgradeHooks; 0.34.0: levels by
/// COMPLETED matches (level 1-7 after 2, 4, 5, 7, 9, 11, 13), +1 per level, for all ten playable improving treasures. Engine values
/// and the value the Duels screens put into the card text (DisplayValue) are checked; the client's own rendering is for the
/// user's manual check.</summary>
public static partial class DuelsTests
{
    /// <summary>One completed-match count per level 0..7 (the first count that reaches it).</summary>
    static readonly int[] LevelMatches = { 0, 2, 4, 5, 7, 9, 11, 13 };
    /// <summary>Level after 0..16 completed matches with the default thresholds.</summary>
    static readonly int[] LevelAfter = { 0, 0, 1, 1, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 7, 7 };

    static readonly string[] ImprovingTreasures =
    {
        StelinaContent.BladeOfQuickening, IlluciaContent.HeraldOfTheScaledOnes, TuralyonContent.FavoredRacer, RattlegoreContent.ScrapmetalDemolitionist,
        LilianContent.GreenTortollanShell, MozakiContent.YoggTasties, FireheartContent.PayloadTotemSpecialist, OmuContent.AwakenedAncient,
        SlateContent.Deathstrider, WillowContent.Demonizer
    };

    static int LevelBase(string id) { return id == MozakiContent.YoggTasties ? 0 : 1; }

    static void RunUpgradeTests()
    {
        Run("upgrades 0.34: levels after 2/4/5/7/9/11/13 completed matches (0..16 checked), max level 7, +1 per level for the 10 improving treasures; config; client level-0 values", UpgradeSchedule, null);
        Run("upgrades 0.34: Blade of Quickening draws 1..8 Outcast cards at levels 0..7 (thin deck, no Outcast, full hand)", UpgradeBlade, StelinaContent.BladeOfQuickening);
        Run("upgrades 0.34: Herald of the Scaled Ones adds 1..8 Dragons, 2 less, at levels 0..7", UpgradeHerald, IlluciaContent.HeraldOfTheScaledOnes);
        Run("upgrades 0.34: Favored Racer casts 1..8 Blessings at levels 0..7 (the Racer's stats checked)", UpgradeRacer, TuralyonContent.FavoredRacer);
        Run("upgrades 0.34: Scrapmetal Demolitionist shuffles 1..8 Bombs (+5 Armor) at levels 0..7", UpgradeScrapmetal, RattlegoreContent.ScrapmetalDemolitionist);
        Run("upgrades 0.34: Green Tortollan Shell returns 1..7 enemy minions (8 at level 7 on a 7-minion board = all 7)", UpgradeShell, LilianContent.GreenTortollanShell);
        Run("upgrades 0.34: Yogg-tastic Tasties costs 10..3 at levels 0..7 (hand, drawn, playable)", UpgradeTasties, MozakiContent.YoggTasties);
        Run("upgrades 0.34: Payload Totem Specialist adds 1..8 non-basic Totems, 2 less, at levels 0..7", UpgradePayload, FireheartContent.PayloadTotemSpecialist);
        Run("upgrades 0.34: Awakened Ancient draws, deals and gains 1..8 at levels 0..7", UpgradeAncient, OmuContent.AwakenedAncient);
        Run("upgrades 0.34: Deathstrider triggers 1..6 Deathrattles at levels 0..7 (6 friendly Deathrattle minions)", UpgradeDeathstrider, SlateContent.Deathstrider);
        Run("upgrades 0.34: Demonizer adds 1..8 Demons, 2 less, at levels 0..7", UpgradeDemonizer, WillowContent.Demonizer);
        Run("upgrades 0.34: cards created during the match (generated, Copy, deck, golden) carry the run value; unrelated cards unchanged", UpgradeCopies, null);
        Run("upgrades 0.34: player and AI opponent use their own completed matches (virtual run, legacy opponent); wins stay for Loyal Sidekick; definitions unchanged", UpgradeSides, null);
        Run("upgrades 0.34: losses count; save, reload and resume keep the level; an 11-2 run reaches level 7; ended run shows the client text", UpgradeRunState, null);
        Run("upgrades 0.34: card text value = engine value at every level for all 10 treasures (raw client text, plurals, no extra label)", UpgradeText, null);
        Run("dormant 0.8: Binding Chains on a full Taunt board; 1- and 2-turn Dormant wake once, keywords back, on time", DormantWakeups, null);
    }

    static void DormantWakeups()
    {
        var taunt = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k[GameTag.TAUNT] == 1 && k.Power == null && k.Cost <= 4)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var config = new SabberStoneCore.Config.GameConfig
        {
            Player1HeroCard = EngineCards.HeroForMatch(catalog.Card(StelinaContent.Hero), catalog.Card(StelinaContent.InfernalStrike), 30),
            Player1HeroClass = CardClass.DEMONHUNTER, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = MatchConfigurator.Cards(Enumerable.Repeat(filler, 20)), Player2Deck = MatchConfigurator.Cards(Enumerable.Repeat(filler, 20)),
            FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false, RandomSeed = 31
        };
        config.Player1HeroCard.Implemented = true;
        var g = new Game(config);
        g.StartGame();
        Mana(g.Player1, 10);
        var enemies = Enumerable.Range(0, 7).Select(i => ToBoard(g.Player2, taunt)).ToList();
        Check(g.Player2.BoardZone.IsFull, "enemy board not full");
        int mark = g.PowerHistory.Full.Count;
        Play(g, g.Player1, StelinaContent.BindingChains, null);
        var chained = enemies.Where(m => m.IsDormant).ToList();
        Check(chained.Count == 3, "chained " + chained.Count);
        // a fourth minion asleep for one turn (another source in the same game)
        var oneTurn = enemies.First(m => !m.IsDormant);
        Check(DormantRules.Make(oneTurn, 1, StelinaContent.BindingChainsE, g.Player1.Hero), "1-turn Dormant refused");
        EndTurn(g);                                                     // the opponent's 1st turn starts
        Check(!oneTurn.IsDormant && oneTurn[GameTag.TAUNT] == 1, "1-turn Dormant did not wake on time with Taunt");
        Check(chained.All(m => m.IsDormant), "2-turn Dormant woke after one turn");
        EndTurn(g); EndTurn(g);                                         // the opponent's 2nd turn starts
        Check(chained.All(m => !m.IsDormant && m[GameTag.TAUNT] == 1 && m.Zone == g.Player2.BoardZone), "2-turn Dormant: "
            + string.Join(",", chained.Select(m => (m.IsDormant ? "asleep" : "awake") + " taunt=" + m[GameTag.TAUNT]).ToArray()));
        EndTurn(g); EndTurn(g);
        var rows = g.PowerHistory.Full.Skip(mark).OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>().ToList();
        foreach (var m in chained.Concat(new[] { oneTurn }))
        {
            int wakes = rows.Count(r => r.EntityId == m.Id && r.Tag == GameTag.DORMANT && r.Value == 0);
            Check(wakes == 1, m.Id + " woke " + wakes + " times");
        }
    }

    static void UpgradeSchedule()
    {
        var u = registry.Upgrades;
        Check(u.Thresholds.SequenceEqual(new[] { 2, 4, 5, 7, 9, 11, 13 }) && u.MaxLevel == 7, "thresholds " + string.Join(",", u.Thresholds.Select(x => x.ToString()).ToArray()));
        // exactly the ten playable "(Improves during run)" Signature Treasures improve
        var improving = u.All.Select(x => x.CardId).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Check(improving.SequenceEqual(ImprovingTreasures.OrderBy(x => x, StringComparer.Ordinal)), "improving cards: " + string.Join(",", improving.ToArray()));
        for (int m = 0; m < LevelAfter.Length; m++)
        {
            Check(u.Level(m) == LevelAfter[m], m + " matches: level " + u.Level(m) + ", expected " + LevelAfter[m]);
            Check(DuelsRules.ImprovingTreasureCount(m) == 1 + LevelAfter[m], m + " matches: count " + DuelsRules.ImprovingTreasureCount(m));
            foreach (var id in ImprovingTreasures)
                Check(u.Value(id, m) == LevelBase(id) + LevelAfter[m], id + " after " + m + " matches: " + u.Value(id, m));
        }
        Check(u.Level(40) == 7 && u.Value(TuralyonContent.FavoredRacer, 40) == 8 && u.Value(MozakiContent.YoggTasties, 40) == 7, "max level");
        Check(u.Level(-3) == 0 && u.Value(TuralyonContent.FavoredRacer, -3) == 1, "negative count");
        foreach (var id in ImprovingTreasures)
        {
            // level 0 is the client's own value: TAG_SCRIPT_DATA_NUM_1 of the card definition (DBF)
            int def = Cards.FromId(id)[GameTag.TAG_SCRIPT_DATA_NUM_1];
            Check(def == u.ValueAtLevel(id, 0) && def == LevelBase(id), id + ": definition " + def + ", level 0 " + u.ValueAtLevel(id, 0));
            Check(u.Get(id).Values.Length == 8, id + ": " + u.Get(id).Values.Length + " values");
            var entry = registry.Entry(id);
            Check(entry != null && entry.ImprovesDuringRun && entry.Upgrade.SequenceEqual(DuelsTreasureUpgradeService.Ladder(LevelBase(id))), id + ": entry");
            Check((catalog.Card(id).Text ?? "").Contains("@") && (catalog.Card(id).Text ?? "").ToLowerInvariant().Replace('_', ' ').Contains("improves during run"), id + ": client text has no @ / (Improves during run)");
        }
        // non-improving Signature Treasures of the same heroes do not improve
        foreach (var h in catalog.Heroes)
            foreach (var t in h.Treasures)
                if (!ImprovingTreasures.Contains(t)) Check(!u.Improves(t) && u.Value(t, 13) == 0, t + " improves");
        Check(u.Value("CS2_029", 13) == 0 && !u.Improves("CS2_029"), "a card that does not improve has no value");
        var custom = new DuelsTreasureUpgradeService();
        custom.Define("X", "test", 1, 2, 3);
        Check(custom.SetThresholds("3, 6") && custom.Level(2) == 0 && custom.Level(3) == 1 && custom.Level(6) == 2 && custom.Value("X", 12) == 3, "thresholds 3,6");
        Check(!custom.SetThresholds("four") && custom.Thresholds.SequenceEqual(DuelsTreasureUpgradeService.DefaultThresholds), "bad config must fall back to the default");
        Check(custom.SetThresholds("12") && custom.Value("X", 11) == 1 && custom.Value("X", 12) == 2, "one threshold");
        Check(custom.SetThresholds(DuelsTreasureUpgradeService.DefaultThresholdText) && custom.Thresholds.SequenceEqual(u.Thresholds), "default text");
        Check(u.Thresholds.SequenceEqual(DuelsTreasureUpgradeService.DefaultThresholds), "registry thresholds changed by another instance");
    }

    /// <summary>A game registered at this many completed matches for both players (wins = matches: no improving card reads wins).</summary>
    static void AtMatches(Game g, int matches) { registry.ApplyRunUpgrades(g, matches, matches, matches, matches); }

    static void UpgradeBlade()
    {
        var outcast = OutcastCards(4);
        Check(outcast.Count >= 3, "Outcast pool");
        foreach (int matches in LevelMatches)
        {
            int expected = registry.Upgrades.Value(StelinaContent.BladeOfQuickening, matches);
            var deck = Enumerable.Range(0, 10).Select(i => outcast[i % outcast.Count]).Concat(Enumerable.Repeat(filler, 10)).ToList();
            var g = HeroGame(StelinaContent.Hero, StelinaContent.InfernalStrike, CardClass.DEMONHUNTER, deck, null);
            AtMatches(g, matches);
            var p = g.Player1;
            ClearHand(p);
            var blade = ToHand(p, StelinaContent.BladeOfQuickening);
            Check(blade[GameTag.TAG_SCRIPT_DATA_NUM_1] == expected, matches + " matches: @ " + blade[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            int deckOutcast = p.DeckZone.Count(c => c.Card[GameTag.OUTCAST] == 1);
            PlayFromHand(g, p, blade, null);
            var drawn = p.HandZone.ToList();
            Check(drawn.Count == Math.Min(expected, deckOutcast) && drawn.All(c => c.Card[GameTag.OUTCAST] == 1 && c.Cost <= Math.Max(0, c.Card.Cost - 1)) && p.Hero.Weapon != null,
                matches + " matches: drew " + drawn.Count + " (expected " + expected + "): " + string.Join(",", drawn.Select(c => c.Card.Id + " " + c.Card.Cost + "->" + c.Cost).ToArray()));
        }
        // one Outcast card left at max level: one draw, no error
        var thin = Enumerable.Repeat(filler, 10).Concat(outcast.Take(1)).Concat(Enumerable.Repeat(filler, 9)).ToList();   // never in the opening hand
        var g1 = HeroGame(StelinaContent.Hero, StelinaContent.InfernalStrike, CardClass.DEMONHUNTER, thin, null);
        AtMatches(g1, 13);
        var p1 = g1.Player1;
        ClearHand(p1);
        var b1 = ToHand(p1, StelinaContent.BladeOfQuickening);
        int o1 = p1.DeckZone.Count(c => c.Card[GameTag.OUTCAST] == 1);
        PlayFromHand(g1, p1, b1, null);
        Check(o1 == 1 && p1.HandZone.Count == 1 && p1.HandZone.All(c => c.Card[GameTag.OUTCAST] == 1) && p1.Hero.Weapon != null, "one Outcast in deck: drew " + p1.HandZone.Count + " of " + o1);
        // no Outcast card at all: the weapon still equips, nothing is drawn
        var none = HeroGame(StelinaContent.Hero, StelinaContent.InfernalStrike, CardClass.DEMONHUNTER, Enumerable.Repeat(filler, 20).ToList(), null);
        AtMatches(none, 13);
        var b2 = ToHand(none.Player1, StelinaContent.BladeOfQuickening);
        int hand = none.Player1.HandZone.Count;
        PlayFromHand(none, none.Player1, b2, null);
        Check(none.Player1.HandZone.Count == hand - 1 && none.Player1.Hero.Weapon != null, "no Outcast in deck: hand " + none.Player1.HandZone.Count);
        // full hand at max level: the hand stays at 10, the extra Outcast cards leave the deck (burned)
        var g3 = HeroGame(StelinaContent.Hero, StelinaContent.InfernalStrike, CardClass.DEMONHUNTER, Enumerable.Repeat(filler, 8).Concat(Enumerable.Range(0, 12).Select(i => outcast[i % outcast.Count])).ToList(), null);
        AtMatches(g3, 13);
        var p3 = g3.Player1;
        var b3 = ToHand(p3, StelinaContent.BladeOfQuickening);
        while (p3.HandZone.Count < 10) ToHand(p3, filler);
        int deckOutcast3 = p3.DeckZone.Count(c => c.Card[GameTag.OUTCAST] == 1);
        PlayFromHand(g3, p3, b3, null);
        Check(p3.HandZone.Count == 10 && p3.DeckZone.Count(c => c.Card[GameTag.OUTCAST] == 1) == deckOutcast3 - Math.Min(8, deckOutcast3),
            "full hand: hand " + p3.HandZone.Count + ", Outcast left " + p3.DeckZone.Count(c => c.Card[GameTag.OUTCAST] == 1) + " of " + deckOutcast3);
    }

    static void UpgradeHerald()
    {
        foreach (int matches in LevelMatches)
        {
            var g = IlluciaGame(IlluciaContent.ShadowMend);
            AtMatches(g, matches);
            var p = g.Player1;
            ClearHand(p);
            var herald = ToHand(p, IlluciaContent.HeraldOfTheScaledOnes);
            int expected = registry.Upgrades.Value(IlluciaContent.HeraldOfTheScaledOnes, matches);
            Check(herald[GameTag.TAG_SCRIPT_DATA_NUM_1] == expected && expected == 1 + registry.Upgrades.Level(matches), matches + " matches: @ " + herald[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            PlayFromHand(g, p, herald, null);
            var added = p.HandZone.ToList();
            Check(((Minion)herald).HasTaunt && added.Count == expected && added.All(c => c.Card.IsRace(Race.DRAGON) && c.Cost == Math.Max(0, c.Card.Cost - 2)),
                matches + " matches: " + added.Count + " of " + expected + ": " + string.Join(",", added.Select(c => c.Card.Id + " " + c.Cost + "/" + c.Card.Cost).ToArray()));
        }
    }

    static readonly Dictionary<string, int[]> BlessingStats = new Dictionary<string, int[]>
    {
        { "CS2_087", new[] { 3, 0 } },   // Blessing of Might: +3 Attack
        { "CS2_092", new[] { 4, 4 } },   // Blessing of Kings: +4/+4
        { "EX1_363", new[] { 0, 0 } },   // Blessing of Wisdom: a draw trigger
    };

    static void UpgradeRacer()
    {
        var poolIds = new HashSet<string>(TuralyonContent.Blessings().Select(c => c.Id));
        Check(poolIds.All(id => BlessingStats.ContainsKey(id)), "Blessing pool changed: " + string.Join(",", poolIds.ToArray()));
        foreach (int matches in LevelMatches)
        {
            int expected = registry.Upgrades.Value(TuralyonContent.FavoredRacer, matches);
            var g = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
            AtMatches(g, matches);
            var p = g.Player1;
            var racer = ToHand(p, TuralyonContent.FavoredRacer);                      // stamped as it is created
            Check(racer[GameTag.TAG_SCRIPT_DATA_NUM_1] == expected, matches + " matches: @ is " + racer[GameTag.TAG_SCRIPT_DATA_NUM_1] + ", expected " + expected);
            int before = p.GraveyardZone.Count(c => c is Spell && poolIds.Contains(c.Card.Id));
            PlayFromHand(g, p, racer, null);
            var m = (Minion)racer;
            var cast = p.GraveyardZone.Where(c => c is Spell && poolIds.Contains(c.Card.Id)).Skip(before).Select(c => c.Card.Id).ToList();
            Check(cast.Count == expected, matches + " matches: cast " + cast.Count + " Blessings, expected " + expected);
            int atk = m.Card.ATK + cast.Sum(id => BlessingStats[id][0]), hp = m.Card.Health + cast.Sum(id => BlessingStats[id][1]);
            Check(m.Zone == p.BoardZone && m.IsRush && m.AttackDamage == atk && m.Health == hp,
                matches + " matches: Racer " + m.AttackDamage + "/" + m.Health + " expected " + atk + "/" + hp + " from [" + string.Join(",", cast.ToArray()) + "]");
        }
    }

    static void UpgradeScrapmetal()
    {
        foreach (int matches in LevelMatches)
        {
            var g = RattleGame(RattlegoreContent.Bruising);
            AtMatches(g, matches);
            var me = g.Player1; var op = g.Player2;
            int expected = registry.Upgrades.Value(RattlegoreContent.ScrapmetalDemolitionist, matches);
            int deck = op.DeckZone.Count, armor = me.Hero.Armor;
            var s = ToHand(me, RattlegoreContent.ScrapmetalDemolitionist);
            Check(s[GameTag.TAG_SCRIPT_DATA_NUM_1] == expected, matches + " matches: @ " + s[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            PlayFromHand(g, me, s, null);
            int bombs = op.DeckZone.Count(e => e.Card.Id == RattlegoreContent.Bomb);
            Check(bombs == expected && op.DeckZone.Count == deck + expected && me.Hero.Armor == armor + 5 && op.Hero.Armor == 0,
                matches + " matches: Bombs " + bombs + " of " + expected + ", Armor " + (me.Hero.Armor - armor));
        }
    }

    static void UpgradeShell()
    {
        foreach (int matches in LevelMatches)
        {
            var g = LilianGame(LilianContent.RoguishManeuvers);
            AtMatches(g, matches);
            var p = g.Player1;
            ClearHand(g.Player2);
            var enemies = Enumerable.Range(0, 7).Select(i => ToBoard(g.Player2, BigMinion(4))).ToList();
            int n = registry.Upgrades.Value(LilianContent.GreenTortollanShell, matches), returned = Math.Min(n, 7);
            var shell = ToHand(p, LilianContent.GreenTortollanShell);
            Check(shell[GameTag.TAG_SCRIPT_DATA_NUM_1] == n, matches + " matches: @ " + shell[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            PlayFromHand(g, p, shell, null);
            Check(p.Hero.Weapon != null && p.Hero.Weapon.AttackDamage == 1 && p.Hero.Weapon.Durability == 3, "weapon 1/3");
            Check(enemies.Count(m => m.Zone == g.Player2.HandZone) == returned && g.Player2.BoardZone.Count == 7 - returned,
                matches + " matches: returned " + enemies.Count(m => m.Zone == g.Player2.HandZone) + ", expected " + returned);
        }
    }

    static void UpgradeTasties()
    {
        foreach (int matches in LevelMatches)
        {
            var gc = MozakiGame(MozakiContent.FrostShards, Enumerable.Repeat(filler, 19).Concat(new[] { MozakiContent.YoggTasties }).ToList());
            AtMatches(gc, matches);
            int v = registry.Upgrades.Value(MozakiContent.YoggTasties, matches), expected = 10 - v;
            Check(v == registry.Upgrades.Level(matches), matches + " matches: reduction " + v);
            var inDeck = gc.Player1.DeckZone.Concat(gc.Player1.HandZone).First(c => c.Card.Id == MozakiContent.YoggTasties);
            var made = ToHand(gc.Player1, MozakiContent.YoggTasties);
            Check(made.Cost == expected && made[GameTag.TAG_SCRIPT_DATA_NUM_1] == v, matches + " matches: hand cost " + made.Cost + " expected " + expected);
            if (inDeck.Zone == gc.Player1.DeckZone) Generic.Draw(gc.Player1, inDeck);
            Check(inDeck.Cost == expected, matches + " matches: drawn cost " + inDeck.Cost);
            Mana(gc.Player1, expected);
            Check(gc.Player1.Options().OfType<SabberStoneCore.Tasks.PlayerTasks.PlayCardTask>().Any(o => o.Source == made), matches + " matches: not playable with " + expected + " mana");
            if (expected > 0)
            {
                Mana(gc.Player1, expected - 1);
                Check(!gc.Player1.Options().OfType<SabberStoneCore.Tasks.PlayerTasks.PlayCardTask>().Any(o => o.Source == made), matches + " matches: playable with " + (expected - 1) + " mana");
            }
        }
    }

    static void UpgradePayload()
    {
        foreach (int matches in LevelMatches)
        {
            var g = FireheartGame(FireheartContent.TotemicPower);
            AtMatches(g, matches);
            var p = g.Player1;
            ClearHand(p);
            int n = registry.Upgrades.Value(FireheartContent.PayloadTotemSpecialist, matches);
            var card = ToHand(p, FireheartContent.PayloadTotemSpecialist);
            Check(card[GameTag.TAG_SCRIPT_DATA_NUM_1] == n, matches + " matches: @ " + card[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            PlayKeep(g, p, card, null);
            var added = p.HandZone.ToList();
            Check(added.Count == n, matches + " matches: added " + added.Count + " of " + n);
            Check(added.All(c => c.Card.IsRace(Race.TOTEM) && !FireheartContent.BasicTotems.Contains(c.Card.Id) && c.Cost == Math.Max(0, c.Card.Cost - 2)),
                matches + " matches: " + string.Join(",", added.Select(c => c.Card.Id + "=" + c.Cost).ToArray()));
            int pool = FireheartContent.NonBasicTotems().Count;
            Check(added.Select(c => c.Card.Id).Distinct().Count() == Math.Min(n, pool), matches + " matches: " + added.Select(c => c.Card.Id).Distinct().Count() + " different of pool " + pool);
        }
    }

    static void UpgradeAncient()
    {
        foreach (int matches in LevelMatches)
        {
            var g = OmuGame(OmuContent.HarvestTime);
            AtMatches(g, matches);
            var p = g.Player1;
            ClearHand(p);
            int n = registry.Upgrades.Value(OmuContent.AwakenedAncient, matches);
            var ancient = ToHand(p, OmuContent.AwakenedAncient);
            Check(ancient[GameTag.TAG_SCRIPT_DATA_NUM_1] == n, matches + " matches: @ " + ancient[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            var enemy = p.Opponent.Hero;
            int hp = enemy.Health, armor = p.Hero.Armor, deck = p.DeckZone.Count;
            PlayFromHand(g, p, ancient, enemy);
            Check(((Minion)ancient).HasTaunt && hp - enemy.Health == n && p.HandZone.Count == Math.Min(n, deck) && p.Hero.Armor == armor + n,
                matches + " matches: damage " + (hp - enemy.Health) + " drew " + p.HandZone.Count + " armor " + (p.Hero.Armor - armor) + " (expected " + n + ")");
        }
    }

    static void UpgradeDeathstrider()
    {
        foreach (int matches in LevelMatches)
        {
            var g = SlateGame(SlateContent.SurvivalTraining);
            AtMatches(g, matches);
            var p = g.Player1;
            var gnomes = Enumerable.Range(0, 6).Select(i => ToBoard(p, LeperGnome)).ToList();
            int n = registry.Upgrades.Value(SlateContent.Deathstrider, matches);
            var strider = ToHand(p, SlateContent.Deathstrider);
            Check(strider[GameTag.TAG_SCRIPT_DATA_NUM_1] == n, matches + " matches: @ " + strider[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            int enemy = p.Opponent.Hero.Health + p.Opponent.Hero.Armor, me = p.Hero.Health;
            PlayFromHand(g, p, strider, null);
            int dealt = enemy - p.Opponent.Hero.Health - p.Opponent.Hero.Armor, expected = 2 * Math.Min(n, 6);
            Check(dealt == expected && me == p.Hero.Health, matches + " matches: " + dealt + " damage, expected " + expected);
            Check(gnomes.All(x => !x.IsDead && x.Zone == p.BoardZone), matches + " matches: a Gnome died");
        }
    }

    static void UpgradeDemonizer()
    {
        foreach (int matches in LevelMatches)
        {
            var g = WillowGame(WillowContent.DemonBlood);
            AtMatches(g, matches);
            var p = g.Player1;
            ClearHand(p);
            int n = registry.Upgrades.Value(WillowContent.Demonizer, matches);
            var dz = ToHand(p, WillowContent.Demonizer);
            Check(dz[GameTag.TAG_SCRIPT_DATA_NUM_1] == n, matches + " matches: @ " + dz[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            PlayFromHand(g, p, dz, null);
            var added = p.HandZone.ToList();
            Check(added.Count == n && added.All(c => c.Card.IsRace(Race.DEMON) && c.Card.Type == CardType.MINION && DuelsGenerationPool.Ineligible(c.Card) == null
                && c.Cost == Math.Max(0, c.Card.Cost - 2)),
                matches + " matches: " + added.Count + " of " + n + ": " + string.Join(",", added.Select(c => c.Card.Id + "(" + c.Card.Cost + "->" + c.Cost + ")").ToArray()));
        }
    }

    static void UpgradeCopies()
    {
        var deck = Enumerable.Repeat(filler, 19).Concat(new[] { TuralyonContent.FavoredRacer }).ToList();
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, deck, null);
        var p = g.Player1;
        var golden = p.DeckZone.Concat(p.HandZone).First(c => c.Card.Id == TuralyonContent.FavoredRacer);
        golden[GameTag.PREMIUM] = 1;                                              // a golden copy in the deck
        int set = registry.ApplyRunUpgrades(g, 9, 9, 13, 13);                    // 9-4 run: 13 completed matches, level 7
        Check(set >= 1 && p.DeckZone.Concat(p.HandZone).Where(c => c.Card.Id == TuralyonContent.FavoredRacer).All(c => c[GameTag.TAG_SCRIPT_DATA_NUM_1] == 8), "deck card at start");
        Check(golden[GameTag.PREMIUM] == 1 && golden[GameTag.TAG_SCRIPT_DATA_NUM_1] == 8, "golden copy " + golden[GameTag.PREMIUM] + " @ " + golden[GameTag.TAG_SCRIPT_DATA_NUM_1]);
        var generated = ToHand(p, TuralyonContent.FavoredRacer);
        var cp = p; IEntity creator = p.Hero; var src = golden;
        var copy = Generic.Copy(ref cp, ref creator, ref src, Zone.HAND);
        var shuffled = Create(p, TuralyonContent.FavoredRacer, p.DeckZone);
        Check(generated[GameTag.TAG_SCRIPT_DATA_NUM_1] == 8 && copy[GameTag.TAG_SCRIPT_DATA_NUM_1] == 8 && shuffled[GameTag.TAG_SCRIPT_DATA_NUM_1] == 8,
            "generated " + generated[GameTag.TAG_SCRIPT_DATA_NUM_1] + " copy " + copy[GameTag.TAG_SCRIPT_DATA_NUM_1] + " deck " + shuffled[GameTag.TAG_SCRIPT_DATA_NUM_1]);
        int before = p.GraveyardZone.Count(c => c is Spell);
        PlayFromHand(g, p, copy, null);
        Check(p.GraveyardZone.Count(c => c is Spell) - before == 8, "the copy cast " + (p.GraveyardZone.Count(c => c is Spell) - before));
        // unrelated cards: a card that uses TAG_SCRIPT_DATA_NUM_1 but does not improve keeps its own value; ordinary cards get none
        var other = Cards.All.Where(k => k != null && k.Implemented && k[GameTag.TAG_SCRIPT_DATA_NUM_1] != 0 && !registry.Upgrades.Improves(k.Id) && k.Type == CardType.MINION)
            .OrderBy(k => k.Id, StringComparer.Ordinal).FirstOrDefault();
        if (other != null)
        {
            var o = ToHand(p, other.Id);
            Check(o[GameTag.TAG_SCRIPT_DATA_NUM_1] == other[GameTag.TAG_SCRIPT_DATA_NUM_1], other.Id + " got " + o[GameTag.TAG_SCRIPT_DATA_NUM_1]);
        }
        Check(ToHand(p, filler)[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0, "filler got a value");
        // a game without a run registration (ordinary SoloStone game) keeps the card's own value
        var plain = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
        foreach (var id in ImprovingTreasures)
            Check(ToHand(plain.Player1, id)[GameTag.TAG_SCRIPT_DATA_NUM_1] == Cards.FromId(id)[GameTag.TAG_SCRIPT_DATA_NUM_1], "unregistered game got a run value for " + id);
    }

    static void UpgradeSides()
    {
        var defs = ImprovingTreasures.ToDictionary(id => id, id => Cards.FromId(id)[GameTag.TAG_SCRIPT_DATA_NUM_1]);
        var deck = Enumerable.Repeat(filler, 19).Concat(new[] { TuralyonContent.FavoredRacer }).ToList();
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, deck, deck);
        registry.ApplyRunUpgrades(g, 0, 10, 0, 13);
        Func<Controller, int> deckValue = c => c.DeckZone.Concat(c.HandZone).First(e => e.Card.Id == TuralyonContent.FavoredRacer)[GameTag.TAG_SCRIPT_DATA_NUM_1];
        Check(deckValue(g.Player1) == 1 && deckValue(g.Player2) == 8, "player " + deckValue(g.Player1) + " opponent " + deckValue(g.Player2));
        EndTurn(g);
        var ai = g.Player2;
        var racer = ToHand(ai, TuralyonContent.FavoredRacer);
        int before = ai.GraveyardZone.Count(c => c is Spell);
        PlayFromHand(g, ai, racer, null);
        Check(racer[GameTag.TAG_SCRIPT_DATA_NUM_1] == 8 && ai.GraveyardZone.Count(c => c is Spell) - before == 8, "the opponent's Racer cast " + (ai.GraveyardZone.Count(c => c is Spell) - before));
        // a match setup: the player's completed matches; a virtual opponent's own simulated record; a legacy opponent at the player's record
        var virt = new OpponentSetup { VirtualPlayerId = "vp-test", SimWins = 6, SimLosses = 3, Difficulty = 6 };
        var setup = new MatchSetup { PlayerWins = 3, PlayerMatches = 5, Opponent = virt };
        Check(DuelsTreasureUpgradeService.CompletedMatches(virt, 5) == 9 && DuelsTreasureUpgradeService.CompletedMatches(new OpponentSetup { Difficulty = 3 }, 5) == 5
            && DuelsTreasureUpgradeService.CompletedMatches((OpponentSetup)null, 5) == 5, "opponent completed matches");
        var g2 = NewGame(TuralyonContent.BringOnRecruits, 30, deck, deck);
        registry.ApplyRunUpgrades(g2, setup);
        Check(deckValue(g2.Player1) == 4 && deckValue(g2.Player2) == 6, "setup: player " + deckValue(g2.Player1) + " (5 matches = level 3) opponent " + deckValue(g2.Player2) + " (9 matches = level 5)");
        Check(DuelsRunWins.Of(g2.Player1) == 3 && DuelsRunWins.Of(g2.Player2) == 6, "run wins for Loyal Sidekick: " + DuelsRunWins.Of(g2.Player1) + "/" + DuelsRunWins.Of(g2.Player2));
        var g3 = NewGame(TuralyonContent.BringOnRecruits, 30, deck, deck);
        registry.ApplyRunUpgrades(g3, new MatchSetup { PlayerWins = 3, PlayerMatches = 5, Opponent = new OpponentSetup { Difficulty = 3 } });
        Check(deckValue(g3.Player1) == 4 && deckValue(g3.Player2) == 4, "legacy opponent " + deckValue(g3.Player2));
        foreach (var kv in defs)
            Check(Cards.FromId(kv.Key)[GameTag.TAG_SCRIPT_DATA_NUM_1] == kv.Value && kv.Value == LevelBase(kv.Key), "card definition changed: " + kv.Key);
    }

    static void UpgradeRunState()
    {
        var folder = Work("upgrades34");
        var m = ReadyRun(folder, 4242);
        var results = new[] { "WON", "LOST", "WON", "WON", "LOST", "WON" };    // 4-2
        int n = 0;
        while (n < results.Length)
        {
            if (m.Current.Phase == RunPhase.Reward) { m.ChooseReward(0); continue; }
            var s = m.PrepareMatch();
            Check(s.PlayerMatches == m.Current.Wins + m.Current.Losses && s.PlayerMatches == n && s.PlayerWins == m.Current.Wins, "setup matches " + s.PlayerMatches + " after " + n);
            m.MarkMatchStarted(s);
            m.RecordResult(results[n++]);
            int shown = registry.Upgrades.DisplayValue(TuralyonContent.FavoredRacer, m.Current) ?? -1;
            Check(shown == 1 + LevelAfter[n], n + " matches (" + m.Current.Wins + "-" + m.Current.Losses + "): shown " + shown);
        }
        while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
        Check(m.Current.Wins == 4 && m.Current.Losses == 2, "record " + m.Current.Wins + "-" + m.Current.Losses);
        Check(registry.Upgrades.Value(TuralyonContent.FavoredRacer, m.Current) == 4, "4-2 = 6 completed matches = level 3 (losses count)");
        var setup = m.PrepareMatch();
        m.MarkMatchStarted(setup);                                               // the match is running when the game closes
        Check(setup.PlayerMatches == 6 && setup.Opponent != null, "setup " + setup.PlayerMatches);
        var reopened = Reopen(folder);
        reopened.LoadCurrent();
        Check(reopened.Current != null && reopened.Current.RoundsPlayed == 6 && registry.Upgrades.Value(StelinaContent.BladeOfQuickening, reopened.Current) == 4
            && registry.Upgrades.DisplayValue(TuralyonContent.FavoredRacer, reopened.Current) == 4,
            "after reload: " + (reopened.Current == null ? "no run" : reopened.Current.Wins + "-" + reopened.Current.Losses + " phase " + reopened.Current.Phase));
        var resumed = reopened.PrepareMatch();
        Check(resumed.PlayerMatches == 6 && resumed.MatchNumber == setup.MatchNumber, "resumed match " + resumed.MatchNumber + " after " + resumed.PlayerMatches + " matches");
        var g = GameFor(resumed);
        registry.ApplyRunUpgrades(g, resumed);
        var racer = ToHand(g.Player1, TuralyonContent.FavoredRacer);
        Check(racer[GameTag.TAG_SCRIPT_DATA_NUM_1] == 4, "resumed match value " + racer[GameTag.TAG_SCRIPT_DATA_NUM_1]);
        int oppMatches = DuelsTreasureUpgradeService.CompletedMatches(resumed.Opponent, 6);
        var oppRacer = ToHand(g.Player2, TuralyonContent.FavoredRacer);
        Check(oppRacer[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1 + registry.Upgrades.Level(oppMatches), "opponent after " + oppMatches + " matches: " + oppRacer[GameTag.TAG_SCRIPT_DATA_NUM_1]);

        // a long run: 11-2 = 13 completed matches -> level 7 for its 14th match
        var f2 = Work("upgrades34-long");
        var lm = ReadyRun(f2, 4343);
        var plan = Enumerable.Repeat("WON", 6).Concat(new[] { "LOST" }).Concat(Enumerable.Repeat("WON", 5)).Concat(new[] { "LOST" }).ToList();
        int k = 0;
        while (k < plan.Count)
        {
            if (lm.Current.Phase == RunPhase.Reward) { lm.ChooseReward(0); continue; }
            var s = lm.PrepareMatch();
            Check(s.PlayerMatches == k, "long run: setup " + s.PlayerMatches + " at match " + (k + 1));
            lm.MarkMatchStarted(s);
            lm.RecordResult(plan[k++]);
        }
        while (lm.Current.Phase == RunPhase.Reward) lm.ChooseReward(0);
        Check(lm.Current.Wins == 11 && lm.Current.Losses == 2 && lm.Current.EndKind == null, "long run record " + lm.Current.Wins + "-" + lm.Current.Losses + " end " + lm.Current.EndKind);
        var last = lm.PrepareMatch();
        Check(last.PlayerMatches == 13 && registry.Upgrades.Level(last.PlayerMatches) == 7, "14th match after " + last.PlayerMatches);
        var gl = GameFor(last);
        registry.ApplyRunUpgrades(gl, last);
        foreach (var id in ImprovingTreasures)
            Check(ToHand(gl.Player1, id)[GameTag.TAG_SCRIPT_DATA_NUM_1] == LevelBase(id) + 7 && registry.Upgrades.DisplayValue(id, lm.Current) == LevelBase(id) + 7, id + " at level 7");
        lm.MarkMatchStarted(last);
        lm.RecordResult("WON");
        Check(lm.Current.EndKind != null && registry.Upgrades.DisplayValue(TuralyonContent.FavoredRacer, lm.Current) == null, "an ended run keeps the client's own text");
        Check(registry.Upgrades.DisplayValue(TuralyonContent.FavoredRacer, null) == null && registry.Upgrades.DisplayValue("CS2_029", m.Current) == null, "no run / other card");
    }

    /// <summary>The client's @ / |4(singular, plural) rules (ScriptDataNum1CardTextBuilder + TextUtils.TransformCardText): @ = the
    /// value; |4(a, b) takes a when the number before it is 1.</summary>
    static string RenderImproving(string raw, int value)
    {
        string text = raw.Replace("@", value.ToString());
        var token = new Regex(@"\|4\(([^,()]*),\s*([^()]*)\)");
        for (var mm = token.Match(text); mm.Success; mm = token.Match(text))   // left to right: earlier tokens are already words
        {
            var before = Regex.Matches(text.Substring(0, mm.Index), @"\d+");
            int n = before.Count == 0 ? 0 : int.Parse(before[before.Count - 1].Value);
            text = text.Substring(0, mm.Index) + (n == 1 ? mm.Groups[1].Value : mm.Groups[2].Value) + text.Substring(mm.Index + mm.Length);
        }
        return text;
    }

    static void UpgradeText()
    {
        var folder = Work("upgrades34-text");
        var m = ReadyRun(folder, 4545);
        var plan = new[] { "WON", "LOST", "WON", "WON", "LOST", "WON", "WON", "WON", "WON", "WON", "WON", "WON", "WON" };   // 11-2 at the end
        for (int k = 0; k <= plan.Length; k++)
        {
            while (m.Current.Phase == RunPhase.Reward) m.ChooseReward(0);
            int matches = m.Current.RoundsPlayed, level = registry.Upgrades.Level(matches);
            var setup = m.PrepareMatch();
            var g = GameFor(setup);
            registry.ApplyRunUpgrades(g, setup);
            foreach (var id in ImprovingTreasures)
            {
                int engine = ToHand(g.Player1, id)[GameTag.TAG_SCRIPT_DATA_NUM_1];
                int? shown = registry.Upgrades.DisplayValue(id, m.Current);
                Check(shown == engine && engine == LevelBase(id) + level, id + " after " + matches + " matches: text " + shown + ", engine " + engine + ", level " + level);
                string raw = catalog.Card(id).Text;
                string text = RenderImproving(raw, shown.Value);
                Check(text.IndexOf('@') < 0 && text.IndexOf("|4") < 0 && Regex.Matches(text, @"\b" + shown.Value + @"\b").Count >= raw.Count(c => c == '@'), id + ": " + text);
                Check(Regex.Replace(text, @"\d+", "#") == Regex.Replace(RenderImproving(raw, shown.Value == 1 ? 1 : 2), @"\d+", "#"), id + ": the text changes beyond the number: " + text);
                Check(!text.ToLowerInvariant().Contains("upgraded"), id + ": 'Upgraded' label");
                if (k == 0 && id == StelinaContent.BladeOfQuickening) Check(text.Contains("Draw 1 <b>Outcast</b> card.") && text.Contains("It costs (1) less."), "level 0 text: " + text);
                if (level == 7 && id == StelinaContent.BladeOfQuickening) Check(text.Contains("Draw 8 <b>Outcast</b> cards.") && text.Contains("They cost (1) less."), "level 7 text: " + text);
                if (level == 7 && id == OmuContent.AwakenedAncient) Check(text.Contains("Draw 8 cards, deal 8 damage, and gain 8 Armor."), "Awakened Ancient level 7: " + text);
                if (level == 7 && id == MozakiContent.YoggTasties) Check(text.Contains("Costs (7) less."), "Tasties level 7: " + text);
            }
            if (k == plan.Length) break;
            m.MarkMatchStarted(setup);
            m.RecordResult(plan[k]);
        }
    }
}
