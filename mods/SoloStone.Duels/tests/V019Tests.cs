using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.19 (SoloStone 0.2.0 update): Fabled packages in Duels decks, the deck-size (Timethief Rafaam) denial, and the
/// shuffle-into-the-opponent's-deck presentation (the engine's own generated-shuffle effect) of Bombs and Imp-formants.</summary>
public static partial class DuelsTests
{
    static void RunV019Tests()
    {
        Run("0.19 Fabled: a Fabled card with its companions is a legal Duels deck (bundle = 3 of the 15); companions alone or missing are refused", FabledDuelsDeck, null);
        Run("0.19 Fabled: Timethief Rafaam (Fabled+, 40-card deck) and other deck-size cards are denied in Duels with a reason; buckets and AI decks offer no Fabled card", FabledDenials, null);
        Run("0.19 Bomb drawn: the engine casts it in a block whose source is the Bomb (the client plays BOT_511t's own CardDef effects), 5 damage to the drawer", BombDrawBlock, null);
        Run("0.19 shuffles: Bombs, Magnetic Mines and Imp-formants go into the opponent's deck inside a spawn-to-deck sub-spell that lists them", ShuffleIntoOpponentDeckFx, null);
    }

    static void FabledDuelsDeck()
    {
        const string loGosh = "TIME_850", broll = "TIME_850t", valeera = "TIME_850t1";
        Check(pool.IsFabled(loGosh) && pool.FabledBundle(loGosh).SequenceEqual(new[] { broll, valeera }), "Lo'Gosh bundle");
        string why = pool.Ineligible(loGosh, new[] { "WARRIOR" });
        Console.WriteLine("     Lo'Gosh, Blood Fighter in a Warrior Duels deck: " + (why ?? "allowed"));
        Check(why == null, "Lo'Gosh not eligible: " + why);
        var others = pool.Eligible(new[] { "WARRIOR" }).Where(c => !pool.IsFabled(c.Id)).Select(c => c.Id).Take(12).ToList();
        var deck = new List<string>(others) { loGosh, broll, valeera };
        var problems = pool.ValidateStartingDeck(deck, new[] { "WARRIOR" }, 15);
        Check(problems.Count == 0, "bundle deck refused: " + string.Join("; ", problems.ToArray()));
        var alone = new List<string>(others) { broll, valeera, others[0] == broll ? others[1] : pool.Eligible(new[] { "WARRIOR" }).Select(c => c.Id).First(id => !deck.Contains(id) && !pool.IsFabled(id)) };
        var p2 = pool.ValidateStartingDeck(alone, new[] { "WARRIOR" }, 15);
        Check(p2.Any(x => x.Contains(broll)) && p2.Any(x => x.Contains(valeera)), "companions without Lo'Gosh accepted: " + string.Join("; ", p2.ToArray()));
        var missing = new List<string>(others) { loGosh, broll, pool.Eligible(new[] { "WARRIOR" }).Select(c => c.Id).First(id => !deck.Contains(id) && !pool.IsFabled(id)) };
        var p3 = pool.ValidateStartingDeck(missing, new[] { "WARRIOR" }, 15);
        Check(p3.Any(x => x.Contains("Fabled") || x.Contains(valeera)), "a missing companion was accepted: " + string.Join("; ", p3.ToArray()));
        // the run accepts it and the engine game holds all three
        long seed = SeedOffering(RattlegoreContent.Hero, 7000);
        var m = Manager(Work("fabled-run"));
        m.NewRun(seed); m.ChooseHero(RattlegoreContent.Hero); m.ChoosePower(RattlegoreContent.Bruising); m.ChooseSignatureTreasure(RattlegoreContent.AutoArmaments);
        Check(m.ValidateDeck(deck).Count == 0, "run refused the bundle deck: " + string.Join("; ", m.ValidateDeck(deck).ToArray()));
        m.ConfirmDeck(deck);
        var g = GameFor(m.PrepareMatch());
        var ids = g.Player1.DeckZone.Select(e => e.Card.Id).Concat(g.Player1.HandZone.Select(e => e.Card.Id)).ToList();
        Check(ids.Contains(loGosh) && ids.Contains(broll) && ids.Contains(valeera), "engine game lacks the bundle");
    }

