using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.28: the 24 custom active treasures - one real gameplay test each (played from hand through the engine's own play
/// and choice flow), plus registry / eligibility / save checks.</summary>
public static partial class DuelsTests
{
    static readonly StringBuilder activeReport = new StringBuilder();

    static void RunActiveTreasureTests()
    {
        Run("custom actives 0.28: registry - 24 actives on free host spells, pools 12/6/6, names/texts verbatim, costs", ActiveRegistry, null);
        foreach (var def in CustomActiveTreasures.Defs.Where(d => d.Implemented && d.Host != null))
        {
            Action test; if (!ActiveTests.TryGetValue(def.Design, out test)) continue;
            Run("custom active 0.28: " + def.Name + " (" + def.Design + ", host " + def.Host + ")", Traced(test), def.Host);
        }
        foreach (var def in CustomActiveTreasures.Defs.Where(d => d.Implemented && d.Host != null))
        {
            Action test; if (!ActiveTests.TryGetValue(def.Design, out test)) continue;
            Run("custom active 0.28: " + def.Name + " with Power History on (as in the client)", () => { HistoryGames = true; try { test(); } finally { HistoryGames = false; } }, null);
        }
        Run("custom actives 0.28: AI control - a plain Disguised minion in the AI's hand (no treasure)", DisguisedAiControl, null);
        Run("custom actives 0.28: AI - the virtual opponent's brain plays a turn holding each active (no freeze, no refused or invalid action)", ActiveAi, null);
        Run("custom actives 0.28: eligibility - dependent ones blocked without activators, self-sufficient ones offered", ActiveEligibility, null);
        Run("custom actives 0.28: a run with every custom active survives a save round trip", ActiveSave, null);
        try { File.WriteAllText(Path.Combine(Path.Combine(Path.GetDirectoryName(dataDir), "docs"), "active-treasures-test-report.md"), "# Custom active treasures (0.28) - headless test report\n\n" + activeReport.ToString().Replace("\r\n", "\n")); }
        catch (Exception e) { Console.WriteLine("  active report: " + e.Message); }
    }

    static string AHost(string design) { var d = CustomActiveTreasures.ByDesign(design); Check(d != null && d.Host != null, design + " has no host"); return d.Host; }

    /// <summary>A test game with the treasure in hand and 10 mana.</summary>
    static IPlayable AGame(string design, out Game g)
    {
        g = TG(); var p = g.Player1; Mana(p, 10);
        return ToHand(p, AHost(design));
    }

    /// <summary>Plays the hand card (on 'target', with Choose One 'choose') and answers every choice with its first option.</summary>
    static void APlay(Game g, IPlayable card, IPlayable target = null, int choose = -1)
    {
        var p = card.Controller; Mana(p, 10);
        var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && (target == null ? o.Target == null : o.Target == target)
            && (choose < 0 || o.ChooseOne == choose));
        Check(option != null, "no play option for " + card.Card.Id + (target == null ? "" : " on " + target.Card.Id) + (choose < 0 ? "" : " choose " + choose));
        Check(g.Process(option), "engine refused " + card.Card.Id);
        for (int i = 0; i < 10; i++) { if (!g.GetPendingDecisions().Any(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options)) break; AnswerAll(g); }
    }

    static string FindId(Func<PoolCard, bool> f, string what)
    {
        var c = pool.All.Where(x => x.Implemented && x.Collectible && f(x)).OrderBy(x => (x.Text ?? "").Length).ThenBy(x => x.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(c != null, "no " + what + " in the pool");
        return c.Id;
    }

    static IPlayable ToDeck(Controller p, string id) { return Create(p, id, p.DeckZone); }

    static Action Traced(Action a) { return () => { try { a(); } catch (Exception e) { Console.WriteLine("  TRACE " + e.GetBaseException()); throw; } }; }

    static readonly Dictionary<string, Action> ActiveTests = new Dictionary<string, Action>
    {
        { "TLV-DUELS-ACTIVE-V2-01", () => {   // Nightmare Seedbank
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-01", out g); var p = g.Player1;
            var minion = FindId(c => c.Type == "MINION" && c.Cost >= 2 && c.Cost <= 6, "minion");
            foreach (var x in p.DeckZone.ToList()) p.DeckZone.Remove(x);
            ToDeck(p, minion); int deck = p.DeckZone.Count;
            APlay(g, t);
            var copy = p.HandZone.FirstOrDefault(x => x.Card.Id == minion);
            Check(copy != null, "no copy of the deck minion in hand");
            Check(DarkGifts.Has(copy), "the copy has no Dark Gift");
            Check(copy.Cost == Math.Max(0, Cards.FromId(minion).Cost - 1) || copy.Cost < Cards.FromId(minion).Cost, "copy cost " + copy.Cost + " (card " + Cards.FromId(minion).Cost + ")");
            Check(p.DeckZone.Count == deck, "the deck card was taken (copy only)"); } },
        { "TLV-DUELS-ACTIVE-V2-02", () => {   // Worldtree's Double Blessing
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-02", out g); var p = g.Player1;
            Check(ImbueRules.Blessing(p.HeroClass) != null, "test hero class has no Imbue blessing: " + p.HeroClass);
            int before = ImbueRules.Count(p);
            APlay(g, t);
            Check(ImbueRules.Count(p) == before + 2, "Imbue " + before + " -> " + ImbueRules.Count(p) + " (expected +2)"); } },
        { "TLV-DUELS-ACTIVE-V2-03", () => {   // Nightmare Harvest
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-03", out g); var p = g.Player1;
            var weak = FindId(c => c.Type == "MINION" && c.Cost <= 3 && c.Text == "", "vanilla minion");
            var a = ToBoard(g.Player2, weak); var b = ToBoard(g.Player2, weak);
            Check(a.Health <= 4 && b.Health <= 4, "test setup: minions survive 4 damage");
            var beforeIds = new HashSet<int>(p.HandZone.Select(x => x.Id));
            APlay(g, t);
            Check(a.IsDead || a.Zone != g.Player2.BoardZone, "first minion alive"); Check(b.IsDead || b.Zone != g.Player2.BoardZone, "second minion alive");
            var got = p.HandZone.Where(x => !beforeIds.Contains(x.Id) && x is Minion).ToList();
            Check(got.Count == 2, "Discovered " + got.Count + " minions for 2 kills");
            Check(got.All(DarkGifts.Has), "a Discovered minion has no Dark Gift");
            Check(got.All(x => x.Cost <= Math.Max(0, x.Card.Cost - 2)), "a pick does not cost (2) less"); } },
        { "TLV-DUELS-ACTIVE-V2-04", () => {   // Eclipse of the Dream (both branches)
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-04", out g); var p = g.Player1;
            APlay(g, t, null, 1);
            Check(p.Hero.HeroPower.Cost == 0, "Hero Power cost " + p.Hero.HeroPower.Cost + " after World Tree's Might");
            Mana(p, 10);
            for (int i = 0; i < 2; i++)
            {
                var hp = p.Options().OfType<HeroPowerTask>().FirstOrDefault();
                Check(hp != null, "Hero Power use " + (i + 1) + " not available");
                Check(g.Process(hp), "Hero Power use " + (i + 1) + " refused"); AnswerAll(g);
            }
            Check(!p.Options().OfType<HeroPowerTask>().Any(), "a third Hero Power use was allowed");
            Game g2; var t2 = AGame("TLV-DUELS-ACTIVE-V2-04", out g2); var p2 = g2.Player1;
            APlay(g2, t2, null, 2);
            var before = new HashSet<int>(p2.HandZone.Select(x => x.Id));
            PlayAny(g2, p2, Discovering(Cards_(c => c.Mechanics.Contains("discover_minion") && c.Type == "SPELL" && (c.Text ?? "").IndexOf("Dark Gift", StringComparison.Ordinal) < 0)));
            var m = p2.HandZone.FirstOrDefault(x => !before.Contains(x.Id) && x is Minion);
            Check(m != null && DarkGifts.Has(m) && m.Cost <= Math.Max(0, m.Card.Cost - 2), "Nightmare's Bounty: first Discovered minion " + (m == null ? "none" : m.Card.Id + " cost " + m.Cost + " gift " + DarkGifts.Has(m))); } },
        { "TLV-DUELS-ACTIVE-V2-05", () => {   // Trail of Six Maps
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-05", out g); var p = g.Player1;
            APlay(g, t);
            var map = p.HandZone.FirstOrDefault(x => CustomActiveTreasures.Maps().Contains(x.Card.Id));
            Check(map != null, "no Map card Discovered");
            Check(map[CustomActiveTreasures.TrailMap] == g.Turn, "the Map is not tagged for this turn");
            var before = new HashSet<int>(p.HandZone.Select(x => x.Id));
            Mana(p, 10);
            var opt = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == map);
            Check(opt != null && g.Process(opt), "the Map cannot be played");
            for (int i = 0; i < 6; i++) AnswerAll(g);
            var picks = p.HandZone.Where(x => !before.Contains(x.Id)).ToList();
            Check(picks.Count >= 1, "the Map Discovered nothing");
            Check(picks.Count(x => x.Cost <= Math.Max(0, x.Card.Cost - 2)) >= 1, "the Map's first Discover does not cost (2) less: " + string.Join(",", picks.Select(x => x.Card.Id + " " + x.Cost + "/" + x.Card.Cost).ToArray())); } },
        { "TLV-DUELS-ACTIVE-V2-06", () => {   // Kindred Catalyst
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-06", out g); var p = g.Player1;
            var kin = FindId(c => c.Mechanics.Contains("kindred"), "Kindred card");
            var deckCard = ToDeck(p, kin);
            APlay(g, t);
            Check(deckCard.Zone == p.HandZone, "the Kindred card was not drawn from the deck");
            Check(deckCard.Cost == Math.Max(0, deckCard.Card.Cost - 2), "cost " + deckCard.Cost + " (card " + deckCard.Card.Cost + ")");
            Check(KindredRules.Match(deckCard), "its Kindred is not guaranteed");
            var other = ToHand(p, kin);
            Check(!KindredRules.Match(other) || KindredRules.Match(ToHand(TG().Player1, kin)), "another copy got a forced Kindred too"); } },
        { "TLV-DUELS-ACTIVE-V2-07", () => {   // Elise's Field Workshop
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-07", out g); var p = g.Player1;
            int hand = p.HandZone.Count;
            APlay(g, t);
            var loc = p.HandZone.FirstOrDefault(x => x.Card.Type == CardType.LOCATION);
            Check(loc != null, "no crafted Location in hand");
            Check(loc.Cost == Math.Max(0, loc.Card.Cost - 2), "Location cost " + loc.Cost + " (crafted " + loc.Card.Cost + ")"); } },
        { "TLV-DUELS-ACTIVE-V2-08", () => {   // Hidden City Awakened
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-08", out g); var p = g.Player1;
            APlay(g, t);
            var loc = p.BoardZone.GetLocations().FirstOrDefault();
            Check(loc != null, "no Location summoned");
            Check(loc[GameTag.HEALTH] == loc.Card.Health * 2, "Durability " + loc[GameTag.HEALTH] + " (card " + loc.Card.Health + ")");
            EndTurn(g); EndTurn(g); Mana(p, 10);
            int hand = p.HandZone.Count;
            var use = p.Options().FirstOrDefault(o => o is ActivateLocationTask && ((ActivateLocationTask)o).Source == loc);
            Check(use != null, "the Location cannot be used");
            Check(g.Process(use), "Location use refused");
            for (int i = 0; i < 6; i++) AnswerAll(g);
            var got = p.HandZone.Skip(hand).ToList();
            Check(got.Any(x => x.Cost <= Math.Max(0, x.Card.Cost - 3)), "no Discovered card costing (3) less after using the Location: " + string.Join(",", got.Select(x => x.Card.Id + " " + x.Cost + "/" + x.Card.Cost).ToArray())); } },
        { "TLV-DUELS-ACTIVE-V2-09", () => {   // Chromie's Rewind Lens
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-09", out g); var p = g.Player1;
            var rnd = ToHand(p, FindId(c => c.Mechanics.Contains("random") && c.Type == "SPELL" && !c.Mechanics.Contains("rewind"), "random-effect spell"));
            ToDeck(p, filler);
            int hand = p.HandZone.Count;
            APlay(g, t);
            Check(((Entity)rnd).GetNativeGameTag(GameTag.REWIND) == 1, "the chosen card did not gain Rewind");
            Check(p.HandZone.Count == hand, "no card drawn (hand " + hand + " -> " + p.HandZone.Count + ", the treasure left it)"); } },
        { "TLV-DUELS-ACTIVE-V2-10", () => {   // Borrowed Tomorrow
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-10", out g); var p = g.Player1;
            var big = FindId(c => c.Type == "MINION" && c.Cost >= 5, "5+ cost minion");
            foreach (var x in p.DeckZone.ToList()) p.DeckZone.Remove(x);
            ToDeck(p, big);
            APlay(g, t);
            var copy = p.HandZone.FirstOrDefault(x => x.Card.Id == big);
            Check(copy != null && copy.Cost == 0, "copy " + (copy == null ? "missing" : "cost " + copy.Cost));
            Check(p.OverloadOwed == 3, "Overload owed " + p.OverloadOwed);
            EndTurn(g); EndTurn(g);
            Check(copy.Zone != p.HandZone || copy.Cost == copy.Card.Cost, "the (0) did not end with the turn: " + copy.Cost); } },
        { "TLV-DUELS-ACTIVE-V2-11", () => {   // Temporal Divergence
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-11", out g); var p = g.Player1;
            var mid = FindId(c => c.Type == "MINION" && c.Cost == 4, "4-cost minion");
            foreach (var x in p.HandZone.Where(x => x != t).ToList()) p.HandZone.Remove(x);
            var original = ToHand(p, mid);
            APlay(g, t);
            Check(original.Zone != p.HandZone, "the original stayed in hand");
            var copies = p.HandZone.Where(x => x.Card.Id == mid).Cast<Minion>().ToList();
            Check(copies.Count == 2, "copies " + copies.Count);
            Check(copies.Any(x => x.Cost == 1 && x.AttackDamage == 1 && x.Health == 1) && copies.Any(x => x.Cost == 6 && x.AttackDamage == 6 && x.Health == 6),
                "shapes " + string.Join(",", copies.Select(x => x.Cost + ":" + x.AttackDamage + "/" + x.Health).ToArray())); } },
        { "TLV-DUELS-ACTIVE-V2-12", () => {   // Convergence of Legends
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-12", out g); var p = g.Player1;
            Check(CustomActiveTreasures.FabledLegendaries().Count > 0, "no Fabled Legendary in the engine registry");
            int hand = p.HandZone.Count;
            APlay(g, t);
            var fabled = p.HandZone.FirstOrDefault(x => FabledRules.IsFabled(x.Card.Id));
            Check(fabled != null, "no Fabled card added");
            var bundle = FabledRules.Bundle(fabled.Card.Id);
            Check(bundle.All(id => p.HandZone.Any(x => x.Card.Id == id)) || p.HandZone.IsFull, "companions missing: " + string.Join(",", bundle.ToArray()));
            Check(p.HandZone.Where(x => x.Card.Id == fabled.Card.Id || bundle.Contains(x.Card.Id)).All(x => x.Cost == Math.Max(0, x.Card.Cost - 3)), "not all cost (3) less"); } },
        { "TLV-DUELS-ACTIVE-V2-13", () => {   // Herald's Warhorn
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-13", out g); var p = g.Player1;
            Check(HeraldRules.Soldier(HeraldRules.Class(p)) != null, "test class has no Herald Soldier");
            int count = HeraldRules.Count(p);
            APlay(g, t);
            var soldier = p.BoardZone.FirstOrDefault(m => HeraldRules.IsSoldier(m.Card));
            Check(soldier != null, "no Soldier summoned");
            Check(soldier[GameTag.RUSH] > 0, "the Soldier has no Rush");
            Check(HeraldRules.Count(p) == count + 1, "Herald count " + count + " -> " + HeraldRules.Count(p)); } },
        { "TLV-DUELS-ACTIVE-V2-14", () => {   // Fragment Survey
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-14", out g); var p = g.Player1;
            var parent = FindId(c => c.Mechanics.Contains("shatter") && Cards.FromId(c.Id).Shatter != null && Cards.FromId(c.Id).Shatter.ParentId == c.Id, "Shatter card");
            ToDeck(p, parent);
            APlay(g, t);
            var pieces = p.HandZone.Where(x => x.Card.Shatter != null && x.Card.Shatter.ParentId == parent).ToList();
            Check(pieces.Count >= 1, "nothing of the Shatter card reached the hand");
            Check(pieces.All(x => x.Cost == Math.Max(0, x.Card.Cost - 1)), "pieces " + string.Join(",", pieces.Select(x => x.Card.Id + " " + x.Cost + "/" + x.Card.Cost).ToArray())); } },
        { "TLV-DUELS-ACTIVE-V2-15", () => {   // Dragon Soul Crucible
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-15", out g); var p = g.Player1;
            var parent = FindId(c => c.Mechanics.Contains("shatter") && Cards.FromId(c.Id).Shatter != null && Cards.FromId(c.Id).Shatter.ParentId == c.Id, "Shatter card");
            var def = Cards.FromId(parent).Shatter;
            // the pieces combine on their own when they touch: keep a card between them, as in a real game
            ToHand(p, def.FirstHalfId); ToHand(p, filler); ToHand(p, def.SecondHalfId);
            Check(p.HandZone.Any(x => x.Card.Id == def.FirstHalfId) && p.HandZone.Any(x => x.Card.Id == def.SecondHalfId), "test setup: the pieces combined before the treasure");
            APlay(g, t);
            Check(!p.HandZone.Any(x => x.Card.Id == def.FirstHalfId || x.Card.Id == def.SecondHalfId), "the pieces stayed in hand");
            var whole = p.HandZone.FirstOrDefault(x => x.Card.Id == parent);
            Check(whole != null, "no combined card");
            Check(whole.Cost == Math.Max(0, whole.Card.Cost - 4), "combined cost " + whole.Cost + " (card " + whole.Card.Cost + ")");
            Game g2; var t2 = AGame("TLV-DUELS-ACTIVE-V2-15", out g2); var p2 = g2.Player1;
            ToDeck(p2, parent);
            APlay(g2, t2);
            Check(p2.HandZone.Any(x => x.Card.Shatter != null && x.Card.Shatter.ParentId == parent), "no pair: no Shatter card drawn"); } },
        { "TLV-DUELS-ACTIVE-V2-16", () => {   // Worldbreaker's Choice
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-16", out g); var p = g.Player1;
            var vanilla = FindId(c => c.Type == "MINION" && c.Cost <= 3 && c.Text == "", "vanilla minion");
            for (int i = 0; i < 3; i++) ToBoard(g.Player2, vanilla);
            int enemies = g.Player2.BoardZone.Count, mine = p.BoardZone.Count, deck = p.DeckZone.Count;
            APlay(g, t);
            bool happened = p.BoardZone.Count > mine || g.Player2.BoardZone.Count < enemies || p.DeckZone.Count > deck
                || g.Player2.BoardZone.Any(m => m.Damage > 0);
            Check(happened, "no Cataclysm happened");
            // after four Heralds all four: Herald 4 times then play
            Game g2; var t2 = AGame("TLV-DUELS-ACTIVE-V2-16", out g2); var p2 = g2.Player1;
            for (int i = 0; i < 4; i++) HeraldRules.Resolve(p2, p2.Hero);
            foreach (var m in p2.BoardZone.ToList()) m.Destroy(); g2.DeathProcessingAndAuraUpdate();
            ToBoard(g2.Player2, vanilla); int deck2 = p2.DeckZone.Count;
            APlay(g2, t2);
            Check(p2.BoardZone.Any(m => m.Card.Id == "CATA_190t14") && p2.DeckZone.Count >= deck2 + 1, "after four Heralds not all four Cataclysms: board " + string.Join(",", p2.BoardZone.Select(m => m.Card.Id).ToArray()) + " deck +" + (p2.DeckZone.Count - deck2)); } },
        { "TLV-DUELS-ACTIVE-V2-17", () => {   // Improvised Escape Plan
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-17", out g); var p = g.Player1;
            var prep = FindId(c => c.Mechanics.Contains("prepare_self") && c.Cost >= 4, "Prepare card");
            var deckCard = ToDeck(p, prep);
            int mana = p.RemainingMana;
            APlay(g, t);
            Check(deckCard.Zone == p.HandZone, "the Prepare card was not drawn");
            Check(deckCard.Cost == Math.Max(0, deckCard.Card.Cost - 3), "Prepared cost " + deckCard.Cost + " (card " + deckCard.Card.Cost + ", expected -3)");
            Check(p.RemainingMana == 10 - t.Card.Cost, "mana was spent on the Prepare: " + p.RemainingMana); } },
        { "TLV-DUELS-ACTIVE-V2-18", () => {   // Borrowed Uniform
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-18", out g); var p = g.Player1;
            var dis = FindId(c => c.Mechanics.Contains("disguised") && c.Type == "MINION", "Disguised minion");
            var deckCard = ToDeck(p, dis); ToDeck(p, filler); ToDeck(p, filler);
            APlay(g, t);
            Check(deckCard.Zone == p.HandZone, "not drawn");
            Check(deckCard.Cost == Math.Max(0, deckCard.Card.Cost - 2), "cost " + deckCard.Cost);
            int hand = p.HandZone.Count; Mana(p, 10);
            var enemySide = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == deckCard && o.ChooseOne == 2);
            Check(enemySide != null, "no opponent-side play option");
            Check(g.Process(enemySide), "opponent-side play refused"); AnswerAll(g);
            Check(deckCard.Controller == g.Player2, "it is not on the opponent's side");
            Check(p.HandZone.Count == hand - 1 + 2, "drew " + (p.HandZone.Count - hand + 1) + " (expected 2)"); } },
        { "TLV-DUELS-ACTIVE-V2-19", () => {   // Contraband Rehearsal
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-19", out g); var p = g.Player1;
            var prep = FindId(c => c.Mechanics.Contains("prepare_self") && c.Cost >= 5, "5+ Prepare card");
            var deckCard = ToDeck(p, prep);
            APlay(g, t);
            Check(deckCard.Zone == p.HandZone, "not drawn");
            Check(deckCard.Cost == Math.Max(0, deckCard.Card.Cost - 4), "original cost " + deckCard.Cost + " (card " + deckCard.Card.Cost + ", expected -4)");
            var copy = p.HandZone.FirstOrDefault(x => x != deckCard && x.Card.Id == prep);
            Check(copy != null && copy.Cost == 0, "copy " + (copy == null ? "missing" : "cost " + copy.Cost)); } },
        { "TLV-DUELS-ACTIVE-V2-20", () => {   // Violet Hold Master Key
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-20", out g); var p = g.Player1;
            int hand = p.HandZone.Count;
            APlay(g, t);
            var breaker = p.BoardZone.FirstOrDefault(m => m.Card.Rarity == Rarity.LEGENDARY && m.Card.Id.StartsWith("JAIL_"));
            Check(breaker != null, "no Rulebreaker summoned");
            var dis = p.HandZone.Where(x => CustomActiveTreasures.IsDisguised(x.Card)).ToList();
            Check(dis.Count == 2, "Disguised in hand: " + dis.Count);
            Check(dis.All(x => x.Cost == 0), "a Disguised pick does not cost (0)"); } },
        { "TLV-DUELS-ACTIVE-V2-21", () => {   // Titanforge Blueprint
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-21", out g); var p = g.Player1;
            APlay(g, t);
            var built = p.HandZone.FirstOrDefault(x => x[AssembleRules.FirstHalf] != 0) as Minion;
            Check(built != null, "no Assembled minion in hand");
            Check(built.AttackDamage == built.Card.ATK + 2 && built.Health == built.Card.Health + 2 && built.HasTaunt, "Assembled " + built.AttackDamage + "/" + built.Health + " taunt " + built.HasTaunt + " (card " + built.Card.ATK + "/" + built.Card.Health + ")");
            Check(built.Cost == built.Card.Cost, "cost " + built.Cost + " (card " + built.Card.Cost + "): no discount expected"); } },
        { "TLV-DUELS-ACTIVE-V2-22", () => {   // Whispers Beneath
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-22", out g); var p = g.Player1;
            var m = ToBoard(p, filler);
            APlay(g, t, m);
            m.Destroy(); g.DeathProcessingAndAuraUpdate();
            var tentacles = p.BoardZone.Where(x => x.Card.Id == CustomActiveTreasures.Tentacle).ToList();
            Check(tentacles.Count == 2, "Tentacles " + tentacles.Count);
            Check(tentacles.All(x => x[GameTag.RUSH] > 0 && x.AttackDamage == 1 && x.Health == 1), "Tentacles are not 1/1 Rush"); } },
        { "TLV-DUELS-ACTIVE-V2-23", () => {   // Forbidden Splicing
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-23", out g); var p = g.Player1;
            APlay(g, t);
            var built = p.HandZone.Where(x => x[AssembleRules.FirstHalf] != 0).ToList();
            Check(built.Count == 2, "Assembled cards in hand: " + built.Count);
            Check(built[0].Card.Id != built[1].Card.Id || built[0].Card.Text != built[1].Card.Text, "the copy has the same ability");
            Check(built.All(x => x.Cost == Math.Max(0, x.Card.Cost - 2)), "not both (2) less: " + string.Join(",", built.Select(x => x.Cost + "/" + x.Card.Cost).ToArray())); } },
        { "TLV-DUELS-ACTIVE-V2-24", () => {   // Throne of Four Whispers
            Game g; var t = AGame("TLV-DUELS-ACTIVE-V2-24", out g); var p = g.Player1;
            APlay(g, t);
            var god = p.BoardZone.FirstOrDefault(m => CustomActiveTreasures.OldGods.Contains(m.Card.Id));
            Check(god != null, "no Old God summoned");
            int used = 0;
            for (int i = 0; i < 3; i++)
            {
                var act = p.Options().OfType<ActivateOldGodTask>().FirstOrDefault(o => o.Source == god);
                if (act == null) break;
                if (!g.Process(act)) break;
                for (int k = 0; k < 6; k++) AnswerAll(g);
                used++;
            }
            Check(used == 2, "Old God abilities used this turn: " + used + " (expected 2)"); } },
    };

    static void ActiveAi()
    {
        var lines = new List<string>(); int played = 0; var failures = new List<string>();
        var vanilla = FindId(c => c.Type == "MINION" && c.Cost <= 3 && c.Text == "", "vanilla minion");
        foreach (var d in CustomActiveTreasures.Defs.Where(x => x.Implemented && x.Host != null))
        {
            var g = TG(); var p = g.Player1;
            var card = ToHand(p, d.Host);
            ToBoard(g.Player2, vanilla); ToBoard(g.Player2, vanilla); ReadyMinion(ToBoard(p, filler));
            Mana(p, 10);
            int startTurn = g.Turn;
            var st = PlayAiTurn(g, TestBrain("MIDRANGE", FullBudget));
            bool usedIt = card.Zone != p.HandZone;
            if (usedIt) played++;
            if (!(st.TurnsEnded >= 1 || g.Turn > startTurn || g.State != State.RUNNING)) Console.WriteLine("  AITRACE " + d.Name + " | " + string.Join(" | ", st.Trace.Take(30).ToArray()) + " | board " + string.Join(",", p.BoardZone.Select(m => m.Card.Id).ToArray()) + " choice " + (p.Choice == null ? "none" : string.Join(",", p.Choice.Choices.Select(i => g.IdEntityDic[i].Card.Id).ToArray())));
            string problem = null;
            if (!(st.TurnsEnded >= 1 || g.Turn > startTurn || g.State != State.RUNNING)) problem = "the AI turn did not finish (" + st.Describe() + ")";
            else if (!(st.EngineRefused == 0 && st.InvalidActions == 0 && st.ChoiceErrors == 0 && st.PilotErrors == 0)) problem = "AI errors " + st.Describe() + " | fallback " + st.LastFallback;
            else if (!(g.Player1.Choice == null && g.Player2.Choice == null)) problem = "a choice was left open";
            if (problem != null) failures.Add(d.Name + ": " + problem);
            lines.Add(d.Name + ": " + (usedIt ? "played" : "kept") + " (" + st.Decisions + " decisions, " + st.Choices + " choices)" + (problem == null ? "" : " - FAILED: " + problem));
        }
        activeReport.AppendLine("## AI (one MIDRANGE turn holding each active)").AppendLine().AppendLine("Played " + played + " of " + lines.Count + ".").AppendLine()
            .AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
        Check(failures.Count == 0, failures.Count + " of " + lines.Count + " AI turns failed: " + string.Join(" || ", failures.ToArray()));
    }

    /// <summary>Control: the Duels AI holding a plain Disguised minion (no treasure involved).</summary>
    static void DisguisedAiControl()
    {
        var g = TG(); var p = g.Player1;
        ToHand(p, "JAIL_455"); ToHand(p, "JAIL_452");
        var vanilla = FindId(c => c.Type == "MINION" && c.Cost <= 3 && c.Text == "", "vanilla minion");
        ToBoard(g.Player2, vanilla); Mana(p, 10);
        var st = PlayAiTurn(g, TestBrain("MIDRANGE", FullBudget));
        Check(st.PilotErrors == 0, "Disguised minions alone: " + st.Describe() + " | fallback " + st.LastFallback);
    }

    static void ActiveRegistry()
    {
        var defs = CustomActiveTreasures.Defs;
        Check(defs.Count == 24, "defs " + defs.Count);
        Check(defs.Count(d => d.Pool == "Active1") == 12 && defs.Count(d => d.Pool == "Active2") == 6 && defs.Count(d => d.Pool == "Active2UltraRare") == 6, "pools 12/6/6");
        Check(defs.Select(d => d.Host).Distinct().Count() == 24, "hosts not unique");
        var passiveHosts = new HashSet<string>(CustomTreasures.Defs.Where(d => d.Host != null).Select(d => d.Host));
        foreach (var d in defs)
        {
            Check(!passiveHosts.Contains(d.Host), d.Name + ": host is a custom passive's host");
            var e = registry.Entry(d.Host);
            Check(e != null && e.Kind == "Active", d.Name + ": not registered as an Active (" + (e == null ? "none" : e.Kind) + ")");
            Check(e.CustomName == d.Name && e.CustomText == d.Text, d.Name + ": name/text not verbatim");
            Check(CustomActiveTreasures.Costs.ContainsKey(d.Host) && EngineCards.Get(d.Host).Cost == CustomActiveTreasures.Costs[d.Host], d.Name + ": engine cost " + EngineCards.Get(d.Host).Cost);
            Check(EngineCards.Get(d.Host).Type == CardType.SPELL, d.Name + ": host is not a spell");
            Check(!manifest.Treasures.Any(m => m.CardId == d.Host && m.Availability == "final_season"), d.Name + ": host is an original offered treasure");
        }
        activeReport.AppendLine("## Registry").AppendLine().AppendLine("| Design | Name | Host | Pool | Cost |").AppendLine("|---|---|---|---|---|");
        foreach (var d in defs) activeReport.AppendLine("| " + d.Design + " | " + d.Name + " | " + d.Host + " | " + d.Pool + " | " + CustomActiveTreasures.Costs[d.Host] + " |");
        activeReport.AppendLine();
    }

    static void ActiveEligibility()
    {
        var lines = new List<string>();
        var plain = EligRun("PALADIN", Fillers("PALADIN", 15, c => c.Mechanics.Contains("kindred") || c.Mechanics.Contains("shatter") || c.Mechanics.Contains("prepare_self")
            || c.Mechanics.Contains("disguised") || c.Mechanics.Contains("random")));
        foreach (var d in CustomActiveTreasures.Defs)
        {
            var res = TreasureEligibility.Evaluate(d.Host, plain, pool, RewardGenerator.TreasureText);
            lines.Add(d.Name + ": " + (res.Blocked ? "BLOCKED - " : "eligible - ") + res.Reason);
            string gate = d.Rule.Gate;
            if (gate == "BROAD" || gate == "SELF_STARTER") Check(!res.Blocked, d.Name + " (self-sufficient) blocked: " + res.Reason);
            if (gate == "DEPENDENT" && d.Rule.Needs.Any(n => n != "minion")) Check(res.Blocked, d.Name + " offered without activators: " + res.Reason);
        }
        // with activators the dependent ones open up
        var kindred = EligRun("PALADIN", Fillers("PALADIN", 10, c => false).Concat(pool.All.Where(c => c.Implemented && c.Collectible && c.Mechanics.Contains("kindred") && (c.Class == "PALADIN" || c.Class == "NEUTRAL")).Take(3).Select(c => c.Id)));
        Check(!TreasureEligibility.Evaluate(AHost("TLV-DUELS-ACTIVE-V2-06"), kindred, pool, RewardGenerator.TreasureText).Blocked, "Kindred Catalyst blocked with Kindred cards");
        activeReport.AppendLine("## Eligibility (a Paladin deck without the dependent mechanics)").AppendLine().AppendLine(string.Join("\n", lines.Select(l => "- " + l).ToArray())).AppendLine();
    }

    static void ActiveSave()
    {
        var run = new DuelsRunState { Seed = 3, HeroClasses = new List<string> { "PALADIN" } };
        run.ActiveTreasures.AddRange(CustomActiveTreasures.Defs.Select(d => d.Host));
        run.Deck.AddRange(CustomActiveTreasures.Defs.Select(d => d.Host));
        var back = MiniJson.ToObject<DuelsRunState>(MiniJson.Parse(MiniJson.Write(MiniJson.ToTree(run), false)));
        Check(back.ActiveTreasures.SequenceEqual(run.ActiveTreasures) && back.Deck.SequenceEqual(run.Deck), "custom actives lost in a save round trip");
    }
}
