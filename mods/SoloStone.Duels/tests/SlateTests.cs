using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.12: Professor Slate (Hunter): Survival Training, Death Games, Savage Instincts (SoloStone custom), and the six
/// Signature Treasures (Stalking Pride SoloStone custom; Traktamer Aelessa shared with Stelina).</summary>
public static partial class DuelsTests
{
    static void RunSlateContentTests()
    {
        Run("hero: Professor Slate starts as a Hunter with the chosen power; custom names/texts in the catalog", TestSlateHero, SlateContent.Hero);
        Run("hero power: Survival Training (2 to the enemy hero, then +1 Attack to a random friendly minion; arrow aimed at the hero; both seats)", TestSurvivalTraining, SlateContent.SurvivalTraining);
        Run("hero power: Death Games (a random friendly Deathrattle, the minion survives; never an enemy's; not usable without one)", TestDeathGames, SlateContent.DeathGames);
        Run("hero power: Savage Instincts (custom: first Beast card played each turn -> a Standard 2-Cost Beast; once per turn; plays only)", TestSavageInstincts, SlateContent.SavageInstincts);
        Run("treasure: Slate's Syringe (steal up to 4/4 from an enemy minion to a random friendly Beast; kills at 0; no Beast)", TestSlatesSyringe, SlateContent.SlatesSyringe);
        Run("treasure: Bonecrusher (6 Mana 5/3 Beast, Rush; Deathrattle: two other friendly Deathrattle minions that died)", TestBonecrusher, SlateContent.Bonecrusher);
        Run("treasure: Stalking Pride (custom: a Beast + one per Beast card played this game, at most 3; board limit)", TestStalkingPride, SlateContent.StalkingPride);
        Run("treasure: Deathstrider (3 Mana 2/3 Beast; Battlecry: @ friendly Deathrattles without dying; improves during run)", TestDeathstrider, SlateContent.Deathstrider);
        Run("treasure: Carrot on a Stick (3 Mana 1/3; after your hero attacks, your Beasts +1/+1; not on equip)", TestCarrotOnAStick, SlateContent.CarrotOnAStick);
    }

    static void RunSlateRunTests()
    {
        Run("heroes 0.12: a Slate run (Hunter deck rules, his loadout incl. shared Aelessa, engine game, save/load)", SlateRun, null);
    }

    static Game SlateGame(string power, IList<string> deck = null) { return HeroGame(SlateContent.Hero, power, CardClass.HUNTER, deck, null); }

    static string EngineByName(string name)
    {
        var c = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Name == name).OrderBy(k => k.Id.StartsWith("CORE_") ? 0 : 1).ThenBy(k => k.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(c != null, "engine has no implemented " + name);
        return c.Id;
    }

    static string LeperGnome { get { return EngineByName("Leper Gnome"); } }      // Deathrattle: Deal 2 damage to the enemy hero.
    static string HarvestGolem { get { return EngineByName("Harvest Golem"); } }  // Deathrattle: Summon a 2/1 Damaged Golem.

    /// <summary>A vanilla Beast (no text) of the Duels pool.</summary>
    static string VanillaBeast()
    {
        return pool.All.Where(c => c.Type == "MINION" && c.Races.Contains("BEAST") && string.IsNullOrEmpty(c.Text) && c.Implemented && c.Collectible && c.Cost <= 4)
            .OrderBy(c => c.Cost).ThenBy(c => c.Id).Select(c => c.Id).First();
    }

