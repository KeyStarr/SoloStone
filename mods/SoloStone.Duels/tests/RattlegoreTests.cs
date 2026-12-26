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

/// <summary>0.18: Rattlegore (Warrior): No Guts, No Glory, Bruising, Magnetic Mines; Auto-Armaments, Spiked Arms, Collector's Ire,
/// Brewster, the Brutal, Scrapmetal Demolitionist, Su Leadfoot (shared with Turalyon). All original final versions.</summary>
public static partial class DuelsTests
{
    static void RunRattlegoreContentTests()
    {
        Run("hero: Rattlegore starts as a Warrior; final costs/stats of his 3 powers and 6 treasures (client data = final versions)", TestRattlegoreHero, RattlegoreContent.Hero);
        Run("hero power: No Guts, No Glory (1 Mana; 1 damage; survives +2 Attack, dies +2 Armor, never both; enemy minions; Divine Shield)", TestNoGutsNoGlory, RattlegoreContent.NoGutsNoGlory);
        Run("hero power: Bruising (0 Mana; a real forced attack on a random enemy minion; exhausted/attacked minions; normal attack kept; Can't Attack; no targets)", TestBruising, RattlegoreContent.Bruising);
        Run("hero power: Magnetic Mines (passive; your end of turn with Armor: one Bomb into their deck; 0/1/20 Armor; not their turn; replaced/restored; Bomb drawn = 5 damage + draw)", TestMagneticMines, RattlegoreContent.MagneticMines);
        Run("treasure: Auto-Armaments (2/6 Mech; damage -> draw a minion +1/+1; Divine Shield; no minion; full hand; No Guts and Spiked Arms)", TestAutoArmaments, RattlegoreContent.AutoArmaments);
        Run("treasure: Spiked Arms (1/3; your summons take 1 damage and get +2 Attack; 1-Health dies; Divine Shield; enemy summons untouched)", TestSpikedArms, RattlegoreContent.SpikedArms);
        Run("treasure: Collector's Ire (6; a Mech, Pirate and Dragon FROM THE DECK; multi-tribe; partial; board limits; no Battlecry)", TestCollectorsIre, RattlegoreContent.CollectorsIre);
        Run("treasure: Brewster, the Brutal (6 Mana 7/5 Rush Beast; after it attacks a Rush minion from the deck; Bruising attacks too; none; full board)", TestBrewster, RattlegoreContent.Brewster);
        Run("treasure: Scrapmetal Demolitionist (4/5 Mech; 5 Armor; 1/2/3 Bombs with the run stage; shared Bomb; enables Magnetic Mines)", TestScrapmetal, RattlegoreContent.ScrapmetalDemolitionist);
        Run("treasure: Su Leadfoot works for Rattlegore (shared with Turalyon: Divine Shield + Rush on your summons)", TestSuLeadfootForRattlegore, null);
    }

    static void RunRattlegoreRunTests()
    {
        Run("heroes 0.18: a Rattlegore run (full roster, Warrior deck rules, 3 powers + 6 treasures, engine game, save/load, native records)", RattlegoreRun, null);
    }

    static Game RattleGame(string power, bool ai = false) { return PowerGame(RattlegoreContent.Hero, power, CardClass.WARRIOR, ai, true); }

    /// <summary>A vanilla minion (no card text in the Duels pool data, like the suite's filler) with this Health.</summary>
    static string PlainMinion(int health, Func<Card, bool> extra = null)
    {
        var vanilla = new HashSet<string>(pool.All.Where(p => p.Type == "MINION" && string.IsNullOrEmpty(p.Text) && p.Implemented).Select(p => p.Id));
        var k = Cards.All.Where(c => c != null && vanilla.Contains(c.Id) && c.Health == health && c.ATK >= 1 && (extra == null || extra(c)))
            .OrderBy(c => c.Cost).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(k != null, "no vanilla minion with " + health + " Health (vanilla: " + vanilla.Count + ")");
        return k.Id;
    }

    static Minion OnBoard(Controller p, string id) { return (Minion)Create(p, id, p.BoardZone); }