    static void FabledDenials()
    {
        const string rafaam = "TIME_005";
        string why = pool.Ineligible(rafaam, new[] { "WARLOCK" });
        Console.WriteLine("     Timethief Rafaam in Duels: " + (why ?? "allowed"));
        Check(why != null && why.Contains("deck size"), "Rafaam allowed or wrong reason: " + why);
        var denied = pool.Format.Deny.Where(id => (pool.Format.DenyReasons[id] ?? "").Contains("deck size")).ToList();
        Console.WriteLine("     deck-size cards denied: " + string.Join(", ", denied.ToArray()));
        foreach (var cls in new[] { "WARRIOR", "WARLOCK", "HUNTER", "PALADIN" })
            Check(!pool.EligibleSingles(new[] { cls }).Any(c => pool.IsFabled(c.Id)), "Fabled card offered as a single (" + cls + ")");
        // seeded buckets and AI decks never contain a Fabled card or a companion
        for (int seed = 1; seed <= 12; seed++)
        {
            var m = Manager(Work("fabled-buckets-" + seed));
            m.NewRun(SeedOffering(RattlegoreContent.Hero, 7100 + seed));
            m.ChooseHero(RattlegoreContent.Hero); m.ChoosePower(RattlegoreContent.Bruising); m.ChooseSignatureTreasure(RattlegoreContent.AutoArmaments);
            m.ConfirmDeck(pool.EligibleSingles(new[] { "WARRIOR" }).Select(c => c.Id).Take(15).ToList());
            var setup = m.PrepareMatch();
            Check(!setup.Opponent.Deck.Any(id => pool.IsFabled(id) || pool.CompanionsIn(new[] { "TIME_850", "TIME_005", "TIME_020" }).Contains(id)), "AI deck has a Fabled card");
        }
    }

    /// <summary>Card ids presented by the engine's spawn-to-deck sub-spells in these rows (META TARGET inside each), and the count of such sub-spells.</summary>
    static List<int> ShuffleTargets(List<IPowerHistoryEntry> rows, out int spells)
    {
        var ids = new List<int>(); spells = 0; bool inside = false;
        foreach (var r in rows)
        {
            var st = r as PowerHistorySubSpellStart;
            if (st != null) { inside = st.SpellPrefabGuid == DuelsFx.SpawnToDeck; if (inside) { spells++; ids.AddRange(st.Targets); } continue; }
            if (r is PowerHistorySubSpellEnd) { inside = false; continue; }
            var meta = r as PowerHistoryMetaData;
            if (inside && meta != null && meta.Type == MetaDataType.TARGET) ids.AddRange(meta.Info);
        }
        return ids.Distinct().ToList();
    }