    static void Kill(Game g, Minion m) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }

    // ---- hero ----------------------------------------------------------------------------------------------------------

    static void TestSlateHero()
    {
        var hero = catalog.Hero(SlateContent.Hero);
        Check(hero != null && hero.Powers.OrderBy(x => x).SequenceEqual(SlateContent.Powers.OrderBy(x => x)) && hero.Treasures.OrderBy(x => x).SequenceEqual(SlateContent.Treasures.OrderBy(x => x)), "catalog loadout");
        Check(EnginePool.HeroClasses(catalog.Card(SlateContent.Hero)).SequenceEqual(new[] { "HUNTER" }), "class");
        foreach (var power in SlateContent.Powers)
        {
            var g = SlateGame(power);
            Check(g.Player1.Hero.Card.Id == SlateContent.Hero && g.Player1.HeroClass == CardClass.HUNTER && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
        Check(catalog.Card(SlateContent.SavageInstincts).Name == "Savage Instincts" && catalog.Card(SlateContent.SavageInstincts).Text == SlateContent.SavageInstinctsText, "Savage Instincts catalog name/text");
        Check(ContentRegistry.CustomNames[SlateContent.SavageInstincts] == "Savage Instincts" && ContentRegistry.CustomTexts[SlateContent.StalkingPride] == SlateContent.StalkingPrideText, "client overrides");
        Check(Cards.FromId(SlateContent.SavageInstincts).Name == "Savage Instincts", "engine card name " + Cards.FromId(SlateContent.SavageInstincts).Name);
        Check(!ContentRegistry.CustomNames.ContainsKey(SlateContent.SurvivalTraining) && !ContentRegistry.CustomTexts.ContainsKey(SlateContent.Bonecrusher), "an authentic card got a custom text");
        // final stats from the client data
        var bone = Cards.FromId(SlateContent.Bonecrusher); var strider = Cards.FromId(SlateContent.Deathstrider); var carrot = Cards.FromId(SlateContent.CarrotOnAStick);
        Check(bone.Cost == 6 && bone.ATK == 5 && bone.Health == 3 && bone.IsRace(Race.BEAST) && bone[GameTag.RUSH] == 1 && bone.Deathrattle, "Bonecrusher " + bone.Cost + " " + bone.ATK + "/" + bone.Health);
        Check(strider.Cost == 3 && strider.ATK == 2 && strider.Health == 3 && strider.IsRace(Race.BEAST), "Deathstrider " + strider.Cost + " " + strider.ATK + "/" + strider.Health);
        Check(carrot.Cost == 3 && carrot.ATK == 1 && carrot[GameTag.DURABILITY] == 3, "Carrot " + carrot.Cost + " " + carrot.ATK + "/" + carrot[GameTag.DURABILITY]);
        Check(Cards.FromId(SlateContent.SlatesSyringe).Cost == 2 && Cards.FromId(SlateContent.StalkingPride).Cost == 4 && Cards.FromId(SlateContent.TraktamerAelessa).Cost == 3, "costs");
    }

    // ---- Hero Powers ---------------------------------------------------------------------------------------------------

    static void TestSurvivalTraining()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI " : "";
            var g = PowerGame(SlateContent.Hero, SlateContent.SurvivalTraining, CardClass.HUNTER, ai, true);
            var me = g.CurrentPlayer;
            int enemy = me.Opponent.Hero.Health;
            int mark = g.PowerHistory.Full.Count;
            UsePower(g, me, null);
            Check(me.Opponent.Hero.Health == enemy - 2, seat + "no minions: enemy " + enemy + " -> " + me.Opponent.Hero.Health);
            var rows = Rows(g, mark);
            int target = IndexOf(rows, e => e is PowerHistoryMetaData && ((PowerHistoryMetaData)e).Type == MetaDataType.TARGET && ((PowerHistoryMetaData)e).Info.SequenceEqual(new[] { me.Opponent.Hero.Id }));
            int damage = IndexOf(rows, e => e is PowerHistoryTagChange && ((PowerHistoryTagChange)e).EntityId == me.Opponent.Hero.Id && ((PowerHistoryTagChange)e).Tag == GameTag.DAMAGE);
            int power = IndexOf(rows, e => e is PowerHistoryBlockStart && ((PowerHistoryBlockStart)e).BlockType == BlockType.POWER);
            Check(power >= 0 && target > power && damage > target, seat + "META TARGET [enemy hero] inside the POWER block before the damage (" + power + "/" + target + "/" + damage + ")");
            Check(!rows.OfType<PowerHistorySubSpellStart>().Any(), seat + "an extra sub-spell (the CardDef arrow is the effect)");
            // with minions: one of them +1 Attack, permanently; an enemy minion never
            NextOwnTurn(g);
            var a = ToBoard(me, filler); var b = ToBoard(me, filler);
            var foe = ToBoard(me.Opponent, filler);
            int atk = a.AttackDamage + b.AttackDamage, foeAtk = foe.AttackDamage;
            UsePower(g, me, null);
            Check(a.AttackDamage + b.AttackDamage == atk + 1 && foe.AttackDamage == foeAtk, seat + "+1 Attack: " + atk + " -> " + (a.AttackDamage + b.AttackDamage));
            NextOwnTurn(g);
            Check(a.AttackDamage + b.AttackDamage == atk + 1, seat + "the +1 Attack expired");
        }
        // a Dormant minion is never picked
        var gd = SlateGame(SlateContent.SurvivalTraining);
        var dormant = ToBoard(gd.Player1, filler);
        dormant[GameTag.DORMANT] = 1;
        int d0 = dormant.AttackDamage;
        UsePower(gd, gd.Player1, null);
        Check(dormant.AttackDamage == d0, "a Dormant minion got the Attack");
    }

    static void TestDeathGames()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI " : "";
            var g = PowerGame(SlateContent.Hero, SlateContent.DeathGames, CardClass.HUNTER, ai, true);
            var me = g.CurrentPlayer;
            Check(!me.Options().OfType<HeroPowerTask>().Any(), seat + "usable with no Deathrattle minion");
            ToBoard(me, filler);
            Check(!me.Options().OfType<HeroPowerTask>().Any(), seat + "usable with only a vanilla minion");
            var gnome = ToBoard(me, LeperGnome);
            var enemyGnome = ToBoard(me.Opponent, LeperGnome);
            int enemyHp = me.Opponent.Hero.Health, myHp = me.Hero.Health;
            UsePower(g, me, null);
            Check(me.Opponent.Hero.Health == enemyHp - 2 && me.Hero.Health == myHp, seat + "Leper Gnome's Deathrattle: enemy " + (enemyHp - me.Opponent.Hero.Health) + ", me " + (myHp - me.Hero.Health));
            Check(!gnome.IsDead && gnome.Zone == me.BoardZone && !enemyGnome.IsDead, seat + "the minion died");
            Check(me.Hero.HeroPower.IsExhausted, seat + "not exhausted");
        }
        // a Deathrattle that summons (nested effect, the minion stays): Harvest Golem
        var g2 = SlateGame(SlateContent.DeathGames);
        var p2 = g2.Player1;
        var golem = ToBoard(p2, HarvestGolem);
        UsePower(g2, p2, null);
        Check(p2.BoardZone.Count == 2 && golem.Zone == p2.BoardZone, "Harvest Golem: board " + string.Join(",", p2.BoardZone.Select(m => m.Card.Id).ToArray()));
        // a Silenced Deathrattle minion is not eligible
        var g3 = SlateGame(SlateContent.DeathGames);
        var silenced = ToBoard(g3.Player1, LeperGnome);
        silenced.Silence();
        Check(!g3.Player1.Options().OfType<HeroPowerTask>().Any(), "a Silenced Deathrattle is eligible");
    }

    static void TestSavageInstincts()
    {
        string beast = VanillaBeast();
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI " : "";
            var g = PowerGame(SlateContent.Hero, SlateContent.SavageInstincts, CardClass.HUNTER, ai, true);
            var me = g.CurrentPlayer;
            Check(!me.Options().OfType<HeroPowerTask>().Any(), seat + "Savage Instincts is clickable");
            Check(me.Hero.HeroPower.ActivatedTrigger != null, seat + "not switched on");
            int hand = me.HandZone.Count;
            PlayFromHand(g, me, ToHand(me, filler), null);                      // not a Beast
            Check(me.HandZone.Count == hand, seat + "a non-Beast triggered it");
            PlayFromHand(g, me, ToHand(me, beast), null);                       // first Beast
            var gen = me.HandZone.Count == hand + 1 ? me.HandZone.Last() : null;
            Check(gen != null && gen.Card.Cost == 2 && gen.Card.IsRace(Race.BEAST) && DuelsGenerationPool.Ineligible(gen.Card) == null && gen.Controller == me,
                seat + "first Beast: " + (gen == null ? "nothing" : gen.Card.Id));
            int mark = g.PowerHistory.Full.Count;
            PlayFromHand(g, me, ToHand(me, beast), null);                       // second Beast this turn
            Check(me.HandZone.Count == hand + 1, seat + "a second Beast triggered it");
            ToBoard(me, beast);                                                  // summoned, not played
            Check(me.HandZone.Count == hand + 1, seat + "a summoned Beast triggered it");
            NextOwnTurn(g);
            Mana(me, 10);
            ToBoard(me, beast);
            int h2 = me.HandZone.Count;
            Check(me.HandZone.Count == h2, "");
            PlayFromHand(g, me, ToHand(me, beast), null);                       // next turn's first Beast card
            Check(me.HandZone.Count == h2 + 1 && me.HandZone.Last().Card.IsRace(Race.BEAST), seat + "next turn: no card");
            // the opponent's Beast plays never trigger it
            EndTurn(g);
            Mana(me.Opponent, 10);
            int h3 = me.HandZone.Count;
            PlayFromHand(g, me.Opponent, ToHand(me.Opponent, beast), null);
            Check(me.HandZone.Count == h3, seat + "the opponent's Beast triggered it");
            // replaced: stops at once
            EndTurn(g);
            ReplacePower(g, me, SlateContent.SurvivalTraining);
            int h4 = me.HandZone.Count;
            PlayFromHand(g, me, ToHand(me, beast), null);
            Check(me.HandZone.Count == h4, seat + "still works after replacement");
        }
        // full hand: nothing generated, nothing burned
        var gf = SlateGame(SlateContent.SavageInstincts);
        registry.ActivatePassiveHeroPowers(gf);
        var pf = gf.Player1;
        while (pf.HandZone.Count < 9) ToHand(pf, filler);
        var b = ToHand(pf, beast);
        PlayFromHand(gf, pf, b, null);
        ToHand(pf, filler);
        Check(pf.HandZone.Count == 10, "full hand " + pf.HandZone.Count);
        // presentation: the generated card comes inside a spawn-to-hand sub-spell sourced by the power
        var gp = PowerGame(SlateContent.Hero, SlateContent.SavageInstincts, CardClass.HUNTER, false, true);
        int m0 = gp.PowerHistory.Full.Count;
        PlayFromHand(gp, gp.Player1, ToHand(gp.Player1, beast), null);
        var sub = Rows(gp, m0).OfType<PowerHistorySubSpellStart>().FirstOrDefault(s => s.SpellPrefabGuid == DuelsFx.EarthSandSpawnToHand);
        Check(sub != null && sub.Source == gp.Player1.Hero.HeroPower.Id, "spawn-to-hand sub-spell");
    }

    // ---- Signature Treasures ---------------------------------------------------------------------------------------------

    static void TestSlatesSyringe()
    {
        string beast = VanillaBeast();
        string big = BigMinion(6);
        // a big enemy: exactly 4/4 moves
        var g = PowerGame(SlateContent.Hero, SlateContent.SurvivalTraining, CardClass.HUNTER, false, true);
        var p = g.Player1;
        var mine = ToBoard(p, beast);
        var enemy = ToBoard(g.Player2, big);
        int ea = enemy.AttackDamage, eh = enemy.Health, ma = mine.AttackDamage, mh = mine.Health;
        int mark = g.PowerHistory.Full.Count;
        PlayFromHand(g, p, ToHand(p, SlateContent.SlatesSyringe), enemy);
        Check(enemy.AttackDamage == Math.Max(0, ea - 4) && enemy.Health == eh - 4 && enemy[GameTag.HEALTH] == enemy.Card.Health - 4, "enemy " + ea + "/" + eh + " -> " + enemy.AttackDamage + "/" + enemy.Health);
        Check(mine.AttackDamage == ma + Math.Min(4, ea) && mine.Health == mh + 4, "beast " + ma + "/" + mh + " -> " + mine.AttackDamage + "/" + mine.Health);
        var sub = Rows(g, mark).OfType<PowerHistorySubSpellStart>().FirstOrDefault(s => s.SpellPrefabGuid == DuelsFx.AbsorbGreen);
        Check(sub != null && sub.Targets.Contains(enemy.Id) && sub.Targets.Contains(mine.Id), "absorb sub-spell with both targets");
        // a damaged small enemy: only what it has; it dies
        var g2 = SlateGame(SlateContent.SurvivalTraining);
        var p2 = g2.Player1;
        var mine2 = ToBoard(p2, beast);
        var small = ToBoard(g2.Player2, BigMinion(5));
        small.Damage = small.Health - 2;                                    // 2 Health left
        int sa = Math.Min(4, small.AttackDamage), m2a = mine2.AttackDamage, m2h = mine2.Health;
        PlayFromHand(g2, p2, ToHand(p2, SlateContent.SlatesSyringe), small);
        Check(small.IsDead || small.Zone != g2.Player2.BoardZone, "a 0-Health enemy survived");
        Check(mine2.AttackDamage == m2a + sa && mine2.Health == m2h + 2, "beast got " + (mine2.AttackDamage - m2a) + "/" + (mine2.Health - m2h) + ", expected " + sa + "/2");
        // only friendly Beasts receive; no Beast: the enemy still loses the stats (configurable)
        var g3 = SlateGame(SlateContent.SurvivalTraining);
        var p3 = g3.Player1;
        var notBeast = ToBoard(p3, filler);
        var e3 = ToBoard(g3.Player2, big);
        int na = notBeast.AttackDamage, e3h = e3.Health;
        PlayFromHand(g3, p3, ToHand(p3, SlateContent.SlatesSyringe), e3);
        Check(notBeast.AttackDamage == na && e3.Health == e3h - 4, "no Beast: non-Beast " + na + "->" + notBeast.AttackDamage + ", enemy " + e3h + "->" + e3.Health);
        SlateContent.SyringeStealsWithoutBeast = false;
        try
        {
            var g4 = SlateGame(SlateContent.SurvivalTraining);
            var e4 = ToBoard(g4.Player2, big);
            int e4h = e4.Health;
            PlayFromHand(g4, g4.Player1, ToHand(g4.Player1, SlateContent.SlatesSyringe), e4);
            Check(e4.Health == e4h, "config off: enemy changed");
        }
        finally { SlateContent.SyringeStealsWithoutBeast = true; }
        // only enemy minions are targets
        var g5 = SlateGame(SlateContent.SurvivalTraining);
        var own = ToBoard(g5.Player1, beast);
        var syr = ToHand(g5.Player1, SlateContent.SlatesSyringe);
        Mana(g5.Player1, 10);
        Check(!g5.Player1.Options().OfType<PlayCardTask>().Any(o => o.Source == syr && (o.Target == own || o.Target is Hero)), "a friendly minion or a hero is a target");
    }

    static void TestBonecrusher()
    {
        var g = SlateGame(SlateContent.SurvivalTraining);
        var p = g.Player1;
        var gnome = ToBoard(p, LeperGnome); var golem = ToBoard(p, HarvestGolem); var vanilla = ToBoard(p, filler);
        var enemyDr = ToBoard(g.Player2, EngineByName("Loot Hoarder"));
        Kill(g, gnome); Kill(g, golem); Kill(g, vanilla); Kill(g, enemyDr);
        foreach (var m in p.BoardZone.ToList()) Kill(g, m);                       // the Damaged Golem token
        var bone = (Minion)PlayFromHand(g, p, ToHand(p, SlateContent.Bonecrusher), null);
        Check(bone.IsRush && bone.Card.IsRace(Race.BEAST), "Rush/Beast");
        var foe = ToBoard(g.Player2, filler);
        Check(p.Options().OfType<MinionAttackTask>().Any(o => o.Source == bone && o.Target == foe), "Rush: cannot attack a minion at once");
        Check(!p.Options().OfType<MinionAttackTask>().Any(o => o.Source == bone && o.Target is Hero), "Rush: can attack the hero at once");
        Kill(g, foe);
        Kill(g, bone);
        var ids = p.BoardZone.Select(m => m.Card.Id).OrderBy(x => x).ToList();
        Check(ids.SequenceEqual(new[] { LeperGnome, HarvestGolem }.OrderBy(x => x)), "summoned " + string.Join(",", ids.ToArray()));
        // with one other Deathrattle minion dead only one comes back; Bonecrusher itself never
        var g2 = SlateGame(SlateContent.SurvivalTraining);
        var p2 = g2.Player1;
        Kill(g2, ToBoard(p2, LeperGnome));
        var b2 = (Minion)PlayFromHand(g2, p2, ToHand(p2, SlateContent.Bonecrusher), null);
        Kill(g2, b2);
        Check(p2.BoardZone.Count == 1 && p2.BoardZone[0].Card.Id == LeperGnome, "one dead Deathrattle minion: " + string.Join(",", p2.BoardZone.Select(m => m.Card.Id).ToArray()));
        // nothing died before: nothing (it does not resummon itself)
        var g3 = SlateGame(SlateContent.SurvivalTraining);
        var b3 = (Minion)PlayFromHand(g3, g3.Player1, ToHand(g3.Player1, SlateContent.Bonecrusher), null);
        Kill(g3, b3);
        Check(g3.Player1.BoardZone.Count == 0, "summoned with an empty graveyard");
        // config: both players' dead minions
        SlateContent.BonecrusherFriendlyOnly = false;
        try
        {
            var g4 = SlateGame(SlateContent.SurvivalTraining);
            Kill(g4, ToBoard(g4.Player2, LeperGnome));
            var b4 = (Minion)PlayFromHand(g4, g4.Player1, ToHand(g4.Player1, SlateContent.Bonecrusher), null);
            Kill(g4, b4);
            Check(g4.Player1.BoardZone.Count == 1, "config off: enemy's dead Deathrattle minion not used");
        }
        finally { SlateContent.BonecrusherFriendlyOnly = true; }
    }

    static void TestStalkingPride()
    {
        string beast = VanillaBeast();
        foreach (int played in new[] { 0, 1, 2, 4 })
        {
            var g = SlateGame(SlateContent.SurvivalTraining);
            var p = g.Player1;
            for (int i = 0; i < played; i++) { PlayFromHand(g, p, ToHand(p, beast), null); if (i % 2 == 1) NextOwnTurn(g); }
            ToBoard(p, beast);                                                  // summoned Beasts never count
            foreach (var m in p.BoardZone.ToList()) p.BoardZone.Remove(m);
            PlayFromHand(g, p, ToHand(p, SlateContent.StalkingPride), null);
            int expected = 1 + Math.Min(2, played);
            Check(p.BoardZone.Count == expected && p.BoardZone.All(m => m.Card.IsRace(Race.BEAST) && DuelsGenerationPool.Ineligible(m.Card) == null),
                played + " Beasts played: summoned " + string.Join(",", p.BoardZone.Select(m => m.Card.Id).ToArray()) + " (expected " + expected + ")");
        }
        // board limit
        var gf = SlateGame(SlateContent.SurvivalTraining);
        var pf = gf.Player1;
        for (int i = 0; i < 3; i++) PlayFromHand(gf, pf, ToHand(pf, beast), null);
        while (pf.BoardZone.Count < 6) ToBoard(pf, filler);
        PlayFromHand(gf, pf, ToHand(pf, SlateContent.StalkingPride), null);
        Check(pf.BoardZone.Count == 7, "full board " + pf.BoardZone.Count);
        // per match: a new game starts at 0
        var g2 = SlateGame(SlateContent.SurvivalTraining);
        PlayFromHand(g2, g2.Player1, ToHand(g2.Player1, SlateContent.StalkingPride), null);
        Check(g2.Player1.BoardZone.Count == 1, "a new match counted earlier Beasts");
        Check(catalog.Card(SlateContent.StalkingPride).Text == SlateContent.StalkingPrideText, "custom text");
    }

    static void TestDeathstrider()
    {
        Check(registry.Upgrades.Improves(SlateContent.Deathstrider), "not an improving treasure");
        foreach (int stage in new[] { 1, 2, 3 })
        {
            var g = SlateGame(SlateContent.SurvivalTraining);
            var p = g.Player1;
            var gnomes = new[] { ToBoard(p, LeperGnome), ToBoard(p, LeperGnome) };
            ToBoard(p.Opponent, LeperGnome);
            var strider = ToHand(p, SlateContent.Deathstrider);
            strider[GameTag.TAG_SCRIPT_DATA_NUM_1] = stage;
            int enemy = p.Opponent.Hero.Health, me = p.Hero.Health;
            PlayFromHand(g, p, strider, null);
            int expected = 2 * Math.Min(stage, 2);
            Check(enemy - p.Opponent.Hero.Health == expected && me == p.Hero.Health, "stage " + stage + ": " + (enemy - p.Opponent.Hero.Health) + " damage, expected " + expected);
            Check(gnomes.All(x => !x.IsDead && x.Zone == p.BoardZone), "stage " + stage + ": a Gnome died");
        }
        // no Deathrattle minion: nothing, no crash
        var g2 = SlateGame(SlateContent.SurvivalTraining);
        PlayFromHand(g2, g2.Player1, ToHand(g2.Player1, SlateContent.Deathstrider), null);
        Check(g2.Player1.BoardZone.Count == 1, "empty board");
        // a run after 0 / 4 / 13 completed matches: the entity carries 1 / 3 / 8 (0.34)
        foreach (var kv in new[] { new[] { 0, 1 }, new[] { 4, 3 }, new[] { 13, 8 } })
        {
            var g3 = SlateGame(SlateContent.SurvivalTraining, new[] { SlateContent.Deathstrider }.Concat(Enumerable.Repeat(filler, 19)).ToList());
            registry.ApplyRunUpgrades(g3, kv[0], 0);
            var e = g3.Player1.DeckZone.Concat(g3.Player1.HandZone).First(c => c.Card.Id == SlateContent.Deathstrider);
            Check(e[GameTag.TAG_SCRIPT_DATA_NUM_1] == kv[1], kv[0] + " matches: " + e[GameTag.TAG_SCRIPT_DATA_NUM_1]);
        }
    }

    static void TestCarrotOnAStick()
    {
        string beast = VanillaBeast();
        var g = PowerGame(SlateContent.Hero, SlateContent.SurvivalTraining, CardClass.HUNTER, false, true);
        var p = g.Player1;
        var b1 = ToBoard(p, beast); var b2 = ToBoard(p, beast); var other = ToBoard(p, filler);
        var enemyBeast = ToBoard(g.Player2, beast);
        int a1 = b1.AttackDamage, h1 = b1.Health, oa = other.AttackDamage, ea = enemyBeast.AttackDamage;
        PlayFromHand(g, p, ToHand(p, SlateContent.CarrotOnAStick), null);
        Check(p.Hero.Weapon != null && p.Hero.Weapon.AttackDamage == 1 && p.Hero.Weapon.Durability == 3, "weapon 1/3");
        Check(b1.AttackDamage == a1, "buffed on equip");
        int mark = g.PowerHistory.Full.Count;
        Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == g.Player2.Hero));
        Check(b1.AttackDamage == a1 + 1 && b1.Health == h1 + 1 && b2.AttackDamage == a1 + 1 && other.AttackDamage == oa && enemyBeast.AttackDamage == ea,
            "after attack: " + b1.AttackDamage + "/" + b1.Health + ", other " + other.AttackDamage + ", enemy Beast " + enemyBeast.AttackDamage);
        Check(p.Hero.Weapon.Durability == 2, "durability " + p.Hero.Weapon.Durability);
        Check(Rows(g, mark).OfType<PowerHistorySubSpellStart>().Any(s => s.SpellPrefabGuid == DuelsFx.BeastBuffRoar && s.Targets.Count == 2), "buff effect on the two Beasts");
        NextOwnTurn(g);
        Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == g.Player2.Hero));
        Check(b1.AttackDamage == a1 + 2 && b1.Health == h1 + 2, "second attack: " + b1.AttackDamage + "/" + b1.Health);
    }

    // ---- run -------------------------------------------------------------------------------------------------------------

    static void SlateRun()
    {
        RunManager m = null; string folder = null;
        for (int seed = 2000; seed < 2200; seed++)
        {
            folder = Work("slate-run-" + seed);
            m = Manager(folder);
            m.NewRun(seed);
            if (m.Current.HeroOffer.Contains(SlateContent.Hero)) break;
            m = null;
        }
        Check(m != null, "Slate never offered");
        m.ChooseHero(SlateContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "HUNTER" }), "classes");
        Check(m.Current.PowerOffer.Count == 3 && m.Current.PowerOffer.All(SlateContent.Powers.Contains), "power offer " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(SlateContent.SavageInstincts);
        Check(m.Current.TreasureOffer.Count == 6 && m.Current.TreasureOffer.All(SlateContent.Treasures.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(SlateContent.Deathstrider);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "HUNTER" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("HUNTER")), "a non-Hunter card is eligible");
        var mage = m.Pool.EligibleSingles(new[] { "MAGE" }).First(c => c.Class == "MAGE").Id;
        Check(m.ValidateDeck(eligible.Take(14).Select(c => c.Id).Concat(new[] { mage }).ToList()).Count > 0, "a Mage card was accepted in Slate's deck");
        var deck = AutoDeck(m, 2024);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == SlateContent.Hero && setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Count(id => SlateContent.Treasures.Contains(id)) == 1, "setup");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == SlateContent.Hero && g.Player1.HeroClass == CardClass.HUNTER && g.Player1.Hero.HeroPower.Card.Id == SlateContent.SavageInstincts, "engine hero");
        // The engine may have activated the power during StartGame. Verify Slate's own trigger,
        // including idempotence, instead of counting newly activated powers on both seats.
        registry.ActivatePassiveHeroPowers(g);
        var trigger = g.Player1.Hero.HeroPower.ActivatedTrigger;
        Check(trigger != null, "Savage Instincts has no trigger in a run match");
        registry.ActivatePassiveHeroPowers(g);
        Check(ReferenceEquals(trigger, g.Player1.Hero.HeroPower.ActivatedTrigger), "Savage Instincts trigger was replaced");
        var st = Reopen(folder).LoadCurrent();
        Check(st.HeroCardId == SlateContent.Hero && st.SignatureTreasureId == SlateContent.Deathstrider && st.Deck.SequenceEqual(deck), "save/load");
    }
}
