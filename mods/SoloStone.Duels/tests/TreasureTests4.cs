using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.22: behaviour tests for FinalTreasures3 (recasts, Start of Game deck/board, Bubba, Dreamgrove Ring).</summary>
public static partial class DuelsTests
{
    static void RunTreasureContentTests4()
    {
        Run("treasure 0.22: Double Time", TDoubleTime, FinalTreasures3.DoubleTime);
        Run("treasure 0.22: Idols of Elune", TIdols, FinalTreasures3.IdolsOfElune);
        Run("treasure 0.22: Overpowered", TOverpowered, FinalTreasures3.Overpowered);
        Run("treasure 0.22: Chaos Theory", TChaosTheory, FinalTreasures3.ChaosTheory);
        Run("treasure 0.22: Legendary Loot", TLegendaryLoot, FinalTreasures3.LegendaryLoot);
        Run("treasure 0.22: Draconic Dream", TDraconicDream, FinalTreasures3.DraconicDream);
        Run("treasure 0.22: Imp-credible Trousers", TTrousers, FinalTreasures3.ImpCredibleTrousers);
        Run("treasure 0.22: Forgotten Depths", TForgottenDepths, FinalTreasures3.ForgottenDepths);
        Run("treasure 0.22: Mysterious Tome", TMysteriousTome, FinalTreasures3.MysteriousTome);
        Run("treasure 0.22: Location, Location, Location!", TLocation, FinalTreasures3.LocationPassive);
        Run("treasure 0.22: Bubba", TBubba, FinalTreasures3.Bubba);
        Run("treasure 0.22: Dreamgrove Ring", TDreamgrove, FinalTreasures3.DreamgroveRing);
        Run("treasure 0.22: Mantle of Ignition", TMantle, FinalTreasures3.MantleOfIgnition);
        Run("treasure 0.22: Edge of Dredge", TEdgeOfDredge, FinalTreasures3.EdgeOfDredge);
        Run("treasure 0.22: Dragonbone Ritual", TDragonbone, FinalTreasures3.DragonboneRitual);
    }

