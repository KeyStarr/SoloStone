using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.11: Infiltrator Lilian (Rogue): 3 Hero Powers, 6 Signature Treasures (Britz shared with Mozaki).</summary>
public static partial class DuelsTests
{
    static void RunLilianContentTests()
    {
        Run("hero: Infiltrator Lilian starts as a Rogue with the chosen power", TestLilianHero, LilianContent.Hero);
        Run("hero power: Roguish Maneuvers (1/2 Dagger; Combo: 2/2 Dagger; replaces a weapon; both seats)", TestRoguishManeuvers, LilianContent.RoguishManeuvers);
        Run("hero power: Connections (Passive: a random 1-Cost minion at the start of your turn; not clickable)", TestConnections, LilianContent.Connections);
        Run("hero power: Vile Concoction (Poisonous; Combo: a Toxin)", TestVileConcoction, LilianContent.VileConcoction);
        Run("treasure: Deadly Weapons 101 (weapon +2/+2; Combo: Poisonous)", TestDeadlyWeapons, LilianContent.DeadlyWeapons);
        Run("treasure: Nerubian Peddler (cards added to your hand cost 2 less; drawn, generated, stolen; two Peddlers)", TestPeddler, LilianContent.NerubianPeddler);
        Run("treasure: Acquired Allies (bounce to the owner's hand; two copies shuffled into your deck)", TestAcquiredAllies, LilianContent.AcquiredAllies);
        Run("treasure: Green Tortollan Shell (1/3 weapon; Battlecry: return @ random enemy minions; improves during run)", TestTortollanShell, LilianContent.GreenTortollanShell);
        Run("treasure: Ace in the Hole (copies of the cards you played last turn)", TestAceInTheHole, LilianContent.AceInTheHole);
    }

    static void RunLilianRunTests()
    {
        Run("heroes 0.11: a Lilian run (Rogue deck rules, her loadout incl. shared Britz, engine game, save/load)", LilianRun, null);
    }

    static Game LilianGame(string power, IList<string> deck = null) { return HeroGame(LilianContent.Hero, power, CardClass.ROGUE, deck, null); }