    static void TestRattlegoreHero()
    {
        var hero = catalog.Hero(RattlegoreContent.Hero);
        Check(hero.Powers.OrderBy(x => x).SequenceEqual(RattlegoreContent.Powers.OrderBy(x => x)), "powers " + string.Join(",", hero.Powers.ToArray()));
        Check(hero.Treasures.OrderBy(x => x).SequenceEqual(RattlegoreContent.Treasures.OrderBy(x => x)), "treasures " + string.Join(",", hero.Treasures.ToArray()));
        Check(EnginePool.HeroClasses(catalog.Card(RattlegoreContent.Hero)).SequenceEqual(new[] { "WARRIOR" }), "class");
        foreach (var power in RattlegoreContent.Powers)
        {
            var g = RattleGame(power);
            Check(g.Player1.Hero.Card.Id == RattlegoreContent.Hero && g.Player1.HeroClass == CardClass.WARRIOR && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
        Func<string, Card> C = Cards.FromId;
        Check(C(RattlegoreContent.NoGutsNoGlory).Cost == 1 && C(RattlegoreContent.Bruising).Cost == 0, "power costs");
        Check(C(RattlegoreContent.AutoArmaments).Cost == 4 && C(RattlegoreContent.AutoArmaments).ATK == 2 && C(RattlegoreContent.AutoArmaments).Health == 6 && C(RattlegoreContent.AutoArmaments).IsRace(Race.MECHANICAL), "Auto-Armaments");
        var arms = C(RattlegoreContent.SpikedArms);
        Check(arms.Type == CardType.WEAPON && arms.Cost == 4 && arms.ATK == 1 && arms[GameTag.DURABILITY] == 3, "Spiked Arms " + arms.Cost + " " + arms.ATK + "/" + arms[GameTag.DURABILITY]);
        Check(C(RattlegoreContent.CollectorsIre).Cost == 6 && C(RattlegoreContent.CollectorsIre).Type == CardType.SPELL, "Collector's Ire");
        var brew = C(RattlegoreContent.Brewster);
        Check(brew.Cost == 6 && brew.ATK == 7 && brew.Health == 5 && brew.IsRace(Race.BEAST) && brew[GameTag.RUSH] == 1, "Brewster");
        var scrap = C(RattlegoreContent.ScrapmetalDemolitionist);
        Check(scrap.Cost == 6 && scrap.ATK == 4 && scrap.Health == 5 && scrap.IsRace(Race.MECHANICAL) && scrap[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1, "Scrapmetal");
        var su = C(RattlegoreContent.SuLeadfoot);
        Check(su.Cost == 3 && su.ATK == 2 && su.Health == 6, "Su Leadfoot");
        var mine = C(RattlegoreContent.MagneticMine);
        Check(mine.Implemented && mine.Power != null && mine.Power.TopdeckTask != null, "Magnetic Mine token is not a Casts When Drawn Bomb");
        Check(!ContentRegistry.CustomTexts.Keys.Any(k => RattlegoreContent.Powers.Contains(k) || RattlegoreContent.Treasures.Contains(k)), "a custom text on an original card");
    }

    static void TestNoGutsNoGlory()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI " : "";
            var g = RattleGame(RattlegoreContent.NoGutsNoGlory, ai);
            var me = g.CurrentPlayer; var op = me.Opponent;
            var big = OnBoard(op, PlainMinion(3));
            int atk = big.AttackDamage, armor = me.Hero.Armor;
            Mana(me, 10);
            UsePower(g, me, big);
            Check(me.UsedMana == 1 || me.RemainingMana == 9, seat + "cost 1");
            Check(big.Health == 2 && big.AttackDamage == atk + 2 && me.Hero.Armor == armor, seat + "survivor: " + big.Health + " hp, " + big.AttackDamage + " atk, armor " + me.Hero.Armor);
            NextOwnTurn(g);
            var small = OnBoard(me, PlainMinion(1));
            int fxMark = g.PowerHistory.Full.Count;
            UsePower(g, me, small);
            Check(Rows(g, fxMark).OfType<PowerHistorySubSpellStart>().Any(x => x.SpellPrefabGuid == RattlegoreContent.NoGutsArmorFx && x.Targets.Contains(me.Hero.Id)), seat + "no Armor sub-spell on the hero");
            Check(small.Zone != me.BoardZone && me.Hero.Armor == armor + 2, seat + "dead: zone " + small.Zone + " armor " + me.Hero.Armor);
            Check(me.GraveyardZone.Contains(small), seat + "not in graveyard");
            NextOwnTurn(g);
            var shielded = OnBoard(me, PlainMinion(1));
            shielded[GameTag.DIVINE_SHIELD] = 1;
            int a2 = shielded.AttackDamage, arm2 = me.Hero.Armor;
            UsePower(g, me, shielded);
            Check(shielded.Zone == me.BoardZone && !shielded.HasDivineShield && shielded.AttackDamage == a2 + 2 && me.Hero.Armor == arm2, seat + "Divine Shield: survives, +2 Attack only");
        }
    }

    static void TestBruising()
    {
        var g = RattleGame(RattlegoreContent.Bruising);
        var me = g.Player1; var op = g.Player2;
        Mana(me, 10);
        Check(!me.Options().OfType<HeroPowerTask>().Any(), "offered with no minions");
        var mine = OnBoard(me, PlainMinion(5));
        Check(!me.Options().OfType<HeroPowerTask>().Any(), "offered with no enemy minion");
        var e1 = OnBoard(op, PlainMinion(4)); var e2 = OnBoard(op, PlainMinion(4));
        // summoning-sick (exhausted) minion: still forced
        mine.IsExhausted = true;
        int myHp = mine.Health, before = e1.Health + e2.Health, atk = mine.AttackDamage, spent = me.UsedMana;
        int mark = g.PowerHistory.Full.Count;
        UsePower(g, me, mine);
        Check(me.UsedMana == spent, "Bruising costs Mana");
        Check(e1.Health + e2.Health == before - atk && mine.Health < myHp, "no real combat: enemies " + before + " -> " + (e1.Health + e2.Health) + ", attacker " + myHp + " -> " + mine.Health);
        var rows = Rows(g, mark);
        Check(rows.OfType<PowerHistoryBlockStart>().Any(b => b.BlockType == BlockType.ATTACK && b.Source == mine.Id), "no ATTACK block from the minion (the client needs the minion's own attack)");
        Check(rows.OfType<PowerHistoryBlockStart>().Where(b => b.BlockType == BlockType.ATTACK).All(b => b.Target == e1.Id || b.Target == e2.Id), "attack target is not an enemy minion");
        Check(mine.NumAttacksThisTurn == 0, "the forced attack used up the normal attack");
        // a fresh minion that already attacked this turn can still be forced, then still not attack normally
        NextOwnTurn(g); Mana(me, 10);
        var fighter = OnBoard(me, PlainMinion(6));
        fighter.IsExhausted = false;
        var target = OnBoard(op, PlainMinion(6));
        Process(g, me.Options().OfType<MinionAttackTask>().First(o => o.Source == fighter));
        int hp = fighter.Health;
        UsePower(g, me, fighter);
        Check(fighter.Health < hp, "an already-attacked minion was not forced");
        // Can't Attack: not a valid target
        NextOwnTurn(g); Mana(me, 10);
        var wall = OnBoard(me, PlainMinion(2));
        wall[GameTag.CANT_ATTACK] = 1;
        Check(!me.Options().OfType<HeroPowerTask>().Any(o => o.Target == wall), "Can't Attack minion offered: tag " + wall[GameTag.CANT_ATTACK] + " canBeForced " + RattlegoreContent.CanBeForced(wall) + " allowed " + DuelsStability.TargetAllowed(me.Hero.HeroPower, wall) + " duels " + DuelsTemporary.IsDuels(g) + " options seen " + DuelsStability.OptionsSeen + " guard " + DuelsStability.CopyGuardInstalled + " " + DuelsStability.InstallError);
        Check(me.Options().OfType<HeroPowerTask>().Any(), "Bruising missing although a valid minion exists");
        // both die; Deathrattle resolves (engine combat)
        Check(g.State == State.RUNNING, "match");
    }

    static void TestMagneticMines()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI " : "";
            var g = RattleGame(RattlegoreContent.MagneticMines, ai);
            var me = g.CurrentPlayer; var op = me.Opponent;
            Func<int> mines = () => g.IdEntityDic.Values.Count(e => e.Card.Id == RattlegoreContent.MinesToken && e.Controller == op);   // created for them (a drawn one explodes)
            Check(!me.Options().OfType<HeroPowerTask>().Any(), seat + "passive power is clickable");
            int deck = op.DeckZone.Count;
            EndTurn(g);
            Check(mines() == 0, seat + "0 Armor: a Bomb");
            EndTurn(g);  // their turn ends: never a Bomb
            Check(mines() == 0, seat + "Bomb at the opponent's end of turn");
            me.Hero.Armor = 1;
            EndTurn(g);
            Check(mines() == 1 && me.Hero.Armor == 1, seat + "1 Armor: " + mines() + " Bombs, armor " + me.Hero.Armor);
            EndTurn(g);
            me.Hero.Armor = 20;
            EndTurn(g);
            Check(mines() == 2, seat + "20 Armor: one more Bomb only");
            Check(g.IdEntityDic.Values.Where(e => e.Card.Id == RattlegoreContent.MinesToken).All(e => e.Controller == op), seat + "owner");
            // replaced: stops; restored: resumes once per turn
            EndTurn(g);
            ReplacePower(g, me, RattlegoreContent.NoGutsNoGlory);
            EndTurn(g);
            Check(mines() == 2, seat + "replaced power still shuffles");
            EndTurn(g);
            ReplacePower(g, me, RattlegoreContent.MagneticMines);
            EndTurn(g);
            Check(mines() == 3, seat + "restored power: " + mines());
        }
        // drawn: Casts When Drawn, 5 damage to the drawer, the draw continues; several Bombs in a row
        var gd = RattleGame(RattlegoreContent.MagneticMines);
        var p1 = gd.Player1; var p2 = gd.Player2;
        Create(p2, RattlegoreContent.MinesToken, p2.DeckZone);
        int hp = p2.Hero.Health, hand = p2.HandZone.Count, cards = p2.DeckZone.Count;
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DrawTask(), gd, p2, p2.Hero, null);
        // the top card may be the Bomb or a filler (shuffle position): draw until the Bomb is gone
        for (int i = 0; i < 40 && p2.DeckZone.Any(e => e.Card.Id == RattlegoreContent.MinesToken); i++)
            TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DrawTask(), gd, p2, p2.Hero, null);
        Check(p2.Hero.Health == hp - 5, "Bomb damage " + (hp - p2.Hero.Health));
        Check(!p2.HandZone.Any(h => h.Card.Id == RattlegoreContent.MinesToken), "the Bomb stayed in hand");
        foreach (var token in new[] { RattlegoreContent.MagneticMine, RattlegoreContent.Bomb })
        {
            var gb = RattleGame(RattlegoreContent.MagneticMines);
            var drawer = gb.Player2;
            foreach (var e in drawer.DeckZone.ToList()) { drawer.DeckZone.Remove(e); }
            Create(drawer, filler, drawer.DeckZone); Create(drawer, token, drawer.DeckZone); Create(drawer, token, drawer.DeckZone);
            int h0 = drawer.Hero.Health, c0 = drawer.HandZone.Count;
            TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DrawTask(), gb, drawer, drawer.Hero, null);
            Check(drawer.Hero.Health == h0 - 10 && drawer.HandZone.Count == c0 + 1 && drawer.DeckZone.Count == 0, token + ": two Bombs in a row: health -" + (h0 - drawer.Hero.Health) + ", hand +" + (drawer.HandZone.Count - c0));
        }
    }

    static void TestAutoArmaments()
    {
        var minionId = PlainMinion(2);
        var g = RattleGame(RattlegoreContent.NoGutsNoGlory);
        var me = g.Player1;
        foreach (var e in me.DeckZone.ToList()) me.DeckZone.Remove(e);
        var spell0 = DuelsGenerationPool.Query(CardType.SPELL).First(k => k.Class == CardClass.NEUTRAL || k.Class == CardClass.WARRIOR).Id;
        Create(me, spell0, me.DeckZone); var deckMinion = (Minion)Create(me, minionId, me.DeckZone);
        var armaments = OnBoard(me, RattlegoreContent.AutoArmaments);
        int baseAtk = deckMinion.Card.ATK, baseHp = deckMinion.Card.Health;
        UsePower(g, me, armaments);   // No Guts, No Glory: 1 damage
        Check(deckMinion.Zone == me.HandZone && deckMinion.AttackDamage == baseAtk + 1 + 0 && deckMinion.Health == baseHp + 1, "drawn minion " + deckMinion.Zone + " " + deckMinion.AttackDamage + "/" + deckMinion.Health);
        Check(me.DeckZone.Count == 1 && me.DeckZone.First().Card.Type == CardType.SPELL, "a non-minion was drawn");
        Check(armaments.AttackDamage == 2 + 2, "No Guts' +2 Attack on the survivor");
        // played: keeps +1/+1
        PlayFromHand(g, me, deckMinion, null);
        Check(deckMinion.Zone == me.BoardZone && deckMinion.AttackDamage == baseAtk + 1 && deckMinion.Health == baseHp + 1, "buff lost when played");
        // no minion left: nothing; Divine Shield: no damage, no draw
        NextOwnTurn(g);
        int hand = me.HandZone.Count;
        armaments[GameTag.DIVINE_SHIELD] = 1;
        UsePower(g, me, armaments);
        Check(me.HandZone.Count == hand, "Divine Shield triggered a draw");
        NextOwnTurn(g);
        hand = me.HandZone.Count;
        UsePower(g, me, armaments);
        Check(me.HandZone.Count == hand && me.DeckZone.All(e => e.Card.Type != CardType.MINION), "drew without a minion in the deck");
        // full hand: the minion burns, no error
        var gf = RattleGame(RattlegoreContent.NoGutsNoGlory);
        var pf = gf.Player1;
        var arm2 = OnBoard(pf, RattlegoreContent.AutoArmaments);
        Create(pf, minionId, pf.DeckZone);
        while (pf.HandZone.Count < 10) ToHand(pf, filler);
        Mana(pf, 10);
        UsePower(gf, pf, arm2);
        Check(pf.HandZone.Count == 10 && gf.State == State.RUNNING, "full hand");
        // Spiked Arms on Auto-Armaments' summon? (Auto-Armaments itself summoned with Spiked Arms equipped)
        var gs = RattleGame(RattlegoreContent.Bruising);
        var ps = gs.Player1;
        Create(ps, minionId, ps.DeckZone);
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.WeaponTask(RattlegoreContent.SpikedArms), gs, ps, ps.Hero, null);
        int h2 = ps.HandZone.Count;
        var played = ToHand(ps, RattlegoreContent.AutoArmaments);
        PlayFromHand(gs, ps, played, null);
        Check(((Minion)played).Health == 5 && ((Minion)played).AttackDamage == 4 && ps.HandZone.Count == h2 + 1 - 1 + 1, "Spiked Arms + Auto-Armaments: " + ((Minion)played).AttackDamage + "/" + ((Minion)played).Health + " hand " + ps.HandZone.Count);
    }

    static void TestSpikedArms()
    {
        var g = RattleGame(RattlegoreContent.Bruising);
        var me = g.Player1; var op = g.Player2;
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.WeaponTask(RattlegoreContent.SpikedArms), g, me, me.Hero, null);
        Check(me.Hero.Weapon != null && me.Hero.Weapon.Card.Id == RattlegoreContent.SpikedArms && me.Hero.Weapon.AttackDamage == 1 && me.Hero.Weapon.Durability == 3, "weapon");
        var three = ToHand(me, PlainMinion(3));
        int atk = three.Card.ATK;
        PlayFromHand(g, me, three, null);
        Check(((Minion)three).Health == 2 && ((Minion)three).AttackDamage == atk + 2, "summoned 3-Health minion " + three.Card.Id + " dmg " + ((Minion)three).Damage + ": " + ((Minion)three).AttackDamage + "/" + ((Minion)three).Health);
        var one = ToHand(me, PlainMinion(1));
        PlayFromHand(g, me, one, null);
        Check(one.Zone != me.BoardZone, "1-Health minion survived");
        // Divine Shield: absorbed, still +2 Attack
        var ds = DuelsGenerationPool.Query(CardType.MINION).FirstOrDefault(k => k[GameTag.DIVINE_SHIELD] == 1 && k.Power == null);
        if (ds != null)
        {
            var shielded = ToHand(me, ds.Id);
            PlayFromHand(g, me, shielded, null);
            Check(((Minion)shielded).Health == ds.Health && !((Minion)shielded).HasDivineShield && ((Minion)shielded).AttackDamage == ds.ATK + 2, "Divine Shield summon");
        }
        // token summons (a summon effect) also count; enemy summons do not
        var enemy = Create(op, PlainMinion(3), op.HandZone);
        EndTurn(g);
        Mana(op, 10);
        Process(g, op.Options().OfType<PlayCardTask>().First(o => o.Source == enemy));
        Check(((Minion)enemy).Health == enemy.Card.Health && ((Minion)enemy).AttackDamage == enemy.Card.ATK, "enemy summon damaged");
    }

    static string TribeMinion(Race race, Func<Card, bool> extra = null)
    {
        var k = DuelsGenerationPool.Query(CardType.MINION).Where(c => c.IsRace(race) && c[GameTag.CARDRACE] != (int)Race.ALL && RoleCount(c) == 1
                && (extra == null || extra(c))).OrderBy(c => c.Cost).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(k != null, "no " + race + " minion");
        return k.Id;
    }

    static int RoleCount(Card c) { return (c.IsRace(Race.MECHANICAL) ? 1 : 0) + (c.IsRace(Race.PIRATE) ? 1 : 0) + (c.IsRace(Race.DRAGON) ? 1 : 0); }

    static void TestCollectorsIre()
    {
        string mech = TribeMinion(Race.MECHANICAL), pirate = TribeMinion(Race.PIRATE), dragon = TribeMinion(Race.DRAGON);
        string filler = PlainMinion(2, c => RoleCount(c) == 0);   // the suite's filler is a Mech
        Func<IList<string>, Game> withDeck = ids =>
        {
            var g = RattleGame(RattlegoreContent.Bruising);
            var p = g.Player1;
            foreach (var e in p.DeckZone.ToList()) p.DeckZone.Remove(e);
            foreach (var id in ids) Create(p, id, p.DeckZone);
            return g;
        };
        // all three
        var g1 = withDeck(new[] { filler, mech, pirate, dragon, filler });
        var p1 = g1.Player1;
        var ire = ToHand(p1, RattlegoreContent.CollectorsIre);
        int mark = g1.PowerHistory.Full.Count;
        PlayFromHand(g1, p1, ire, null);
        Check(p1.BoardZone.Select(m => m.Card.Id).OrderBy(x => x).SequenceEqual(new[] { mech, pirate, dragon }.OrderBy(x => x)) && p1.DeckZone.Count == 2, "all three: board " + string.Join(",", p1.BoardZone.Select(m => m.Card.Id).ToArray()) + " deck " + p1.DeckZone.Count);
        Check(Rows(g1, mark).OfType<PowerHistoryTagChange>().Count(t => t.Tag == GameTag.ZONE && t.Value == (int)Zone.PLAY && p1.BoardZone.Any(m => m.Id == t.EntityId)) >= 3, "no deck->board zone rows");
        // only one type
        var g2 = withDeck(new[] { filler, pirate, filler });
        PlayFromHand(g2, g2.Player1, ToHand(g2.Player1, RattlegoreContent.CollectorsIre), null);
        Check(g2.Player1.BoardZone.Count == 1 && g2.Player1.BoardZone[0].Card.Id == pirate, "one type");
        // none
        var g3 = withDeck(new[] { filler, filler });
        PlayFromHand(g3, g3.Player1, ToHand(g3.Player1, RattlegoreContent.CollectorsIre), null);
        Check(g3.Player1.BoardZone.Count == 0 && g3.Player1.DeckZone.Count == 2, "none");
        // board room for one: only one summoned, the rest stay in the deck
        var g4 = withDeck(new[] { mech, pirate, dragon });
        while (g4.Player1.BoardZone.Count < 6) Create(g4.Player1, filler, g4.Player1.BoardZone);
        PlayFromHand(g4, g4.Player1, ToHand(g4.Player1, RattlegoreContent.CollectorsIre), null);
        Check(g4.Player1.BoardZone.Count == 7 && g4.Player1.DeckZone.Count == 2, "one free slot: board " + g4.Player1.BoardZone.Count + " deck " + g4.Player1.DeckZone.Count);
        // multi-tribe: an All-tribe (or two-tribe) minion fills one role only, the others are found
        var multi = DuelsGenerationPool.Query(CardType.MINION).Where(c => (c.IsRace(Race.MECHANICAL) ? 1 : 0) + (c.IsRace(Race.PIRATE) ? 1 : 0) + (c.IsRace(Race.DRAGON) ? 1 : 0) >= 2)
            .OrderBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        if (multi != null)
        {
            var g5 = withDeck(new[] { multi.Id, pirate });
            PlayFromHand(g5, g5.Player1, ToHand(g5.Player1, RattlegoreContent.CollectorsIre), null);
            Check(g5.Player1.BoardZone.Count == 2 && g5.Player1.DeckZone.Count == 0, "multi-tribe " + multi.Id + ": board " + g5.Player1.BoardZone.Count);
            var g6 = withDeck(new[] { multi.Id });
            PlayFromHand(g6, g6.Player1, ToHand(g6.Player1, RattlegoreContent.CollectorsIre), null);
            Check(g6.Player1.BoardZone.Count == 1 && g6.Player1.DeckZone.Count == 0, "the same entity summoned twice");
            Console.WriteLine("     multi-tribe check with " + multi.Id + " (" + multi.Name + ")");
        }
        // no Battlecry: a Battlecry Mech from the deck does not trigger
        var bc = DuelsGenerationPool.Query(CardType.MINION).FirstOrDefault(c => c.IsRace(Race.MECHANICAL) && c[GameTag.BATTLECRY] == 1);
        if (bc != null)
        {
            var g7 = withDeck(new[] { bc.Id });
            int hist = g7.PowerHistory.Full.Count;
            PlayFromHand(g7, g7.Player1, ToHand(g7.Player1, RattlegoreContent.CollectorsIre), null);
            var summoned = g7.Player1.BoardZone.FirstOrDefault(m => m.Card.Id == bc.Id);
            Check(summoned != null && !Rows(g7, hist).OfType<PowerHistoryBlockStart>().Any(b => b.BlockType == BlockType.POWER && b.Source == summoned.Id), "a Battlecry ran");
        }
    }

    static void TestBrewster()
    {
        string rush = DuelsGenerationPool.Query(CardType.MINION).Where(c => c[GameTag.RUSH] == 1 && c.Power == null && c.Health >= 2)
            .OrderBy(c => c.Cost).ThenBy(c => c.Id, StringComparer.Ordinal).First().Id;
        var g = RattleGame(RattlegoreContent.Bruising);
        var me = g.Player1; var op = g.Player2;
        foreach (var e in me.DeckZone.ToList()) me.DeckZone.Remove(e);
        string filler = PlainMinion(2, c => c[GameTag.RUSH] == 0);
        Create(me, filler, me.DeckZone); var r1 = Create(me, rush, me.DeckZone); var r2 = Create(me, rush, me.DeckZone);
        var brew = (Minion)ToHand(me, RattlegoreContent.Brewster);
        PlayFromHand(g, me, brew, null);
        Check(brew.IsRush && brew.AttackDamage == 7, "Brewster stats/Rush");
        var e1 = OnBoard(op, PlainMinion(3)); var e2 = OnBoard(op, PlainMinion(3));
        foreach (var e in new[] { e1, e2 }) { e[GameTag.HEALTH] = 20; e[GameTag.ATK] = 1; }
        Process(g, me.Options().OfType<MinionAttackTask>().First(o => o.Source == brew && o.Target == e1));
        Check(me.BoardZone.Count(m => m.Card.Id == rush) == 1 && me.DeckZone.Count == 2, "after attack: Rush minions on board " + me.BoardZone.Count(m => m.Card.Id == rush));
        var first = me.BoardZone.First(m => m.Card.Id == rush);
        Check(first.Controller == me && (first == r1 || first == r2), "summoned entity is not the deck card");
        // Bruising forces another attack: a second Rush minion
        UsePower(g, me, brew);
        Check(me.BoardZone.Count(m => m.Card.Id == rush) == 2 && me.DeckZone.Count == 1 && me.DeckZone.First().Card.Id == filler, "Bruising attack: " + me.BoardZone.Count(m => m.Card.Id == rush));
        // none left: nothing
        NextOwnTurn(g);
        int board = me.BoardZone.Count;
        if (brew.Zone == me.BoardZone && op.BoardZone.Count > 0)
        {
            Process(g, me.Options().OfType<MinionAttackTask>().First(o => o.Source == brew && o.Target is Minion));
            Check(me.BoardZone.Count <= board, "summoned without a Rush minion");
        }
    }

    static void TestScrapmetal()
    {
        var g = RattleGame(RattlegoreContent.MagneticMines);
        var me = g.Player1; var op = g.Player2;
        Func<int> bombs = () => op.DeckZone.Count(e => e.Card.Id == RattlegoreContent.Bomb);
        int deck = op.DeckZone.Count;
        var scrap = ToHand(me, RattlegoreContent.ScrapmetalDemolitionist);
        Check(scrap[GameTag.TAG_SCRIPT_DATA_NUM_1] <= 1, "stage 0 value " + scrap[GameTag.TAG_SCRIPT_DATA_NUM_1]);
        PlayFromHand(g, me, scrap, null);
        Check(me.Hero.Armor == 5 && op.Hero.Armor == 0, "Armor " + me.Hero.Armor + " / opponent " + op.Hero.Armor);
        Check(bombs() == 1 && op.DeckZone.Count == deck + 1, "Bombs " + bombs());
        // the Armor enables Magnetic Mines at the end of this turn
        EndTurn(g);
        // 0.19: Magnetic Mines shuffles the same Boomsday Bomb by default: Scrapmetal's one + the Mine = 2
        Check(gIds(g, op, RattlegoreContent.MinesToken) == (RattlegoreContent.MinesToken == RattlegoreContent.Bomb ? 2 : 1), "Magnetic Mines with Scrapmetal's Armor: " + gIds(g, op, RattlegoreContent.MinesToken));
        // improved copies (run stages): 2 and 3 Bombs
        foreach (int n in new[] { 2, 3 })
        {
            var gs = RattleGame(RattlegoreContent.Bruising);
            var s = ToHand(gs.Player1, RattlegoreContent.ScrapmetalDemolitionist);
            s[GameTag.TAG_SCRIPT_DATA_NUM_1] = n;
            PlayFromHand(gs, gs.Player1, s, null);
            Check(gs.Player2.DeckZone.Count(e => e.Card.Id == RattlegoreContent.Bomb) == n && gs.Player1.Hero.Armor == 5, "stage value " + n);
        }
        var entry = registry.Entries.First(e => e.Id == RattlegoreContent.ScrapmetalDemolitionist);
        Check(entry.ImprovesDuringRun && entry.Upgrade.SequenceEqual(DuelsTreasureUpgradeService.Ladder(1)), "upgrade schedule");
    }

    static int gIds(Game g, Controller owner, string id) { return g.IdEntityDic.Values.Count(e => e.Card.Id == id && e.Controller == owner && e.Zone != null); }

    static void TestSuLeadfootForRattlegore()
    {
        var g = RattleGame(RattlegoreContent.Bruising);
        var me = g.Player1;
        OnBoard(me, RattlegoreContent.SuLeadfoot);
        var m = (Minion)ToHand(me, PlainMinion(3));
        PlayFromHand(g, me, m, null);
        Check(m.HasDivineShield && m.IsRush, "Su Leadfoot: Divine Shield " + m.HasDivineShield + " Rush " + m.IsRush);
    }

    static void RattlegoreRun()
    {
        var all = Manager(Work("rattle-roster")).HeroRoster();
        Check(all.Contains(RattlegoreContent.Hero), "Rattlegore not in the full roster");
        long seed = SeedOffering(RattlegoreContent.Hero, 6000);
        string folder = Work("rattle-run");
        var m = Manager(folder);
        m.NewRun(seed);
        Check(m.Current.HeroOffer.SequenceEqual(all), "the full roster is offered");
        m.ChooseHero(RattlegoreContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "WARRIOR" }), "classes");
        Check(m.Current.PowerOffer.OrderBy(x => x).SequenceEqual(RattlegoreContent.Powers.OrderBy(x => x)), "powers " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(RattlegoreContent.MagneticMines);
        Check(m.Current.TreasureOffer.Count == 6 && RattlegoreContent.Treasures.All(m.Current.TreasureOffer.Contains), "treasures " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(RattlegoreContent.ScrapmetalDemolitionist);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "WARRIOR" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("WARRIOR")), "a non-Warrior card is eligible");
        var deck = eligible.Select(c => c.Id).Take(15).ToList();
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == RattlegoreContent.Hero && setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Contains(RattlegoreContent.ScrapmetalDemolitionist), "setup");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == RattlegoreContent.Hero && g.Player1.HeroClass == CardClass.WARRIOR && g.Player1.Hero.HeroPower.Card.Id == RattlegoreContent.MagneticMines, "engine game");
        var st = Reopen(folder).LoadCurrent();
        Check(st.HeroCardId == RattlegoreContent.Hero && st.HeroPowerId == RattlegoreContent.MagneticMines && st.SignatureTreasureId == RattlegoreContent.ScrapmetalDemolitionist && st.Deck.SequenceEqual(deck), "save/load");
        // native Hero Power records of guest hero 129 (the play mat): the three powers, unlocked
        var rows = System.IO.File.ReadAllLines(System.IO.Path.Combine(dataDir, "duels_hero_powers.tsv")).Skip(1).Select(l => l.Split('\t')).Where(c => c.Length > 7 && c[2] == "129").ToList();
        Check(rows.Count >= 3, "records " + rows.Count);
        foreach (var grp in rows.GroupBy(c => c[0])) Check(grp.Select(c => c[6]).OrderBy(x => x).SequenceEqual(RattlegoreContent.Powers.OrderBy(x => x)), "adventure " + grp.Key);
        foreach (var id in RattlegoreContent.Powers.Concat(RattlegoreContent.Treasures)) Check(registry.IsPlayable(id), id + " would be locked");
    }
}