    static void TDoubleTime()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.DoubleTime);
        int hp = g.Player2.Hero.Health;
        Play(g, p, TreasureContent.PureCold, null);
        Check(g.Player2.Hero.Health == hp - 16, "pure cold twice: " + (hp - g.Player2.Hero.Health));
        hp = g.Player2.Hero.Health; Play(g, p, TreasureContent.PureCold, null);
        Check(g.Player2.Hero.Health == hp - 8, "second spell copied");
    }

    static void TIdols()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.IdolsOfElune);
        int armor = p.Hero.Armor;
        Play(g, p, TreasureContent.MageArmor, null);
        EndTurn(g);
        Check(p.Hero.Armor == armor + 20, "idols armor " + (p.Hero.Armor - armor));
    }

    static void TOverpowered()
    {
        var g = TG(); var p = g.Player1;
        Play(g, p, FinalTreasures3.Overpowered, null);
        int armor = p.Hero.Armor; Play(g, p, TreasureContent.MageArmor, null);
        Check(p.Hero.Armor == armor + 20, "replay " + (p.Hero.Armor - armor));
        EndTurn(g); EndTurn(g);
        armor = p.Hero.Armor; Play(g, p, TreasureContent.MageArmor, null);
        Check(p.Hero.Armor == armor + 10, "lasted past the turn");
    }

    static void TChaosTheory()
    {
        var g = TG(); var p = g.Player1; var o = g.Player2; Clear(p); Clear(o);
        ToHand(p, TreasureContent.MageArmor); ToHand(o, TreasureContent.MageArmor); ToHand(o, filler);
        int a = p.Hero.Armor, b = o.Hero.Armor;
        Play(g, p, FinalTreasures3.ChaosTheory, null);
        Check(p.Hero.Armor == a + 10 && o.Hero.Armor == b + 10 && p.HandZone.Count == 0 && o.HandZone.Count == 1, "chaos theory");
    }

    static void TLegendaryLoot()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.LegendaryLoot); Clear(p);
        while (p.DeckZone.Count > 0) p.DeckZone.Remove(p.DeckZone[0]);
        Pass(g); AnswerAll(g);
        var w = p.HandZone.FirstOrDefault(x => x.Card.Type == CardType.WEAPON);
        Check(w != null && w.Card.Rarity == Rarity.LEGENDARY && w.Cost == Math.Max(0, w.Card.Cost - 3), "loot " + (w == null ? "none" : w.Card.Id + " " + w.Cost));
        int n = p.HandZone.Count; Pass(g); AnswerAll(g);
        Check(p.HandZone.Count(x => x.Card.Type == CardType.WEAPON) == 1, "discovered again on a later turn");
    }

    static void TDraconicDream()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.DraconicDream);
        PlayMinion(g, p, MinionOf(c => c.Races.Contains("DRAGON") && c.Cost <= 6 && !c.Keywords.Contains("BATTLECRY")));
        var portal = p.DeckZone.FirstOrDefault(x => x.Card.Id == FinalTreasures3.DreamPortal);
        Check(portal != null, "no portal");
        int board = p.BoardZone.Count;
        Generic.Draw(p, portal);
        Check(p.BoardZone.Count == board + 1 && p.BoardZone.Last().Card.IsRace(Race.DRAGON), "portal did not summon a Dragon");
    }

    static void TTrousers()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.ImpCredibleTrousers);
        CastSpellOfSchool(g, p, "FEL");
        Check(p.DeckZone.Count(x => x.Card.Id == FinalTreasures3.FelRift) == 2, "rifts " + p.DeckZone.Count(x => x.Card.Id == FinalTreasures3.FelRift));
        var rift = p.DeckZone.First(x => x.Card.Id == FinalTreasures3.FelRift);
        Generic.Draw(p, rift);
        Check(p.BoardZone.Any(m => m.Card.Id == FinalTreasures3.DreadImp), "rift summoned no Dread Imp");
    }

    static void TForgottenDepths()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.ForgottenDepths);
        var bottom = p.DeckZone.Take(2).ToList();
        Check(bottom.Count == 2 && bottom.All(x => (x.Card.Text ?? "").Contains("Colossal +") && x.Cost == Math.Max(0, x.Card.Cost - 3)), "depths: " + string.Join(",", bottom.Select(x => x.Card.Id + "/" + x.Cost).ToArray()));
    }

    static void TMysteriousTome()
    {
        var deck = Enumerable.Repeat(filler, 20).ToList();
        var config = new SabberStoneCore.Config.GameConfig { Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1Deck = MatchConfigurator.Cards(deck), Player2Deck = MatchConfigurator.Cards(deck), FormatType = FormatType.FT_WILD, History = false, Logging = false };
        var g = new Game(config); g.StartGame();
        ApplyPassive(g, FinalTreasures3.MysteriousTome);
        Check(g.Player1.SecretZone.Count == 2 && g.Player1.SecretZone.Select(x => x.Card.Id).Distinct().Count() == 2, "secrets " + g.Player1.SecretZone.Count);
    }

    static void TLocation()
    {
        var deck = Enumerable.Repeat(filler, 20).ToList();
        var config = new SabberStoneCore.Config.GameConfig { Player1HeroClass = CardClass.WARLOCK, Player2HeroClass = CardClass.WARRIOR, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            Player1Deck = MatchConfigurator.Cards(deck), Player2Deck = MatchConfigurator.Cards(deck), FormatType = FormatType.FT_WILD, History = false, Logging = false };
        var g = new Game(config); g.StartGame();
        ApplyPassive(g, FinalTreasures3.LocationPassive);
        var loc = g.Player1.BoardZone.Cast<IPlayable>().Concat(g.IdEntityDic.Values.Where(e => e.Controller == g.Player1 && e.Zone != null && e.Zone.Type == Zone.PLAY))
            .FirstOrDefault(e => e.Card.Type == CardType.LOCATION);
        Check(loc != null && loc.Card.Class == CardClass.WARLOCK, "no Warlock location in play");
    }

    static void TBubba()
    {
        var g = TG(); var p = g.Player1; var e = Board(g.Player2, Vanilla(6)); int hp = e.Health;
        Mana(p, 10); var card = ToHand(p, FinalTreasures3.Bubba);
        Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == card && o.Target == e));
        int hounds = p.BoardZone.Count(m => m.Card.Id == FinalTreasures3.Bloodhound);
        Check(e.IsDead || e.Zone != g.Player2.BoardZone || e.Damage == 6, "six attacks: damage " + e.Damage + " health " + hp);
        var small = Board(g.Player2, Vanilla(2)); Clear(p);
        while (p.BoardZone.Count > 0) p.BoardZone.Remove(p.BoardZone[0]);
        var c2 = ToHand(p, FinalTreasures3.Bubba); Mana(p, 10);
        Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == c2 && o.Target == small));
        Check(small.IsDead || small.Zone != g.Player2.BoardZone, "small target survived");
        Check(hounds <= 6 && p.BoardZone.Count <= 7, "board");
    }

    static void TDreamgrove()
    {
        var g = TG(); var p = g.Player1;
        Play(g, p, FinalTreasures3.DreamgroveRing, null); AnswerAll(g);
        var groups = p.BoardZone.GroupBy(m => m.Card.Id).ToList();
        Check(p.BoardZone.Count == 5 && groups.Count == 1 && groups[0].First().Card.Rarity == Rarity.LEGENDARY, "dreamgrove board " + string.Join(",", p.BoardZone.Select(m => m.Card.Id).ToArray()));
    }

    static void TMantle()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.MantleOfIgnition);
        var a = Board(p, filler); var mid = Board(p, filler); var b = Board(p, filler);
        Play(g, p, FinalTreasures.MutatingInjection, mid);
        Check(mid.AttackDamage == mid.Card.ATK + 4 && a.AttackDamage == a.Card.ATK + 4 && b.AttackDamage == b.Card.ATK + 4, "mantle " + a.AttackDamage + "/" + mid.AttackDamage + "/" + b.AttackDamage);
        var c = Board(p, filler);
        Play(g, p, FinalTreasures.MutatingInjection, c);   // c's only neighbour is b
        Check(b.AttackDamage == b.Card.ATK + 8 && a.AttackDamage == a.Card.ATK + 4, "second cast neighbours");
    }

    static void TEdgeOfDredge()
    {
        // The only Dredge card this engine scripts is The Leviathan (TSC_030, "After this attacks, Dredge"); its attack runs the engine's own Dredge step.
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.EdgeOfDredge); Clear(p);
        var lev = Board(p, "TSC_030");
        Func<int> dredge = () =>
        {
            int hand = p.HandZone.Count;
            var e = Board(g.Player2, Vanilla(6));
            lev.IsExhausted = false; lev.NumAttacksThisTurn = 0;
            var atk = p.Options().OfType<MinionAttackTask>().FirstOrDefault(o => o.Source == lev && o.Target == e);
            Check(atk != null, "Leviathan cannot attack");
            Process(g, atk);
            AnswerAll(g);
            return p.HandZone.Count - hand;
        };
        int first = dredge();
        Check(first == 1, "first Dredge drew " + first);
        int second = dredge();
        Check(second == 0, "second Dredge in the same turn drew " + second);
    }

    static void TDragonbone()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures3.DragonboneRitual);
        string dragon = MinionOf(c => c.Races.Contains("DRAGON") && c.Cost <= 6 && !c.Keywords.Contains("BATTLECRY") && !c.Keywords.Contains("DEATHRATTLE") && !(c.Text ?? "").Contains("targeted"));
        var d = (Minion)PlayMinion(g, p, dragon);
        d.Destroy(); g.DeathProcessingAndAuraUpdate();   // a normal death (some Dragons cannot be targeted by spells)
        var back = p.BoardZone.FirstOrDefault(m => m.Card.Id == dragon);
        Check(back != null && back != d && back.IsDormant && back.AttackDamage == back.Card.ATK + 1, "revived " + (back == null ? "none" : "dormant " + back.IsDormant + " atk " + back.AttackDamage));
        Pass(g); Pass(g);
        Check(!back.IsDormant, "still dormant after two turns");
    }
}
