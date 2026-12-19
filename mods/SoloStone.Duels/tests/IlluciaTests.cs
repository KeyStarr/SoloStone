using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Enchants;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.9: Mindrender Illucia (3 Hero Powers, 6 Signature Treasures; Droplet of Insanity is the SoloStone-custom
/// "steal 2 cards from the opponent's deck, (3) less"). Engine/logic only: client animations are the user's check.</summary>
public static partial class DuelsTests
{
    const string SafeSpell = "CS2_025";   // Arcane Explosion (2): 1 damage to enemy minions; no target, creates no card

    static void RunIlluciaContentTests()
    {
        Run("hero: Mindrender Illucia starts as a Priest with the chosen power", TestIlluciaHero, IlluciaContent.Hero);
        Run("hero power: Shadow Mend (restore 2; still damaged -> draw)", TestShadowMend, IlluciaContent.ShadowMend);
        Run("hero power: Mind Tether (passive; after your spell, 1 damage to the enemy hero; both seats)", TestMindTether, IlluciaContent.MindTether);
        Run("hero power: Call of Madness (0/2 Voidfiend steals 1 Health each end of turn)", TestCallOfMadness, IlluciaContent.CallOfMadness);
        Run("treasure: Fractured Spirits (2 copies of a minion, then Silence it)", TestFracturedSpirits, IlluciaContent.FracturedSpirits);
        Run("treasure: Shadow Word: Void (destroy; Voidfiends = half its Health, rounded up)", TestShadowWordVoid, IlluciaContent.ShadowWordVoid);
        Run("treasure: Herald of the Scaled Ones (Taunt; @ Dragons 2 cheaper; improves during run)", TestHerald, IlluciaContent.HeraldOfTheScaledOnes);
        Run("treasure: Joras Thuldoom (Rush; your Health changes on your turn -> a copy)", TestJoras, IlluciaContent.JorasThuldoom);
        Run("treasure: Scion of the Deep (the third spell each turn costs Health)", TestScion, IlluciaContent.ScionOfTheDeep);
        Run("treasure: Droplet of Insanity [SoloStone custom] (Spellburst: steal 2 real cards from the enemy deck, 3 cheaper)", TestDroplet, IlluciaContent.DropletOfInsanity);
    }

    static void RunIlluciaRunTests()
    {
        Run("heroes 0.9: an Illucia run (Priest deck rules, her loadout, engine game, save/load, no other hero's cards)", IlluciaRun, null);
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------

    static Game IlluciaGame(string power, IList<string> p1Deck = null, IList<string> p2Deck = null, string p2Power = null, bool history = false)
    {
        var config = new GameConfig
        {
            Player1HeroCard = EngineCards.HeroForMatch(catalog.Card(IlluciaContent.Hero), catalog.Card(power), 30),
            Player1HeroClass = CardClass.PRIEST,
            Player2HeroClass = p2Power == null ? CardClass.WARRIOR : CardClass.PRIEST,
            Player1Deck = MatchConfigurator.Cards(p1Deck ?? Enumerable.Repeat(filler, 20)),
            Player2Deck = MatchConfigurator.Cards(p2Deck ?? Enumerable.Repeat(filler, 20)),
            FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = history, Logging = false, RandomSeed = 13
        };
        config.Player1HeroCard.Implemented = true;
        if (p2Power != null)
        {
            config.Player2HeroCard = EngineCards.HeroForMatch(catalog.Card(IlluciaContent.Hero), catalog.Card(p2Power), 30);
            config.Player2HeroCard.Implemented = true;
        }
        var game = new Game(config);
        game.StartGame();
        registry.ActivatePassiveHeroPowers(game);
        Mana(game.Player1, 10);
        return game;
    }

    static List<string> DistinctDeck(int n)
    {
        return Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Power == null && k.Cost >= 1 && k.Cost <= 8)
            .OrderBy(k => k.Id, StringComparer.Ordinal).Take(n).Select(k => k.Id).ToList();
    }

    static void Cast(Game g, Controller p, string spellId)
    {
        PlayFromHand(g, p, ToHand(p, spellId), null);
    }

    // ---- hero and powers ---------------------------------------------------------------------------------------------

    static void TestIlluciaHero()
    {
        var hero = catalog.Hero(IlluciaContent.Hero);
        Check(hero != null && hero.Powers.OrderBy(x => x).SequenceEqual(IlluciaContent.Powers.OrderBy(x => x))
            && hero.Treasures.OrderBy(x => x).SequenceEqual(IlluciaContent.Treasures.OrderBy(x => x)), "catalog loadout");
        Check(EnginePool.HeroClasses(catalog.Card(IlluciaContent.Hero)).SequenceEqual(new[] { "PRIEST" }), "class");
        Check(Cards.FromId(SafeSpell).Implemented && Cards.FromId(SafeSpell).Type == CardType.SPELL, "test spell");
        foreach (var power in IlluciaContent.Powers)
        {
            var g = IlluciaGame(power);
            Check(g.Player1.Hero.Card.Id == IlluciaContent.Hero && g.Player1.HeroClass == CardClass.PRIEST && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
    }

    static void TestShadowMend()
    {
        var g = IlluciaGame(IlluciaContent.ShadowMend);
        var p = g.Player1;
        var hurt = ToBoard(p, BigMinion(6));
        hurt.Damage = 4;
        int hand = p.HandZone.Count;
        UsePower(g, p, hurt);
        Check(hurt.Damage == 2 && p.HandZone.Count == hand + 1, "still damaged: damage " + hurt.Damage + ", drew " + (p.HandZone.Count - hand));
        NextOwnTurn(g);
        var scratched = ToBoard(p, BigMinion(6));
        scratched.Damage = 1;
        hand = p.HandZone.Count;
        UsePower(g, p, scratched);
        Check(scratched.Damage == 0 && p.HandZone.Count == hand, "healed fully: no draw (drew " + (p.HandZone.Count - hand) + ")");
        NextOwnTurn(g);
        p.Hero.Damage = 5;
        hand = p.HandZone.Count;
        UsePower(g, p, p.Hero);
        Check(p.Hero.Damage == 3 && p.HandZone.Count == hand + 1, "hero target");
    }

    static void TestMindTether()
    {
        var g = IlluciaGame(IlluciaContent.MindTether, null, null, IlluciaContent.MindTether);
        var p = g.Player1; var op = g.Player2;
        Check(!p.Options().OfType<HeroPowerTask>().Any(), "Mind Tether must not be usable");
        int hp = op.Hero.Health;
        Cast(g, p, SafeSpell);
        Check(op.Hero.Health == hp - 1, "after my spell: " + (hp - op.Hero.Health) + " damage");
        int mine = p.Hero.Health;
        PlayFromHand(g, p, ToHand(p, filler), null);
        Check(op.Hero.Health == hp - 1 && p.Hero.Health == mine, "a minion triggered it");
        // the AI's Mind Tether hits me after the AI's spells, not after mine
        EndTurn(g);
        Mana(op, 10);
        hp = op.Hero.Health; mine = p.Hero.Health;
        Cast(g, op, SafeSpell);
        Check(p.Hero.Health == mine - 1 && op.Hero.Health == hp, "AI seat: mine " + (mine - p.Hero.Health) + " theirs " + (hp - op.Hero.Health));
        Check(registry.ActivatePassiveHeroPowers(g) == 0, "switched on twice");
    }

    static void TestCallOfMadness()
    {
        var g = IlluciaGame(IlluciaContent.CallOfMadness);
        var p = g.Player1; var op = g.Player2;
        UsePower(g, p, null);
        var fiend = p.BoardZone.Last();
        Check(fiend.Card.Id == IlluciaContent.Voidfiend && fiend.AttackDamage == 0 && fiend.Health == 2, "Voidfiend " + fiend.Card.Id + " " + fiend.AttackDamage + "/" + fiend.Health);
        int hp = op.Hero.Health;
        EndTurn(g);
        Check(op.Hero.Health == hp - 1 && fiend.Health == 3 && fiend[GameTag.HEALTH] == 3, "end of turn: enemy " + (hp - op.Hero.Health) + ", fiend " + fiend.Health + "/" + fiend[GameTag.HEALTH]);
        EndTurn(g);
        Check(op.Hero.Health == hp - 1, "it also stole at the opponent's end of turn");
        var g2 = IlluciaGame(IlluciaContent.CallOfMadness);
        while (!g2.Player1.BoardZone.IsFull) ToBoard(g2.Player1, filler);
        Check(!g2.Player1.Options().OfType<HeroPowerTask>().Any(), "usable with a full board");
    }

    static void TestFracturedSpirits()
    {
        var g = IlluciaGame(IlluciaContent.ShadowMend);
        var p = g.Player1; var op = g.Player2;
        var taunt = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k[GameTag.TAUNT] == 1 && k.Power == null)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var enemy = ToBoard(op, taunt);
        enemy.AttackDamage += 2;                                         // a buff the copies keep
        int atk = enemy.AttackDamage;
        var before = new HashSet<int>(p.BoardZone.Select(m => m.Id));
        PlayFromHand(g, p, ToHand(p, IlluciaContent.FracturedSpirits), enemy);
        var copies = p.BoardZone.Where(m => !before.Contains(m.Id)).ToList();
        Check(copies.Count == 2 && copies.All(m => m.Card.Id == taunt && m.AttackDamage == atk && m.HasTaunt), "copies " + string.Join(",", copies.Select(m => m.Card.Id + " " + m.AttackDamage).ToArray()));
        Check(enemy.IsSilenced && !enemy.HasTaunt && enemy.Zone == op.BoardZone, "the original is not silenced");
    }

    static void TestShadowWordVoid()
    {
        foreach (var hpCase in new[] { 5, 4, 1 })
        {
            var g = IlluciaGame(IlluciaContent.ShadowMend);
            var p = g.Player1; var op = g.Player2;
            var victim = ToBoard(op, BigMinion(6));
            victim.Damage = victim.Health - hpCase;
            int expected = (hpCase + 1) / 2;
            PlayFromHand(g, p, ToHand(p, IlluciaContent.ShadowWordVoid), victim);
            Check(victim.IsDead || victim.Zone != op.BoardZone, hpCase + " Health: not destroyed");
            int fiends = p.BoardZone.Count(m => m.Card.Id == IlluciaContent.Voidfiend);
            Check(fiends == expected, hpCase + " Health: " + fiends + " Voidfiends (expected " + expected + ")");
        }
        // my own minion: its slot is free again before the Voidfiends arrive
        var g2 = IlluciaGame(IlluciaContent.ShadowMend);
        var mine = new List<Minion>();
        while (!g2.Player1.BoardZone.IsFull) mine.Add(ToBoard(g2.Player1, BigMinion(6)));
        PlayFromHand(g2, g2.Player1, ToHand(g2.Player1, IlluciaContent.ShadowWordVoid), mine[0]);
        Check(g2.Player1.BoardZone.Count(m => m.Card.Id == IlluciaContent.Voidfiend) == 1, "full board, own minion: Voidfiends " + g2.Player1.BoardZone.Count(m => m.Card.Id == IlluciaContent.Voidfiend));
    }

    static void TestHerald()
    {
        Check(IlluciaContent.Dragons(IlluciaGame(IlluciaContent.ShadowMend)).Count >= 10, "Dragon pool");
        foreach (int wins in new[] { 0, 4, 8 })
        {
            var g = IlluciaGame(IlluciaContent.ShadowMend);
            registry.ApplyRunUpgrades(g, wins, wins);
            var p = g.Player1;
            var herald = ToHand(p, IlluciaContent.HeraldOfTheScaledOnes);
            int expected = registry.Upgrades.Value(IlluciaContent.HeraldOfTheScaledOnes, wins);
            Check(herald[GameTag.TAG_SCRIPT_DATA_NUM_1] == expected, wins + " wins: @ " + herald[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            var before = new HashSet<int>(p.HandZone.Select(c => c.Id));
            PlayFromHand(g, p, herald, null);
            var added = p.HandZone.Where(c => !before.Contains(c.Id)).ToList();
            Check(((Minion)herald).HasTaunt && added.Count == expected && added.All(c => c.Card.IsRace(Race.DRAGON) && c.Cost == Math.Max(0, c.Card.Cost - 2)),
                wins + " wins: " + string.Join(",", added.Select(c => c.Card.Id + " " + c.Cost + "/" + c.Card.Cost).ToArray()));
        }
    }

    static void TestJoras()
    {
        var g = IlluciaGame(IlluciaContent.ShadowMend);
        var p = g.Player1;
        var joras = ToBoard(p, IlluciaContent.JorasThuldoom);
        Check(joras.IsRush && joras.AttackDamage == 4 && joras.Health == 4, "stats");
        TaskRunnerDamage(g, g.Player2, p.Hero, 2);                      // damage on my turn
        Check(p.BoardZone.Count(m => m.Card.Id == IlluciaContent.JorasThuldoom) == 2, "damage on my turn: " + p.BoardZone.Count(m => m.Card.Id == IlluciaContent.JorasThuldoom));
        UsePower(g, p, p.Hero);                                          // healing on my turn: both Joras copy
        int afterHeal = p.BoardZone.Count(m => m.Card.Id == IlluciaContent.JorasThuldoom);
        Check(afterHeal == 4, "healing on my turn: " + afterHeal + " (expected 4: each Joras copies itself)");
        EndTurn(g);
        TaskRunnerDamage(g, g.Player2, p.Hero, 1);                       // the opponent's turn: nothing
        Check(p.BoardZone.Count(m => m.Card.Id == IlluciaContent.JorasThuldoom) == afterHeal, "copied on the opponent's turn");
        // a silenced Joras does nothing
        var g2 = IlluciaGame(IlluciaContent.ShadowMend);
        var j2 = ToBoard(g2.Player1, IlluciaContent.JorasThuldoom);
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.SilenceTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g2, g2.Player1, g2.Player1.Hero, j2);
        TaskRunnerDamage(g2, g2.Player2, g2.Player1.Hero, 2);
        Check(g2.Player1.BoardZone.Count(m => m.Card.Id == IlluciaContent.JorasThuldoom) == 1, "a silenced Joras copied itself");
    }

    static void TestScion()
    {
        var g = IlluciaGame(IlluciaContent.ShadowMend);
        var p = g.Player1;
        ToBoard(p, IlluciaContent.ScionOfTheDeep);
        var third = ToHand(p, SafeSpell);
        Check(CostRules.PaymentKind(third) == CostPaymentKind.Mana, "before any spell");
        Cast(g, p, SafeSpell);
        Check(CostRules.PaymentKind(third) == CostPaymentKind.Mana, "after one spell");
        Cast(g, p, SafeSpell);
        Check(CostRules.PaymentKind(third) == CostPaymentKind.Health && third[GameTag.CARD_COSTS_HEALTH] == 1, "third spell does not cost Health: " + CostRules.PaymentKind(third));
        Mana(p, 10);
        int mana = p.RemainingMana, hp = p.Hero.Health;
        var fourth = ToHand(p, SafeSpell);
        PlayFromHand2(g, p, third);
        Check(p.Hero.Health == hp - third.Card.Cost && p.RemainingMana == mana, "paid Health " + (hp - p.Hero.Health) + ", mana " + (mana - p.RemainingMana));
        Check(CostRules.PaymentKind(fourth) == CostPaymentKind.Mana, "the fourth spell costs Health");
        NextOwnTurn(g);
        Check(CostRules.PaymentKind(fourth) == CostPaymentKind.Mana, "new turn");
        // silenced: no effect
        var g2 = IlluciaGame(IlluciaContent.ShadowMend);
        var scion = ToBoard(g2.Player1, IlluciaContent.ScionOfTheDeep);
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.SilenceTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g2, g2.Player1, g2.Player1.Hero, scion);
        var t2 = ToHand(g2.Player1, SafeSpell);
        Cast(g2, g2.Player1, SafeSpell); Cast(g2, g2.Player1, SafeSpell);
        g2.DeathProcessingAndAuraUpdate();
        Check(CostRules.PaymentKind(t2) == CostPaymentKind.Mana, "silenced Scion still works");
    }

    /// <summary>Plays a card already in hand WITHOUT topping up mana (Scion's Health payment).</summary>
    static void PlayFromHand2(Game g, Controller p, IPlayable card)
    {
        var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card);
        Check(option != null, "no play option for " + card.Card.Id);
        Process(g, option);
    }

    // ---- Droplet of Insanity (SoloStone custom) ----------------------------------------------------------------------

    static Game DropletGame(int enemyDeck, bool history = false, int myHandFill = -1)
    {
        var g = IlluciaGame(IlluciaContent.ShadowMend, null, DistinctDeck(enemyDeck + 10), null, history);   // + the opening hand
        var op = g.Player2;
        while (op.DeckZone.Count > enemyDeck) op.DeckZone.Remove(op.DeckZone[0]);
        if (myHandFill >= 0) { while (g.Player1.HandZone.Count > myHandFill) g.Player1.HandZone.Remove(g.Player1.HandZone[0]); while (g.Player1.HandZone.Count < myHandFill) ToHand(g.Player1, filler); }
        return g;
    }

    /// <summary>Casts the safe spell from hand (it must be in hand already) and returns the stolen entities.</summary>
    static List<IPlayable> CastAndSteal(Game g, Controller p, IPlayable spell, out HashSet<int> enemyDeckBefore)
    {
        enemyDeckBefore = new HashSet<int>(p.Opponent.DeckZone.Select(c => c.Id));
        var deckIds = enemyDeckBefore;
        PlayFromHand(g, p, spell, null);
        return p.HandZone.Where(c => deckIds.Contains(c.Id)).ToList();
    }

    static void TestDroplet()
    {
        Check(!Cards.FromId(IlluciaContent.DropletOfInsanity).Tags.ContainsKey(IlluciaContent.Corrupt), "the SoloStone Droplet still has Corrupt");
        Check(registry.Entry(IlluciaContent.DropletOfInsanity).Notes.Contains("SOLOSTONE-CUSTOM"), "not marked as SoloStone-custom");
        HashSet<int> before;

        // 20 cards: two real cards move, 18 stay; same entities, new owner, 3 cheaper, Spellburst spent once
        var g = DropletGame(20, true);
        var p = g.Player1; var op = g.Player2;
        var droplet = ToBoard(p, IlluciaContent.DropletOfInsanity);
        Check(droplet.AttackDamage == 3 && droplet.Health == 4 && droplet[DuelsSpellburst.Keyword] == 1, "Droplet 3/4 with Spellburst: " + droplet.AttackDamage + "/" + droplet.Health + " kw=" + droplet[DuelsSpellburst.Keyword] + " card=" + droplet.Card[DuelsSpellburst.Keyword]);
        int entities = g.IdEntityDic.Count;
        var spell = ToHand(p, SafeSpell);
        entities = g.IdEntityDic.Count;
        int mark = g.PowerHistory.Full.Count;
        var stolen = CastAndSteal(g, p, spell, out before);
        Check(op.DeckZone.Count == 18 && stolen.Count == 2, "deck " + op.DeckZone.Count + ", stolen " + stolen.Count);
        Check(stolen.All(c => c.Controller == p && c[GameTag.CONTROLLER] == p.PlayerId && c.Zone == p.HandZone), "ownership");
        Check(stolen.All(c => c.Cost == Math.Max(0, c.Card.Cost - 3)), "discount " + string.Join(",", stolen.Select(c => c.Card.Id + " " + c.Cost + "/" + c.Card.Cost).ToArray()));
        Check(g.IdEntityDic.Count == entities, "new entities were created: " + (g.IdEntityDic.Count - entities));
        Check(droplet[DuelsSpellburst.Used] == 1 && droplet[DuelsSpellburst.Keyword] == 0, "Spellburst not spent");
        var rows = g.PowerHistory.Full.Skip(mark).ToList();
        var dropletEntry = g.PowerHistory.Full.OfType<PowerHistoryFullEntity>().FirstOrDefault(f => f.Entity.Id == droplet.Id);
        Check(dropletEntry != null && dropletEntry.Entity.Tags.ContainsKey(DuelsSpellburst.Keyword) && dropletEntry.Entity.Tags[DuelsSpellburst.Keyword] == 1, "the client is not told the Droplet has Spellburst");
        Check(rows.OfType<PowerHistoryTagChange>().Any(r => r.EntityId == droplet.Id && r.Tag == DuelsSpellburst.Keyword && r.Value == 0), "no SPELLBURST = 0 row");
        foreach (var c in stolen)
        {
            Check(rows.OfType<PowerHistoryTagChange>().Any(r => r.EntityId == c.Id && r.Tag == GameTag.CONTROLLER && r.Value == p.PlayerId), c.Id + ": no CONTROLLER row");
            Check(rows.OfType<PowerHistoryShowEntity>().Any(r => r.Entity.Id == c.Id) || rows.OfType<PowerHistoryTagChange>().Any(r => r.EntityId == c.Id && r.Tag == GameTag.ZONE && r.Value == (int)Zone.HAND), c.Id + ": no hand entry row");
            Check(c.Cost == c.Card.Cost || rows.OfType<PowerHistoryTagChange>().Any(r => r.EntityId == c.Id && r.Tag == GameTag.COST && r.Value == c.Cost), c.Id + ": no COST row");
        }
        // the stolen cards are playable by the thief (another class's cards too)
        var playable = stolen.OrderBy(c => c.Cost).First();
        Mana(p, 10);
        Check(p.Options().OfType<PlayCardTask>().Any(o => o.Source == playable), "a stolen card is not playable");
        // a second spell: no second theft
        var again = ToHand(p, SafeSpell);
        CastAndSteal(g, p, again, out before);
        Check(op.DeckZone.Count == 18, "Spellburst fired twice: deck " + op.DeckZone.Count);

        // empty, one card, exactly two
        foreach (var size in new[] { 0, 1, 2 })
        {
            var gs = DropletGame(size);
            ToBoard(gs.Player1, IlluciaContent.DropletOfInsanity);
            var st = CastAndSteal(gs, gs.Player1, ToHand(gs.Player1, SafeSpell), out before);
            Check(gs.Player2.DeckZone.Count == 0 && st.Count == size, size + "-card deck: stole " + st.Count + ", left " + gs.Player2.DeckZone.Count);
        }

        // full hand after the spell: both burn (removed from the deck, no extra hand entity, no duplicate)
        var gf = DropletGame(20, false, 10);
        var pf = gf.Player1;
        ToBoard(pf, IlluciaContent.DropletOfInsanity);
        pf.HandZone.Remove(pf.HandZone[0]);
        var spellF2 = ToHand(pf, SafeSpell);                             // 10 cards with the spell; 9 once it is cast
        var deckIds = new HashSet<int>(gf.Player2.DeckZone.Select(c => c.Id));
        PlayFromHand(gf, pf, spellF2, null);
        // the spell left the hand (9 cards): the first stolen card fills slot 10, the second burns
        Check(gf.Player2.DeckZone.Count == 18 && pf.HandZone.Count == 10, "nearly full hand: deck " + gf.Player2.DeckZone.Count + ", hand " + pf.HandZone.Count);
        Check(pf.HandZone.Count(c => deckIds.Contains(c.Id)) == 1 && pf.GraveyardZone.Count(c => deckIds.Contains(c.Id)) == 1, "one in hand, one burned");
        var all = pf.HandZone.Concat(pf.GraveyardZone).Concat(gf.Player2.DeckZone).Where(c => deckIds.Contains(c.Id)).Select(c => c.Id).ToList();
        Check(all.Count == 20 && all.Distinct().Count() == 20, "cards lost or duplicated: " + all.Count);

        // a full hand even after the spell (an extra card arrives while it resolves is impossible here, so: 10 cards and a
        // Droplet trigger fired directly) -> both burn
        var gb = DropletGame(20, false, 10);
        var pb = gb.Player1;
        var drop = ToBoard(pb, IlluciaContent.DropletOfInsanity);
        var got = IlluciaContent.StealCards(gb, pb, drop, 2, 3);
        Check(got.Count == 0 && gb.Player2.DeckZone.Count == 18 && pb.HandZone.Count == 10 && pb.GraveyardZone.Count >= 2, "full hand: both must burn");

        // cards that already cost less than 3, and an existing cost modifier: never below 0
        var cheap = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Cost == 1 && k.Power == null).OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var gc = DropletGame(0);
        var pc = gc.Player1;
        var c1 = Create(gc.Player2, cheap, gc.Player2.DeckZone);
        var c2 = Create(gc.Player2, BigMinion(5), gc.Player2.DeckZone);
        CostRules.AddModifier((Playable)c2, EffectOperator.SUB, 1);
        ToBoard(pc, IlluciaContent.DropletOfInsanity);
        var sc = CastAndSteal(gc, pc, ToHand(pc, SafeSpell), out before);
        Check(sc.Count == 2 && c1.Cost == 0 && c2.Cost >= 0 && c2.Cost <= Math.Max(0, c2.Card.Cost - 3), "costs " + c1.Cost + " / " + c2.Cost + " (printed " + c2.Card.Cost + ")");

        // the opponent's Signature Treasure in its deck can be stolen and played
        var gt = DropletGame(0);
        var treasure = Create(gt.Player2, TuralyonContent.FavoredRacer, gt.Player2.DeckZone);
        ToBoard(gt.Player1, IlluciaContent.DropletOfInsanity);
        CastAndSteal(gt, gt.Player1, ToHand(gt.Player1, SafeSpell), out before);
        Mana(gt.Player1, 10);
        Check(treasure.Zone == gt.Player1.HandZone && treasure.Cost == Math.Max(0, treasure.Card.Cost - 3)
            && gt.Player1.Options().OfType<PlayCardTask>().Any(o => o.Source == treasure), "treasure theft");

        // two Droplets: four cards
        var g2 = DropletGame(20);
        ToBoard(g2.Player1, IlluciaContent.DropletOfInsanity); ToBoard(g2.Player1, IlluciaContent.DropletOfInsanity);
        var s2 = CastAndSteal(g2, g2.Player1, ToHand(g2.Player1, SafeSpell), out before);
        Check(s2.Count == 4 && g2.Player2.DeckZone.Count == 16, "two Droplets: stole " + s2.Count);

        // silenced before the spell: nothing
        var gsil = DropletGame(20);
        var dsil = ToBoard(gsil.Player1, IlluciaContent.DropletOfInsanity);
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.SilenceTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), gsil, gsil.Player1, gsil.Player1.Hero, dsil);
        CastAndSteal(gsil, gsil.Player1, ToHand(gsil.Player1, SafeSpell), out before);
        Check(gsil.Player2.DeckZone.Count == 20, "a silenced Droplet stole");

        // the opponent's spell does not trigger my Droplet
        var gop = DropletGame(20);
        var dop = ToBoard(gop.Player1, IlluciaContent.DropletOfInsanity);
        int myDeck = gop.Player1.DeckZone.Count;
        EndTurn(gop);
        Mana(gop.Player2, 10);
        PlayFromHand(gop, gop.Player2, ToHand(gop.Player2, SafeSpell), null);
        Check(dop[DuelsSpellburst.Used] == 0 && gop.Player2.DeckZone.Count == 20 - 1 && gop.Player1.DeckZone.Count == myDeck, "the opponent's spell used my Spellburst");

        // AI ownership: the AI's Droplet steals from MY deck into the AI's hand
        var gai = IlluciaGame(IlluciaContent.ShadowMend, DistinctDeck(20), null);
        EndTurn(gai);
        var ai = gai.Player2; var me = gai.Player1;
        Mana(ai, 10);
        ToBoard(ai, IlluciaContent.DropletOfInsanity);
        int mine = me.DeckZone.Count;
        var aiStolen = CastAndSteal(gai, ai, ToHand(ai, SafeSpell), out before);
        Check(me.DeckZone.Count == mine - 2 && aiStolen.Count == 2 && aiStolen.All(c => c.Controller == ai && c.Cost == Math.Max(0, c.Card.Cost - 3)), "AI theft: my deck " + me.DeckZone.Count + " of " + mine);
        Mana(ai, 10);
        Check(ai.Options().OfType<PlayCardTask>().Any(o => aiStolen.Contains(o.Source)), "the AI cannot play the stolen cards");
        Check(Cards.FromId(aiStolen[0].Card.Id).Cost == aiStolen[0].Card.Cost, "a card definition changed");
    }

    // ---- run ---------------------------------------------------------------------------------------------------------

    static void IlluciaRun()
    {
        string folder = Work("illucia-run");
        var m = Manager(folder);
        m.NewRun(SeedOffering(IlluciaContent.Hero, 909));
        Check(m.Current.HeroOffer.Contains(IlluciaContent.Hero), "hero offer " + string.Join(",", m.Current.HeroOffer.ToArray()));
        m.ChooseHero(IlluciaContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "PRIEST" }), "classes " + string.Join(",", m.Current.HeroClasses.ToArray()));
        Check(m.Current.PowerOffer.Count == 3 && m.Current.PowerOffer.All(IlluciaContent.Powers.Contains), "power offer " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(IlluciaContent.MindTether);
        Check(m.Current.TreasureOffer.Count == 6 && m.Current.TreasureOffer.All(IlluciaContent.Treasures.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(IlluciaContent.DropletOfInsanity);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "PRIEST" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("PRIEST")), "a non-Priest card is eligible");
        var mageCard = m.Pool.EligibleSingles(new[] { "MAGE" }).First(c => c.Class == "MAGE").Id;
        Check(m.ValidateDeck(eligible.Take(14).Select(c => c.Id).Concat(new[] { mageCard }).ToList()).Count > 0, "a Mage card was accepted in Illucia's deck");
        var deck = AutoDeck(m, 909);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == IlluciaContent.Hero && setup.PlayerHeroPowerId == IlluciaContent.MindTether && setup.PlayerDeck.Contains(IlluciaContent.DropletOfInsanity)
            && setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Count(id => IlluciaContent.Treasures.Contains(id)) == 1, "setup");
        var others = MozakiContent.Treasures.Concat(MozakiContent.Powers).Concat(TuralyonContent.Treasures).Concat(StelinaContent.Treasures);
        Check(!setup.PlayerDeck.Any(others.Contains), "another hero's card in Illucia's match");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == IlluciaContent.Hero && g.Player1.HeroClass == CardClass.PRIEST && g.Player1.Hero.HeroPower.Card.Id == IlluciaContent.MindTether, "engine hero");
        Check(registry.ActivatePassiveHeroPowers(g) >= 1, "Mind Tether not switched on in a run match");
        var again = Reopen(folder);
        var st = again.LoadCurrent();
        Check(st.HeroCardId == IlluciaContent.Hero && st.HeroPowerId == IlluciaContent.MindTether && st.SignatureTreasureId == IlluciaContent.DropletOfInsanity && st.Deck.SequenceEqual(deck), "save/load");
    }
}