    static void BombDrawBlock()
    {
        var g = RattleGame(RattlegoreContent.Bruising);
        var drawer = g.Player2;
        foreach (var e in drawer.DeckZone.ToList()) drawer.DeckZone.Remove(e);
        Create(drawer, filler, drawer.DeckZone);
        var bomb = Create(drawer, RattlegoreContent.Bomb, drawer.DeckZone);
        int hp = drawer.Hero.Health, mark = g.PowerHistory.Full.Count;
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DrawTask(), g, drawer, drawer.Hero, null);
        var rows = Rows(g, mark);
        var blocks = rows.OfType<PowerHistoryBlockStart>().Where(b => b.Source == bomb.Id).ToList();
        Console.WriteLine("     Bomb draw blocks: " + string.Join("; ", blocks.Select(b => b.BlockType + " kw " + b.TriggerKeyword + " index " + b.EffectIndex).ToArray()));
        Check(drawer.Hero.Health == hp - 5 && blocks.Count > 0, "bomb: damage " + (hp - drawer.Hero.Health) + ", blocks from the Bomb " + blocks.Count);
        Check(rows.OfType<PowerHistoryTagChange>().Any(t => t.EntityId == drawer.Hero.Id && t.Tag == GameTag.DAMAGE), "no DAMAGE row on the drawer's hero");
    }

    static void ShuffleIntoOpponentDeckFx()
    {
        Check(RattlegoreContent.MinesUseBoomsdayBomb && RattlegoreContent.MinesToken == RattlegoreContent.Bomb, "Magnetic Mines default is not the Boomsday Bomb");
        // Scrapmetal: 3 Bombs, one sub-spell listing all three
        var g = RattleGame(RattlegoreContent.Bruising);
        var me = g.Player1; var op = g.Player2;
        var scrap = ToHand(me, RattlegoreContent.ScrapmetalDemolitionist);
        scrap[GameTag.TAG_SCRIPT_DATA_NUM_1] = 3;
        int mark = g.PowerHistory.Full.Count;
        PlayFromHand(g, me, scrap, null);
        var bombs = op.DeckZone.Where(e => e.Card.Id == RattlegoreContent.Bomb).ToList();
        int n1; var shown = ShuffleTargets(Rows(g, mark), out n1);
        Console.WriteLine("     Scrapmetal: bombs " + bombs.Count + ", sub-spells " + string.Join(" | ", Rows(g, mark).OfType<PowerHistorySubSpellStart>().Select(x => x.SpellPrefabGuid.Split(':')[0] + "[" + string.Join(",", x.Targets.Select(t => t.ToString()).ToArray()) + "]").ToArray()));
        Check(bombs.Count == 3 && bombs.All(b => shown.Contains(b.Id)) && n1 >= 1 && n1 <= 3, "Scrapmetal shuffle: sub-spells " + n1 + ", presented " + string.Join(",", shown.Select(x => x.ToString()).ToArray()));
        Check(bombs.All(b => b.Controller == op && b[GameTag.CREATOR] == scrap.Id), "owner/creator");
        Check(!me.SetasideZone.Concat(op.SetasideZone).Any(e => e.Card.Id == RattlegoreContent.Bomb), "Bomb left in SETASIDE");
        // Magnetic Mines (end of turn)
        var gm = RattleGame(RattlegoreContent.MagneticMines);
        gm.Player1.Hero.Armor = 3;
        int m2 = gm.PowerHistory.Full.Count;
        EndTurn(gm);
        var mine = gm.IdEntityDic.Values.FirstOrDefault(e => e.Card.Id == RattlegoreContent.Bomb && e.Controller == gm.Player2);
        int n2; var shown2 = ShuffleTargets(Rows(gm, m2), out n2);
        Check(mine != null && n2 == 1 && shown2.Contains(mine.Id), "Magnetic Mines shuffle: " + n2);
        // Demonology 101: Imp-formants listed
        var gw = PowerGame(WillowContent.Hero, WillowContent.DarkArts, CardClass.WARLOCK, false, true);
        var pw = gw.CurrentPlayer;
        Create(pw, filler, pw.BoardZone); Create(pw.Opponent, filler, pw.Opponent.BoardZone);
        var demo = ToHand(pw, WillowContent.Demonology101);
        int m3 = gw.PowerHistory.Full.Count;
        PlayFromHand(gw, pw, demo, null);
        var imps = pw.Opponent.DeckZone.Where(e => e.Card.Id == WillowContent.ImpFormant).ToList();
        int n3; var shown3 = ShuffleTargets(Rows(gw, m3), out n3);
        Check(imps.Count == 2 && imps.All(i => shown3.Contains(i.Id)) && n3 >= 1 && n3 <= 2, "Imp-formants " + imps.Count + " presented " + shown3.Count + " in " + n3);
    }
}