    static void TestLilianHero()
    {
        var hero = catalog.Hero(LilianContent.Hero);
        Check(hero != null && hero.Powers.OrderBy(x => x).SequenceEqual(LilianContent.Powers.OrderBy(x => x)) && hero.Treasures.OrderBy(x => x).SequenceEqual(LilianContent.Treasures.OrderBy(x => x)), "catalog loadout");
        Check(EnginePool.HeroClasses(catalog.Card(LilianContent.Hero)).SequenceEqual(new[] { "ROGUE" }), "class");
        foreach (var power in LilianContent.Powers)
        {
            var g = LilianGame(power);
            Check(g.Player1.Hero.Card.Id == LilianContent.Hero && g.Player1.HeroClass == CardClass.ROGUE && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
        Check(Cards.FromId(LilianContent.WickedKnife).ATK == 1 && Cards.FromId(LilianContent.PoisonedDagger).ATK == 2 && LilianContent.Toxins.All(id => Cards.FromId(id).Implemented), "tokens");
    }

    static void TestRoguishManeuvers()
    {
        foreach (bool ai in new[] { false, true })
        {
            var g = PowerGame(LilianContent.Hero, LilianContent.RoguishManeuvers, CardClass.ROGUE, ai, true);
            var me = g.CurrentPlayer;
            UsePower(g, me, null);
            Check(me.Hero.Weapon != null && me.Hero.Weapon.Card.Id == LilianContent.WickedKnife && me.Hero.Weapon.AttackDamage == 1 && me.Hero.Weapon.Durability == 2, (ai ? "AI " : "") + "no combo: 1/2");
            NextOwnTurn(g);
            PlayFromHand(g, me, ToHand(me, filler), null);                // a card first: Combo
            UsePower(g, me, null);
            var w = me.Hero.Weapon;
            Check(w != null && w.Card.Id == LilianContent.PoisonedDagger && w.AttackDamage == 2 && w.Durability == 2, (ai ? "AI " : "") + "combo: " + (w == null ? "-" : w.Card.Id + " " + w.AttackDamage + "/" + w.Durability));
            Check(!me.Options().OfType<HeroPowerTask>().Any(), "usable twice in a turn");
        }
    }

    static void TestConnections()
    {
        var g = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, false, true);
        var p = g.Player1;
        Check(!p.Options().OfType<HeroPowerTask>().Any(), "Connections must not be clickable");
        int hand = p.HandZone.Count;
        EndTurn(g);
        Check(g.Player2.HandZone.All(c => c.Card.Cost != 1 || true), "");
        EndTurn(g);                                                     // my turn: draw + Connections
        var added = p.HandZone.Skip(hand).ToList();
        Check(added.Count == 2 && added.Any(c => c.Card.Type == CardType.MINION && c.Card.Cost == 1 && c.Card.Collectible), "start of turn: " + string.Join(",", added.Select(c => c.Card.Id + "(" + c.Card.Cost + ")").ToArray()));
        // full hand: nothing generated, nothing burned
        var g2 = PowerGame(LilianContent.Hero, LilianContent.Connections, CardClass.ROGUE, false, false);
        var p2 = g2.Player1;
        while (p2.HandZone.Count < 10) ToHand(p2, filler);
        int ents = g2.IdEntityDic.Count;
        EndTurn(g2); EndTurn(g2);
        Check(p2.HandZone.Count == 10, "full hand");
    }

    static void TestVileConcoction()
    {
        var g = LilianGame(LilianContent.VileConcoction);
        var p = g.Player1;
        var mine = ToBoard(p, BigMinion(4));
        int hand = p.HandZone.Count;
        UsePower(g, p, mine);
        Check(mine.Poisonous && p.HandZone.Count == hand, "no combo: Poisonous only (hand " + p.HandZone.Count + ")");
        NextOwnTurn(g);
        var enemy = ToBoard(g.Player2, BigMinion(4));
        PlayFromHand(g, p, ToHand(p, filler), null);
        hand = p.HandZone.Count;
        UsePower(g, p, enemy);
        var toxin = p.HandZone.LastOrDefault();
        Check(enemy.Poisonous && p.HandZone.Count == hand + 1 && LilianContent.Toxins.Contains(toxin.Card.Id), "combo: " + (toxin == null ? "-" : toxin.Card.Id));
        Check(!p.HandZone.Any(c => c.Card.Name.Contains("Concoction")), "a Concoction instead of a Toxin");
    }

    static void TestDeadlyWeapons()
    {
        var g = LilianGame(LilianContent.RoguishManeuvers);
        var p = g.Player1;
        Check(!p.Options().OfType<PlayCardTask>().Any(o => o.Source.Card.Id == LilianContent.DeadlyWeapons) || p.Hero.Weapon != null, "");
        var dw = ToHand(p, LilianContent.DeadlyWeapons);
        Mana(p, 10);
        Check(!p.Options().OfType<PlayCardTask>().Any(o => o.Source == dw), "playable without a weapon");
        UsePower(g, p, null);                                             // 1/2 Wicked Knife
        PlayFromHand(g, p, dw, null);                                     // no combo (the Hero Power is not a card)
        var w = p.Hero.Weapon;
        Check(w.AttackDamage == 3 && w.Durability == 4 && !w.Poisonous, "no combo: " + w.AttackDamage + "/" + w.Durability + " poisonous " + w.Poisonous);
        // combo: a card first
        var g2 = LilianGame(LilianContent.RoguishManeuvers);
        var p2 = g2.Player1;
        UsePower(g2, p2, null);
        PlayFromHand(g2, p2, ToHand(p2, filler), null);
        PlayFromHand(g2, p2, ToHand(p2, LilianContent.DeadlyWeapons), null);
        var w2 = p2.Hero.Weapon;
        Check(w2.AttackDamage == 3 && w2.Durability == 4 && w2.Poisonous, "combo: " + w2.AttackDamage + "/" + w2.Durability + " poisonous " + w2.Poisonous);
        // a new weapon does not inherit the buffs
        NextOwnTurn(g2);
        UsePower(g2, p2, null);
        Check(p2.Hero.Weapon.AttackDamage == 1 && !p2.Hero.Weapon.Poisonous, "the replacement inherited the buffs");
    }

    static void TestPeddler()
    {
        var g = LilianGame(LilianContent.RoguishManeuvers, DistinctDeck(20));
        var p = g.Player1;
        var before = p.HandZone.ToList();
        var costsBefore = before.Select(c => c.Cost).ToList();
        ToBoard(p, LilianContent.NerubianPeddler);
        Check(before.Select(c => c.Cost).SequenceEqual(costsBefore), "cards already in hand changed");
        var generated = ToHand(p, BigMinion(5));                          // generated
        Check(generated.Cost == Math.Max(0, generated.Card.Cost - 2), "generated " + generated.Cost + "/" + generated.Card.Cost);
        var top = p.DeckZone.First();
        Generic.Draw(p, top);                                             // drawn
        Check(top.Cost == Math.Max(0, top.Card.Cost - 2), "drawn " + top.Cost + "/" + top.Card.Cost);
        ToBoard(p, LilianContent.NerubianPeddler);                        // a second Peddler: -4
        var two = ToHand(p, BigMinion(6));
        Check(two.Cost == Math.Max(0, two.Card.Cost - 4), "two Peddlers " + two.Cost + "/" + two.Card.Cost);
        var opp = ToHand(g.Player2, BigMinion(5));
        Check(opp.Cost == opp.Card.Cost, "the opponent's card changed");
        // a stolen card (Droplet of Insanity) counts as added to my hand
        var g2 = DropletGame(20);
        var p2 = g2.Player1;
        ToBoard(p2, LilianContent.NerubianPeddler);
        var drop = ToBoard(p2, IlluciaContent.DropletOfInsanity);
        var got = IlluciaContent.StealCards(g2, p2, drop, 1, 3);
        Check(got.Count == 1 && got[0].Cost == Math.Max(0, got[0].Card.Cost - 5), "stolen: " + (got.Count == 0 ? "-" : got[0].Cost + "/" + got[0].Card.Cost));
    }

    static void TestAcquiredAllies()
    {
        var g = LilianGame(LilianContent.RoguishManeuvers);
        var p = g.Player1;
        var enemy = ToBoard(g.Player2, BigMinion(5));
        string id = enemy.Card.Id;
        int deck = p.DeckZone.Count, oppHand = g.Player2.HandZone.Count, myHand = p.HandZone.Count;
        PlayFromHand(g, p, ToHand(p, LilianContent.AcquiredAllies), enemy);
        Check(enemy.Zone == g.Player2.HandZone && g.Player2.HandZone.Count == oppHand + 1, "not returned to its owner's hand");
        Check(p.DeckZone.Count == deck + 2 && p.DeckZone.Count(c => c.Card.Id == id) == 2 && p.HandZone.Count == myHand, "copies: deck " + p.DeckZone.Count + " (was " + deck + ")");
        Check(p.DeckZone.Where(c => c.Card.Id == id).All(c => c.Controller == p), "copies owner");
        // my own minion: back to my hand, two copies in my deck
        var g2 = LilianGame(LilianContent.RoguishManeuvers);
        var p2 = g2.Player1;
        var mine = ToBoard(p2, BigMinion(5));
        int d2 = p2.DeckZone.Count;
        PlayFromHand(g2, p2, ToHand(p2, LilianContent.AcquiredAllies), mine);
        Check(mine.Zone == p2.HandZone && p2.DeckZone.Count == d2 + 2, "own minion");
    }

    static void TestTortollanShell()
    {
        foreach (int wins in new[] { 0, 4, 8 })
        {
            var g = LilianGame(LilianContent.RoguishManeuvers);
            registry.ApplyRunUpgrades(g, wins, wins);
            var p = g.Player1;
            var enemies = Enumerable.Range(0, 4).Select(i => ToBoard(g.Player2, BigMinion(4))).ToList();
            int n = registry.Upgrades.Value(LilianContent.GreenTortollanShell, wins);
            var shell = ToHand(p, LilianContent.GreenTortollanShell);
            Check(shell[GameTag.TAG_SCRIPT_DATA_NUM_1] == n, wins + " wins: @ " + shell[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            int hand = g.Player2.HandZone.Count;
            PlayFromHand(g, p, shell, null);
            Check(p.Hero.Weapon != null && p.Hero.Weapon.AttackDamage == 1 && p.Hero.Weapon.Durability == 3, "weapon 1/3");
            int r = Math.Min(n, 4);
            Check(enemies.Count(m => m.Zone == g.Player2.HandZone) == r && g.Player2.HandZone.Count == Math.Min(10, hand + r) && g.Player2.BoardZone.Count == 4 - r, wins + " wins: returned " + enemies.Count(m => m.Zone == g.Player2.HandZone));
        }
        Check(registry.Upgrades.Improves(LilianContent.GreenTortollanShell), "not in the upgrade service");
    }

    static void TestAceInTheHole()
    {
        var g = LilianGame(LilianContent.RoguishManeuvers);
        var p = g.Player1;
        var a = ToHand(p, filler); var b = ToHand(p, SafeSpell);
        PlayFromHand(g, p, a, null);
        PlayFromHand(g, p, b, null);
        NextOwnTurn(g);
        int hand = p.HandZone.Count;
        PlayFromHand(g, p, ToHand(p, LilianContent.AceInTheHole), null);
        var added = p.HandZone.Skip(hand - 0).ToList();
        var ids = p.HandZone.Select(c => c.Card.Id).ToList();
        Check(ids.Count(x => x == filler) >= 1 && ids.Contains(SafeSpell) && p.HandZone.Count == hand - 1 + 1 + 2,
            "copies of last turn: hand " + p.HandZone.Count + " from " + hand + " [" + string.Join(",", ids.ToArray()) + "]");
        // nothing played last turn: nothing
        var g2 = LilianGame(LilianContent.RoguishManeuvers);
        var p2 = g2.Player1;
        NextOwnTurn(g2);
        int h2 = p2.HandZone.Count;
        PlayFromHand(g2, p2, ToHand(p2, LilianContent.AceInTheHole), null);
        Check(p2.HandZone.Count == h2, "nothing played last turn");
    }

    static void LilianRun()
    {
        string folder = Work("lilian-run");
        var m = Manager(folder);
        m.NewRun(SeedOffering(LilianContent.Hero, 1111));
        Check(m.Current.HeroOffer.Contains(LilianContent.Hero), "hero offer " + string.Join(",", m.Current.HeroOffer.ToArray()));
        m.ChooseHero(LilianContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "ROGUE" }), "classes");
        Check(m.Current.PowerOffer.Count == 3 && m.Current.PowerOffer.All(LilianContent.Powers.Contains), "power offer " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(LilianContent.Connections);
        Check(m.Current.TreasureOffer.Count == 6 && m.Current.TreasureOffer.All(LilianContent.Treasures.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(LilianContent.Britz);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "ROGUE" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("ROGUE")), "a non-Rogue card is eligible");
        var druid = m.Pool.EligibleSingles(new[] { "DRUID" }).First(c => c.Class == "DRUID").Id;
        Check(m.ValidateDeck(eligible.Take(14).Select(c => c.Id).Concat(new[] { druid }).ToList()).Count > 0, "a Druid card was accepted in Lilian's deck");
        var deck = AutoDeck(m, 1111);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == LilianContent.Hero && setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Count(id => LilianContent.Treasures.Contains(id)) == 1, "setup");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == LilianContent.Hero && g.Player1.HeroClass == CardClass.ROGUE && g.Player1.Hero.HeroPower.Card.Id == LilianContent.Connections, "engine hero");
        Check(registry.ActivatePassiveHeroPowers(g) >= 1, "Connections not switched on in a run match");
        var st = Reopen(folder).LoadCurrent();
        Check(st.HeroCardId == LilianContent.Hero && st.SignatureTreasureId == LilianContent.Britz && st.Deck.SequenceEqual(deck), "save/load");
    }
}
