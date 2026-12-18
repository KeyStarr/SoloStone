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

/// <summary>0.13: Archwitch Willow (Warlock): Demon Blood, Dark Arts, Forbidden Bargain (SoloStone custom), the six Signature
/// Treasures (Demonology 101 and Gift of the Old Gods SoloStone custom; Joras shared with Illucia), Temporary rules.</summary>
public static partial class DuelsTests
{
    static void RunWillowContentTests()
    {
        Run("hero: Archwitch Willow starts as a Warlock; Forbidden Bargain replaces Soulcial Studies (kept inactive); custom texts", TestWillowHero, WillowContent.Hero);
        Run("hero power: Demon Blood (a random Demon in hand +3/+2, kept when played; needs a Demon; both seats)", TestDemonBlood, WillowContent.DemonBlood);
        Run("hero power: Dark Arts (copies of up to 3 hand cards; the chosen one's hand card is really discarded, then draw; empty hand; Killmox)", TestDarkArts, WillowContent.DarkArts);
        Run("hero power: Forbidden Bargain (custom: Standard Warlock card <=3, costs 0, Temporary; expires unplayed; hand limit)", TestForbiddenBargain, WillowContent.ForbiddenBargain);
        Run("rule 0.13: in Duels a Temporary expiry is not a discard (no discard triggers, no count); normal games unchanged", TemporaryExpiryIsNotDiscard, null);
        Run("treasure: Gift of the Old Gods (custom: a Fel Beast; a second one only after PLAYING a Temporary card this turn)", TestGiftOfTheOldGods, WillowContent.GiftOfTheOldGods);
        Run("treasure: Demonology 101 (custom 0.13.1: destroy all; an Imp-formant into their deck for each minion destroyed, either side)", TestDemonology101, WillowContent.Demonology101);
        Run("treasure: Demonology 101 Imp-formants summon for the CASTER when drawn (Lifesteal, full board, multi-draw, AI)", TestImpFormantDraw, WillowContent.Demonology101);
        Run("treasure: Killmox (Rush, Lifesteal, +1/+1 per discard shown in hand/deck/board, a new Killmox when discarded; expiry not counted)", TestKillmox, WillowContent.Killmox);
        Run("treasure: Impish Aid (4/3 Demon; your summoned Demons +2/+2 incl. Fel Beasts and Imp-formants; not itself, not enemies)", TestImpishAid, WillowContent.ImpishAid);
        Run("treasure: Demonizer (Battlecry: @ Standard Demons to your hand, 2 less; improves during run; full hand)", TestDemonizer, WillowContent.Demonizer);
        Run("treasure: Joras Thuldoom works for Willow (shared with Illucia: copies when your Health changes on your turn)", TestJorasForWillow, IlluciaContent.JorasThuldoom);
    }

    static void RunWillowRunTests()
    {
        Run("heroes 0.13: a Willow run (Warlock deck rules, Forbidden Bargain offered and Soulcial Studies not, engine game, save/load)", WillowRun, null);
    }

    static Game WillowGame(string power, IList<string> deck = null) { return HeroGame(WillowContent.Hero, power, CardClass.WARLOCK, deck, null); }

    /// <summary>A Standard Demon minion card without a scripted effect (stats only).</summary>
    static string PlainDemon()
    {
        var c = DuelsGenerationPool.Query(CardType.MINION, -1, Race.DEMON).Where(k => k.Power == null && k.Cost <= 5 && k.Health >= 2)
            .OrderBy(k => k.Cost).ThenBy(k => k.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(c != null, "no plain Standard Demon");
        return c.Id;
    }

    static List<IPlayable> Temporaries(Controller p) { return p.HandZone.Where(TemporaryRules.IsTemporary).ToList(); }

    // ---- hero ----------------------------------------------------------------------------------------------------------

    static void TestWillowHero()
    {
        var hero = catalog.Hero(WillowContent.Hero);
        Check(hero.Powers.OrderBy(x => x).SequenceEqual(WillowContent.Powers.OrderBy(x => x)), "powers " + string.Join(",", hero.Powers.ToArray()));
        Check(hero.Powers.IndexOf(WillowContent.ForbiddenBargain) == 2 && hero.InactivePowers.SequenceEqual(new[] { WillowContent.SoulcialStudies }), "Soulcial Studies slot / inactive list");
        Check(catalog.Card(WillowContent.SoulcialStudies) != null && catalog.Card(WillowContent.SoulcialStudies).Name == "Soulcial Studies" && !registry.IsPlayable(WillowContent.SoulcialStudies),
            "Soulcial Studies must stay as unplayable historical data");
        Check(hero.Treasures.OrderBy(x => x).SequenceEqual(WillowContent.Treasures.OrderBy(x => x)), "treasures");
        Check(EnginePool.HeroClasses(catalog.Card(WillowContent.Hero)).SequenceEqual(new[] { "WARLOCK" }), "class");
        foreach (var power in WillowContent.Powers)
        {
            var g = WillowGame(power);
            Check(g.Player1.Hero.Card.Id == WillowContent.Hero && g.Player1.HeroClass == CardClass.WARLOCK && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
        Check(ContentRegistry.CustomNames[WillowContent.ForbiddenBargain] == "Forbidden Bargain" && ContentRegistry.CustomTexts[WillowContent.ForbiddenBargain] == WillowContent.ForbiddenBargainText
            && ContentRegistry.CustomTexts[WillowContent.Demonology101] == WillowContent.Demonology101Text && ContentRegistry.CustomTexts[WillowContent.GiftOfTheOldGods] == WillowContent.GiftText, "custom texts");
        Check(ContentRegistry.PowerReplacements[WillowContent.SoulcialStudies] == WillowContent.ForbiddenBargain, "power replacement map");
        Check(!ContentRegistry.CustomTexts.ContainsKey(WillowContent.DemonBlood) && !ContentRegistry.CustomTexts.ContainsKey(WillowContent.Killmox), "an authentic card has a custom text");
        var killmox = Cards.FromId(WillowContent.Killmox); var aid = Cards.FromId(WillowContent.ImpishAid); var demonizer = Cards.FromId(WillowContent.Demonizer);
        Check(killmox.Cost == 7 && killmox.ATK == 3 && killmox.Health == 3 && killmox.IsRace(Race.DEMON) && killmox.Rush && killmox.LifeSteal, "Killmox");
        Check(aid.Cost == 3 && aid.ATK == 4 && aid.Health == 3 && aid.IsRace(Race.DEMON), "Impish Aid");
        Check(demonizer.Cost == 5 && demonizer.ATK == 4 && demonizer.Health == 3 && demonizer.IsRace(Race.DEMON), "Demonizer");
        Check(Cards.FromId(WillowContent.Demonology101).Cost == 6 && Cards.FromId(WillowContent.GiftOfTheOldGods).Cost == 3 && Cards.FromId(WillowContent.ForbiddenBargain).Cost == 2
            && Cards.FromId(WillowContent.DemonBlood).Cost == 1 && Cards.FromId(WillowContent.DarkArts).Cost == 1, "costs");
    }

    // ---- Hero Powers ---------------------------------------------------------------------------------------------------

    static void TestDemonBlood()
    {
        string demon = PlainDemon();
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI " : "";
            var g = PowerGame(WillowContent.Hero, WillowContent.DemonBlood, CardClass.WARLOCK, ai, true);
            var me = g.CurrentPlayer;
            foreach (var c in me.HandZone.ToList()) me.HandZone.Remove(c);
            Check(!me.Options().OfType<HeroPowerTask>().Any(), seat + "usable with no Demon in hand");
            var other = ToHand(me, filler);
            var d = ToHand(me, demon);
            int a = d.Card.ATK, h = d.Card.Health;
            int mark = g.PowerHistory.Full.Count;
            UsePower(g, me, null);
            var m = d as Minion;
            Check(m.AttackDamage == a + 3 && m.Health == h + 2 && ((Minion)other).AttackDamage == other.Card.ATK, seat + "in hand " + m.AttackDamage + "/" + m.Health);
            var sub = Rows(g, mark).OfType<PowerHistorySubSpellStart>().FirstOrDefault(x => x.SpellPrefabGuid == DuelsFx.ShadowHandBuff);
            Check(sub != null && sub.Targets.SequenceEqual(new[] { d.Id }), seat + "hand buff effect on the Demon");
            NextOwnTurn(g);
            UsePower(g, me, null);
            Check(m.AttackDamage == a + 6 && m.Health == h + 4, seat + "twice: " + m.AttackDamage + "/" + m.Health);
            PlayFromHand(g, me, d, null);
            Check(m.Zone == me.BoardZone && m.AttackDamage == a + 6 && m.Health == h + 4, seat + "on the board " + m.AttackDamage + "/" + m.Health);
        }
    }

    static IPlayable[] ChoiceEntities(Game g, Controller p)
    {
        Check(p.Choice != null, "no choice");
        return p.Choice.Choices.Select(id => g.IdEntityDic[id]).ToArray();
    }

    /// <summary>Answers the pending choice with its option number 'index' (the engine's decision API, as SoloStone does).</summary>
    static void AnswerChoice(Game g, int index)
    {
        var d = g.GetPendingDecisions().First(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
        string error;
        Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, new[] { d.Options[index].OptionId }), out error), "answer: " + error);
    }

    static void TestDarkArts()
    {
        foreach (int handSize in new[] { 5, 2 })
        {
            for (int pickIndex = 0; pickIndex < Math.Min(3, handSize); pickIndex++)
            {
                var g = PowerGame(WillowContent.Hero, WillowContent.DarkArts, CardClass.WARLOCK, false, true, Enumerable.Repeat(filler, 20).ToList());
                var p = g.Player1;
                foreach (var c in p.HandZone.ToList()) p.HandZone.Remove(c);
                var cards = Enumerable.Range(0, handSize).Select(i => ToHand(p, i % 2 == 0 ? filler : CheapSpell(1))).ToList();
                int deck = p.DeckZone.Count;
                UsePower(g, p, null);
                var offered = ChoiceEntities(g, p);
                string what = handSize + " cards, option " + pickIndex + ": ";
                // 0.13.1: the offers are COPIES (the client cannot pick a card in hand), each naming a distinct hand card
                var originals = offered.Select(o => o[WillowContent.DarkArtsOriginal]).ToList();
                Check(offered.Length == Math.Min(3, handSize) && offered.All(o => !cards.Contains(o) && o.Zone != p.HandZone)
                    && originals.All(id => cards.Any(c => c.Id == id)) && originals.Distinct().Count() == originals.Count
                    && offered.All(o => o.Card.Id == g.IdEntityDic[o[WillowContent.DarkArtsOriginal]].Card.Id),
                    what + "offered " + offered.Length + " copies of hand cards");
                var expected = g.IdEntityDic[originals[pickIndex]];
                AnswerChoice(g, pickIndex);
                Check(expected.Zone == p.GraveyardZone && p.DiscardedEntities.SequenceEqual(new[] { expected.Id }), what + "discarded " + string.Join(",", p.DiscardedEntities.Select(x => x.ToString()).ToArray()) + " expected " + expected.Id);
                Check(cards.Count(c => c.Zone == p.HandZone) == handSize - 1 && p.HandZone.Count == handSize && p.DeckZone.Count == deck - 1 && p.Choice == null,
                    what + "hand " + p.HandZone.Count + ", deck " + p.DeckZone.Count);
                Check(!p.HandZone.Any(c => offered.Contains(c)) && !p.BoardZone.Any(m => offered.Contains(m)), what + "a choice copy reached the hand or board");
            }
        }
        // empty hand: just the draw
        var ge = WillowGame(WillowContent.DarkArts);
        var pe = ge.Player1;
        foreach (var c in pe.HandZone.ToList()) pe.HandZone.Remove(c);
        UsePower(ge, pe, null);
        Check(pe.HandZone.Count == 1 && pe.Choice == null && pe.DiscardedEntities.Count == 0, "empty hand: hand " + pe.HandZone.Count);
        // Killmox discarded by Dark Arts: counted, a Killmox is back in hand (with the +1/+1), then the draw
        var gk = WillowGame(WillowContent.DarkArts);
        var pk = gk.Player1;
        foreach (var c in pk.HandZone.ToList()) pk.HandZone.Remove(c);
        var killmox = ToHand(pk, WillowContent.Killmox);
        UsePower(gk, pk, null);
        AnswerAnyChoice(gk);
        var back = pk.HandZone.FirstOrDefault(c => c.Card.Id == WillowContent.Killmox) as Minion;
        Check(killmox.Zone == pk.GraveyardZone && back != null && pk.NumDiscardedThisGame == 1 && pk.HandZone.Count == 2 && back.AttackDamage == 4 && back.Health == 4,
            "Killmox: back " + (back == null ? "none" : back.AttackDamage + "/" + back.Health) + ", discards " + pk.NumDiscardedThisGame + ", hand " + pk.HandZone.Count);
        // full hand: discard one, draw one
        var gf = WillowGame(WillowContent.DarkArts);
        var pf = gf.Player1;
        while (pf.HandZone.Count < 10) ToHand(pf, filler);
        UsePower(gf, pf, null);
        AnswerAnyChoice(gf);
        Check(pf.HandZone.Count == 10 && pf.NumDiscardedThisGame == 1, "full hand " + pf.HandZone.Count);
    }

    static void TestForbiddenBargain()
    {
        var standard = new HashSet<string>(SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds, StringComparer.Ordinal);
        var pool = WillowContent.BargainPool();
        Check(pool.Count > 10 && pool.All(k => k.Class == CardClass.WARLOCK && k.Cost <= 3 && k.Collectible && k.Implemented && standard.Contains(k.Id) && !k.Id.StartsWith("PVPDR")),
            "pool " + pool.Count);
        Console.WriteLine("     Forbidden Bargain pool: " + pool.Count + " Warlock cards (" + string.Join(", ", pool.GroupBy(k => k.Type).Select(x => x.Key + " " + x.Count()).ToArray()) + ")");
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI " : "";
            var g = PowerGame(WillowContent.Hero, WillowContent.ForbiddenBargain, CardClass.WARLOCK, ai, true);
            var me = g.CurrentPlayer;
            int mana = me.RemainingMana;
            int mark = g.PowerHistory.Full.Count;
            UsePower(g, me, null);
            Check(me.UsedMana == 2 || me.RemainingMana == 10 - 2, seat + "cost 2 (used " + me.UsedMana + ")");
            var temp = Temporaries(me);
            Check(temp.Count == 1, seat + "temporary cards " + temp.Count);
            var card = temp[0];
            Check(pool.Any(k => k.Id == card.Card.Id) && card.Cost == 0 && card.Card.Cost <= 3 && card.AppliedEnchantments.Any(e => e.Card.Id == WillowContent.CostZero) && card.AppliedEnchantments.Any(e => e.Card.Id == "GBL_999e"),
                seat + card.Card.Id + " cost " + card.Cost + " enchantments " + string.Join(",", card.AppliedEnchantments.Select(e => e.Card.Id).ToArray()));
            var rows = Rows(g, mark);
            // the client learns TEMPORARY from the card's own rows (entity tags or the whitelisted TAG_CHANGE)
            bool tempRow = rows.OfType<PowerHistoryTagChange>().Any(x => x.EntityId == card.Id && x.Tag == TemporaryRules.Temporary && x.Value == 1)
                || rows.OfType<PowerHistoryFullEntity>().Any(f => f.Entity.Id == card.Id && f.Entity.Tags.ContainsKey(TemporaryRules.Temporary) && f.Entity.Tags[TemporaryRules.Temporary] == 1)
                || rows.OfType<PowerHistoryShowEntity>().Any(f => f.Entity.Id == card.Id && f.Entity.Tags.ContainsKey(TemporaryRules.Temporary) && f.Entity.Tags[TemporaryRules.Temporary] == 1);
            Check(tempRow, seat + "no TEMPORARY row for the client");
            Check(rows.OfType<PowerHistoryTagChange>().Any(t => t.EntityId == card.Id && t.Tag == GameTag.COST && t.Value == 0), seat + "no COST 0 row for the client");
            Check(rows.OfType<PowerHistorySubSpellStart>().Any(x => x.SpellPrefabGuid == DuelsFx.ShadowSpawnToHand && x.Source == me.Hero.HeroPower.Id), seat + "spawn-to-hand effect");
            // not played: it expires at the end of this turn; not a discard
            EndTurn(g);
            Check(card.Zone != me.HandZone && me.NumDiscardedThisGame == 0, seat + "expiry: zone " + card.Zone + ", discards " + me.NumDiscardedThisGame);
            // next own turn: a new one, played for 0 -> resolves normally, never expires
            EndTurn(g);
            Mana(me, 10);
            UsePower(g, me, null);
            var c2 = Temporaries(me).Single();
            int before = me.RemainingMana;
            var option = me.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == c2);
            if (option != null)
            {
                Process(g, option);
                if (me.Choice != null) AnswerAnyChoice(g);
                Check(me.RemainingMana == before && c2.Zone != me.HandZone, seat + "played for 0: mana " + before + " -> " + me.RemainingMana);
            }
        }
        // hand limit: not usable with a full hand
        var gh = WillowGame(WillowContent.ForbiddenBargain);
        while (gh.Player1.HandZone.Count < 10) ToHand(gh.Player1, filler);
        Check(!gh.Player1.Options().OfType<HeroPowerTask>().Any(), "usable with a full hand");
        // replaced after use: the card still expires; the new power works
        var gr = WillowGame(WillowContent.ForbiddenBargain);
        UsePower(gr, gr.Player1, null);
        var tr = Temporaries(gr.Player1).Single();
        ReplacePower(gr, gr.Player1, WillowContent.DemonBlood);
        EndTurn(gr);
        Check(tr.Zone != gr.Player1.HandZone, "replaced power: the Temporary card did not expire");
    }

    static void TemporaryExpiryIsNotDiscard()
    {
        // a Silverware Golem (engine: "If you discard this minion, summon it") made Temporary: expiry must not summon it in Duels
        var g = WillowGame(WillowContent.DemonBlood);
        var p = g.Player1;
        var golem = ToHand(p, "KAR_205");
        TemporaryRules.Make(golem);
        var killmox = ToBoard(p, WillowContent.Killmox);
        int atk = killmox.AttackDamage;
        EndTurn(g);
        Check(golem.Zone != p.HandZone && !p.BoardZone.Any(m => m.Card.Id == "KAR_205") && p.NumDiscardedThisGame == 0 && killmox.AttackDamage == atk,
            "Duels expiry: board " + string.Join(",", p.BoardZone.Select(m => m.Card.Id).ToArray()) + ", discards " + p.NumDiscardedThisGame + ", Killmox " + killmox.AttackDamage);
        // a real discard still counts and triggers
        EndTurn(g);
        var golem2 = ToHand(p, "KAR_205");
        Generic.DiscardBlock(p, golem2);
        g.DeathProcessingAndAuraUpdate();
        Check(p.NumDiscardedThisGame == 1 && p.BoardZone.Any(m => m.Card.Id == "KAR_205"), "a real discard: discards " + p.NumDiscardedThisGame);
        // a normal (non-Duels) SoloStone game keeps the engine's behaviour
        var config = new GameConfig { Player1HeroClass = CardClass.WARLOCK, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = MatchConfigurator.Cards(Enumerable.Repeat(filler, 20)), Player2Deck = MatchConfigurator.Cards(Enumerable.Repeat(filler, 20)),
            FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = false, Logging = false, RandomSeed = 3 };
        var n = new Game(config); n.StartGame();
        Check(!DuelsTemporary.IsDuels(n) && DuelsTemporary.IsDuels(g), "Duels match detection");
        var t = ToHand(n.Player1, filler);
        TemporaryRules.Make(t);
        EndTurn(n);
        Check(t.Zone != n.Player1.HandZone && n.Player1.NumDiscardedThisGame == 1, "normal game: the engine counts the expiry (" + n.Player1.NumDiscardedThisGame + ")");
    }

    // ---- Signature Treasures ---------------------------------------------------------------------------------------------

    static List<Minion> FelBeastsOn(Controller p) { return p.BoardZone.Where(m => WillowContent.FelBeasts.Contains(m.Card.Id)).ToList(); }

    static void TestGiftOfTheOldGods()
    {
        // the three tokens and their keywords
        var scream = Cards.FromId("TLC_446t2"); var raptor = Cards.FromId("TLC_446t3"); var horn = Cards.FromId("TLC_446t4");
        Check(scream.Implemented && scream.Rush && scream.LifeSteal && raptor.Implemented && raptor.Charge && horn.Implemented && horn.Taunt && horn[GameTag.REBORN] == 1,
            "Fel Beast keywords");
        Check(WillowContent.FelBeasts.Length == 3, "pool size");
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI " : "";
            // nothing Temporary played: one
            var g = PowerGame(WillowContent.Hero, WillowContent.ForbiddenBargain, CardClass.WARLOCK, ai, true);
            var me = g.CurrentPlayer;
            PlayFromHand(g, me, ToHand(me, WillowContent.GiftOfTheOldGods), null);
            Check(FelBeastsOn(me).Count == 1, seat + "no Temporary played: " + FelBeastsOn(me).Count);
            // a Temporary card GENERATED but not played: still one
            UsePower(g, me, null);
            PlayFromHand(g, me, ToHand(me, WillowContent.GiftOfTheOldGods), null);
            Check(FelBeastsOn(me).Count == 2, seat + "generated only: total " + FelBeastsOn(me).Count);
            // a Temporary card played this turn: two
            foreach (var m in me.BoardZone.ToList()) me.BoardZone.Remove(m);
            var temp = ToHand(me, filler);
            TemporaryRules.Make(temp);
            PlayFromHand(g, me, temp, null);
            PlayFromHand(g, me, ToHand(me, WillowContent.GiftOfTheOldGods), null);
            Check(FelBeastsOn(me).Count == 2, seat + "one Temporary played: " + FelBeastsOn(me).Count);
            // several played: still two
            var t2 = ToHand(me, filler); TemporaryRules.Make(t2); PlayFromHand(g, me, t2, null);
            foreach (var m in me.BoardZone.ToList()) me.BoardZone.Remove(m);
            PlayFromHand(g, me, ToHand(me, WillowContent.GiftOfTheOldGods), null);
            Check(FelBeastsOn(me).Count == 2, seat + "two Temporary played: " + FelBeastsOn(me).Count);
            // next turn: the earlier plays no longer count
            NextOwnTurn(g);
            Mana(me, 10);
            foreach (var m in me.BoardZone.ToList()) me.BoardZone.Remove(m);
            PlayFromHand(g, me, ToHand(me, WillowContent.GiftOfTheOldGods), null);
            Check(FelBeastsOn(me).Count == 1, seat + "next turn: " + FelBeastsOn(me).Count);
        }
        // one free slot: one; full board: none, no stray entity
        var gs = WillowGame(WillowContent.DemonBlood);
        var ps = gs.Player1;
        var ts = ToHand(ps, filler); TemporaryRules.Make(ts); PlayFromHand(gs, ps, ts, null);
        while (ps.BoardZone.Count < 6) ToBoard(ps, filler);
        PlayFromHand(gs, ps, ToHand(ps, WillowContent.GiftOfTheOldGods), null);
        Check(ps.BoardZone.Count == 7 && FelBeastsOn(ps).Count == 1, "one slot: " + FelBeastsOn(ps).Count);
        int ents = gs.IdEntityDic.Count;
        PlayFromHand(gs, ps, ToHand(ps, WillowContent.GiftOfTheOldGods), null);
        Check(ps.BoardZone.Count == 7 && gs.IdEntityDic.Values.Count(e => e.Card != null && WillowContent.FelBeasts.Contains(e.Card.Id)) == 1, "full board created a Fel Beast");
        // keywords on the summoned entities
        var gk = WillowGame(WillowContent.DemonBlood);
        var seen = new HashSet<string>();
        for (int i = 0; i < 30 && seen.Count < 3; i++)
        {
            foreach (var m in gk.Player1.BoardZone.ToList()) gk.Player1.BoardZone.Remove(m);
            PlayFromHand(gk, gk.Player1, ToHand(gk.Player1, WillowContent.GiftOfTheOldGods), null);
            var b = FelBeastsOn(gk.Player1).Single();
            seen.Add(b.Card.Id);
            if (b.Card.Id == "TLC_446t2") Check(b.IsRush && b.HasLifeSteal && gk.Player1.Options().OfType<MinionAttackTask>().All(o => o.Source != b || o.Target is Minion), "Felscreamer Rush/Lifesteal");
            if (b.Card.Id == "TLC_446t3") Check(b.HasCharge && !b.IsExhausted, "Felraptor Charge");
            if (b.Card.Id == "TLC_446t4") Check(b.HasTaunt && b[GameTag.REBORN] == 1, "Felhorn Taunt/Reborn");
        }
        Check(seen.Count == 3, "only " + seen.Count + " Fel Beast kinds in 30 casts");
    }

    static void TestDemonology101()
    {
        Check(WillowContent.Demonology101Text.Contains("for each minion destroyed"), "text");
        // 0.13.1: one Imp-formant per destroyed minion of EITHER side
        foreach (var kv in new[] { new[] { 0, 0 }, new[] { 0, 2 }, new[] { 1, 0 }, new[] { 2, 3 }, new[] { 4, 0 }, new[] { 7, 7 } })
        {
            var g = PowerGame(WillowContent.Hero, WillowContent.DemonBlood, CardClass.WARLOCK, false, true);
            var p = g.Player1; var op = g.Player2;
            for (int i = 0; i < kv[0]; i++) ToBoard(op, filler);
            for (int i = 0; i < kv[1]; i++) ToBoard(p, filler);
            int deck = op.DeckZone.Count, myDeck = p.DeckZone.Count, expected = kv[0] + kv[1];
            int mark = g.PowerHistory.Full.Count;
            PlayFromHand(g, p, ToHand(p, WillowContent.Demonology101), null);
            string what = kv[0] + " enemy + " + kv[1] + " friendly: ";
            Check(p.BoardZone.Count == 0 && op.BoardZone.Count == 0, what + "boards " + p.BoardZone.Count + "/" + op.BoardZone.Count);
            int imps = op.DeckZone.Count(c => c.Card.Id == WillowContent.ImpFormant);
            Check(imps == expected && op.DeckZone.Count == deck + expected && p.DeckZone.Count == myDeck, what + imps + " Imp-formants (expected " + expected + ")");
            Check(op.DeckZone.Where(c => c.Card.Id == WillowContent.ImpFormant).All(c => c.Controller == op), "Imp-formants belong to the opponent's deck");
            var rows = Rows(g, mark).OfType<PowerHistorySubSpellStart>().ToList();
            Check(rows.Any(x => x.SpellPrefabGuid == DuelsFx.ShadowFireFloodBothSides) && (expected == 0 || rows.Any(x => x.SpellPrefabGuid == DuelsFx.SpawnToDeck)), what + "effects");
        }
        // Deathrattle summons after the spell never count and stay
        var gd = WillowGame(WillowContent.DemonBlood);
        ToBoard(gd.Player2, HarvestGolem); ToBoard(gd.Player2, HarvestGolem); ToBoard(gd.Player2, HarvestGolem);
        PlayFromHand(gd, gd.Player1, ToHand(gd.Player1, WillowContent.Demonology101), null);
        Check(gd.Player2.BoardZone.Count == 3 && gd.Player2.BoardZone.All(m => m.Card.Id != HarvestGolem) && gd.Player2.DeckZone.Count(c => c.Card.Id == WillowContent.ImpFormant) == 3,
            "Harvest Golems: board " + gd.Player2.BoardZone.Count + ", imps " + gd.Player2.DeckZone.Count(c => c.Card.Id == WillowContent.ImpFormant));
        // Divine Shield does not stop Destroy
        var gs = WillowGame(WillowContent.DemonBlood);
        var shield = ToBoard(gs.Player2, filler); shield[GameTag.DIVINE_SHIELD] = 1;
        PlayFromHand(gs, gs.Player1, ToHand(gs.Player1, WillowContent.Demonology101), null);
        Check(gs.Player2.BoardZone.Count == 0 && gs.Player2.DeckZone.Count(c => c.Card.Id == WillowContent.ImpFormant) == 1, "Divine Shield");
        // empty opponent deck; two casts
        var ge = WillowGame(WillowContent.DemonBlood);
        foreach (var c in ge.Player2.DeckZone.ToList()) ge.Player2.DeckZone.Remove(c);
        for (int i = 0; i < 2; i++) ToBoard(ge.Player2, filler);
        PlayFromHand(ge, ge.Player1, ToHand(ge.Player1, WillowContent.Demonology101), null);
        ToBoard(ge.Player2, filler);
        PlayFromHand(ge, ge.Player1, ToHand(ge.Player1, WillowContent.Demonology101), null);
        Check(ge.Player2.DeckZone.Count == 3 && ge.Player2.DeckZone.All(c => c.Card.Id == WillowContent.ImpFormant), "empty deck + two casts: " + ge.Player2.DeckZone.Count);
        // the AI casting it: Imp-formants go into MY deck
        var ga = PowerGame(WillowContent.Hero, WillowContent.DemonBlood, CardClass.WARLOCK, true, true);
        var ai = ga.CurrentPlayer;
        for (int i = 0; i < 2; i++) ToBoard(ai.Opponent, filler);
        PlayFromHand(ga, ai, ToHand(ai, WillowContent.Demonology101), null);
        Check(ai.Opponent.DeckZone.Count(c => c.Card.Id == WillowContent.ImpFormant) == 2 && ai.DeckZone.All(c => c.Card.Id != WillowContent.ImpFormant), "AI cast");
    }

    static void TestImpFormantDraw()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI caster: " : "player caster: ";
            var g = PowerGame(WillowContent.Hero, WillowContent.DemonBlood, CardClass.WARLOCK, ai, true);
            var caster = g.CurrentPlayer; var victim = caster.Opponent;
            foreach (var c in victim.DeckZone.ToList()) victim.DeckZone.Remove(c);
            foreach (var c in victim.HandZone.ToList()) victim.HandZone.Remove(c);
            for (int i = 0; i < 3; i++) Create(victim, filler, victim.DeckZone);
            for (int i = 0; i < 2; i++) ToBoard(victim, filler);
            PlayFromHand(g, caster, ToHand(caster, WillowContent.Demonology101), null);   // 2 Imp-formants
            g.DeathProcessingAndAuraUpdate();
            Check(victim.DeckZone.Count == 5, seat + "deck " + victim.DeckZone.Count);
            // the victim draws its whole deck (multi-card draws)
            for (int i = 0; i < 3; i++) { TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DrawTask(2), g, victim, victim.Hero, null); g.DeathProcessingAndAuraUpdate(); }
            var imps = caster.BoardZone.Where(m => m.Card.Id == WillowContent.ImpFormant).ToList();
            Check(imps.Count == 2 && imps.All(m => m.Controller == caster && m.HasLifeSteal && m.AttackDamage == 3 && m.Health == 3), seat + "caster's board Imp-formants " + imps.Count);
            Check(!victim.HandZone.Any(c => c.Card.Id == WillowContent.ImpFormant) && !victim.BoardZone.Any(m => m.Card.Id == WillowContent.ImpFormant), seat + "an Imp-formant reached the victim");
            Check(victim.HandZone.Count == 3, seat + "victim hand " + victim.HandZone.Count + " (the 3 other cards; each Imp-formant draws a replacement)");
        }
        // caster's board full: no Imp-formant is summoned, nothing invalid is left in a hand or on a board
        var gf = WillowGame(WillowContent.DemonBlood);
        var cf = gf.Player1; var vf = gf.Player2;
        for (int i = 0; i < 2; i++) ToBoard(vf, filler);
        PlayFromHand(gf, cf, ToHand(cf, WillowContent.Demonology101), null);
        gf.DeathProcessingAndAuraUpdate();
        while (cf.BoardZone.Count < 7) ToBoard(cf, filler);
        for (int i = 0; i < 25 && vf.DeckZone.Any(c => c.Card.Id == WillowContent.ImpFormant); i++) { TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DrawTask(), gf, vf, vf.Hero, null); gf.DeathProcessingAndAuraUpdate(); }
        Check(cf.BoardZone.Count == 7 && !cf.BoardZone.Any(m => m.Card.Id == WillowContent.ImpFormant) && !vf.HandZone.Any(c => c.Card.Id == WillowContent.ImpFormant), "full caster board");
    }

    static void TestKillmox()
    {
        var g = WillowGame(WillowContent.DemonBlood);
        var p = g.Player1;
        // 0.13.1: the bonus is shown IN HAND and in the deck too (Unstoppable enchantment), and kept when played
        var inHand = (Minion)ToHand(p, WillowContent.Killmox);
        var inDeck = (Minion)Create(p, WillowContent.Killmox, p.DeckZone);
        Check(inHand.AttackDamage == 3 && inHand.Health == 3, "base in hand " + inHand.AttackDamage + "/" + inHand.Health);
        for (int i = 0; i < 2; i++) { Generic.DiscardBlock(p, ToHand(p, filler)); g.DeathProcessingAndAuraUpdate(); }
        Check(inHand.AttackDamage == 5 && inHand.Health == 5 && inDeck.AttackDamage == 5 && inDeck.Health == 5, "after 2 discards: hand " + inHand.AttackDamage + "/" + inHand.Health + ", deck " + inDeck.AttackDamage + "/" + inDeck.Health);
        var k = (Minion)PlayFromHand(g, p, inHand, null);
        Check(k.AttackDamage == 5 && k.Health == 5 && k.IsRush && k.HasLifeSteal, "played " + k.AttackDamage + "/" + k.Health);
        Generic.DiscardBlock(p, ToHand(p, filler)); g.DeathProcessingAndAuraUpdate();
        Check(k.AttackDamage == 6 && k.Health == 6, "on the board after a third discard " + k.AttackDamage + "/" + k.Health);
        // Lifesteal: attacking heals my hero
        p.Hero.Damage = 10;
        var foe = ToBoard(g.Player2, filler);
        Process(g, p.Options().OfType<MinionAttackTask>().First(o => o.Source == k && o.Target == foe));
        Check(p.Hero.Damage == 10 - 6, "Lifesteal: damage " + p.Hero.Damage);
        // a Temporary expiry is not counted
        var t = ToHand(p, filler); TemporaryRules.Make(t);
        EndTurn(g); EndTurn(g);
        Check(k.AttackDamage == 6 && p.NumDiscardedThisGame == 3, "after an expiry " + k.AttackDamage + " / discards " + p.NumDiscardedThisGame);
        // discarded from hand: a Killmox comes back to the hand (new card, visible to the client) with the current bonus
        var k2 = ToHand(p, WillowContent.Killmox);
        Generic.DiscardBlock(p, k2); g.DeathProcessingAndAuraUpdate();
        var back = p.HandZone.FirstOrDefault(c => c.Card.Id == WillowContent.Killmox) as Minion;
        Check(k2.Zone == p.GraveyardZone && back != null && p.NumDiscardedThisGame == 4 && back.AttackDamage == 7 && back.Health == 7,
            "discarded Killmox: back " + (back == null ? "none" : back.AttackDamage + "/" + back.Health));
        Generic.DiscardBlock(p, back); g.DeathProcessingAndAuraUpdate();
        var again = p.HandZone.FirstOrDefault(c => c.Card.Id == WillowContent.Killmox) as Minion;
        Check(again != null && again != back && p.NumDiscardedThisGame == 5 && again.AttackDamage == 8, "discarded twice: " + (again == null ? "none" : again.AttackDamage.ToString()));
        Mana(p, 10);
        PlayFromHand(g, p, again, null);
        Check(again.AttackDamage == 8 && again.Health == 8, "played after 5 discards " + again.AttackDamage + "/" + again.Health);
        // the returned card comes with a spawn-to-hand effect and a FULL_ENTITY for the client (0.13 left the client a card it never showed)
        var gh = PowerGame(WillowContent.Hero, WillowContent.DemonBlood, CardClass.WARLOCK, false, true);
        var ph = gh.Player1;
        var k3 = ToHand(ph, WillowContent.Killmox);
        int m0 = gh.PowerHistory.Full.Count;
        Generic.DiscardBlock(ph, ToHand(ph, filler)); gh.DeathProcessingAndAuraUpdate();
        var r0 = Rows(gh, m0);
        Check(r0.OfType<PowerHistoryTagChange>().Any(x => x.EntityId == k3.Id && x.Tag == GameTag.ATK && x.Value == 4)
            && r0.OfType<PowerHistoryTagChange>().Any(x => x.EntityId == k3.Id && x.Tag == GameTag.HEALTH && x.Value == 4),
            "the client gets no ATK 4 row / Unstoppable enchantment for the Killmox in hand: " + string.Join(" ", r0.Select(x => x is PowerHistoryTagChange ? "TAG " + ((PowerHistoryTagChange)x).EntityId + ":" + ((PowerHistoryTagChange)x).Tag + "=" + ((PowerHistoryTagChange)x).Value : x is PowerHistoryFullEntity ? "FULL " + ((PowerHistoryFullEntity)x).Entity.Id + "(" + ((PowerHistoryFullEntity)x).Entity.Name + ")" + (((PowerHistoryFullEntity)x).Entity.Tags.ContainsKey(GameTag.ATTACHED) ? "@" + ((PowerHistoryFullEntity)x).Entity.Tags[GameTag.ATTACHED] : "") : x.GetType().Name).Where(x => x.Contains(k3.Id.ToString()) || x.StartsWith("FULL")).ToArray()) + " (k3=" + k3.Id + ")");
        int mark = gh.PowerHistory.Full.Count;
        Generic.DiscardBlock(ph, k3); gh.DeathProcessingAndAuraUpdate();
        var k4 = ph.HandZone.First(c => c.Card.Id == WillowContent.Killmox);
        var rows = Rows(gh, mark);
        Check(rows.OfType<PowerHistoryFullEntity>().Any(f => f.Entity.Id == k4.Id) && rows.OfType<PowerHistorySubSpellStart>().Any(x => x.SpellPrefabGuid == DuelsFx.ShadowSpawnToHand),
            "the returned Killmox has no FULL_ENTITY / spawn-to-hand row");
        // from a full hand: the discard frees its own slot, so it always comes back
        var gf = WillowGame(WillowContent.DemonBlood);
        var pf = gf.Player1;
        while (pf.HandZone.Count < 9) ToHand(pf, filler);
        var k5 = ToHand(pf, WillowContent.Killmox);
        Generic.DiscardBlock(pf, k5); gf.DeathProcessingAndAuraUpdate();
        Check(pf.HandZone.Count(c => c.Card.Id == WillowContent.Killmox) == 1 && pf.HandZone.Count == 10, "from a full hand: hand " + pf.HandZone.Count);
    }

    static void TestImpishAid()
    {
        string demon = PlainDemon();
        var g = WillowGame(WillowContent.DemonBlood);
        var p = g.Player1;
        var aid = (Minion)PlayFromHand(g, p, ToHand(p, WillowContent.ImpishAid), null);
        Check(aid.AttackDamage == 4 && aid.Health == 3, "Impish Aid buffed itself: " + aid.AttackDamage + "/" + aid.Health);
        var d = ToBoard(p, demon);
        g.DeathProcessingAndAuraUpdate();   // the engine's summon step: "whenever you summon" triggers resolve here
        Check(d.AttackDamage == d.Card.ATK + 2 && d.Health == d.Card.Health + 2, "summoned Demon " + d.AttackDamage + "/" + d.Health);
        var played = (Minion)PlayFromHand(g, p, ToHand(p, demon), null);
        Check(played.AttackDamage == played.Card.ATK + 2, "played Demon " + played.AttackDamage);
        var other = ToBoard(p, filler);
        var enemy = ToBoard(g.Player2, demon);
        g.DeathProcessingAndAuraUpdate();
        Check(other.AttackDamage == other.Card.ATK && enemy.AttackDamage == enemy.Card.ATK, "non-Demon or enemy Demon buffed");
        var fel = ToBoard(p, "TLC_446t2");
        g.DeathProcessingAndAuraUpdate();
        Check(WillowContent.FelBeasts.All(id => Cards.FromId(id).IsRace(Race.DEMON) && Cards.FromId(id).IsRace(Race.BEAST)), "Fel Beasts are Beast + Demon");
        Check(fel.AttackDamage == fel.Card.ATK + 2 && fel.Health == fel.Card.Health + 2, "a Fel Beast (Beast + Demon) was not buffed: " + fel.AttackDamage + "/" + fel.Health);
        // two Impish Aids: +4/+4
        PlayFromHand(g, p, ToHand(p, WillowContent.ImpishAid), null);
        foreach (var m in p.BoardZone.Where(m => m.Card.Id != WillowContent.ImpishAid).ToList()) p.BoardZone.Remove(m);
        var d2 = ToBoard(p, demon);
        g.DeathProcessingAndAuraUpdate();
        Check(d2.AttackDamage == d2.Card.ATK + 4, "two Impish Aids: " + d2.AttackDamage);
        // an Imp-formant summoned for me when the opponent draws it
        var gi = WillowGame(WillowContent.DemonBlood);
        var pi = gi.Player1; var vi = gi.Player2;
        foreach (var c in vi.DeckZone.ToList()) vi.DeckZone.Remove(c);
        Create(vi, WillowContent.ImpFormant, vi.DeckZone);
        Create(vi, filler, vi.DeckZone);
        PlayFromHand(gi, pi, ToHand(pi, WillowContent.ImpishAid), null);
        int top = vi.DeckZone.Count;
        for (int i = 0; i < 2; i++) { TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DrawTask(), gi, vi, vi.Hero, null); gi.DeathProcessingAndAuraUpdate(); }
        var imp = pi.BoardZone.FirstOrDefault(m => m.Card.Id == WillowContent.ImpFormant);
        Check(imp != null && imp.AttackDamage == 5 && imp.Health == 5, "Imp-formant with Impish Aid: " + (imp == null ? "none" : imp.AttackDamage + "/" + imp.Health));
    }

    static void TestDemonizer()
    {
        Check(registry.Upgrades.Improves(WillowContent.Demonizer), "not improving");
        foreach (int stage in new[] { 1, 2, 3 })
        {
            var g = WillowGame(WillowContent.DemonBlood);
            var p = g.Player1;
            foreach (var c in p.HandZone.ToList()) p.HandZone.Remove(c);
            var dz = ToHand(p, WillowContent.Demonizer);
            dz[GameTag.TAG_SCRIPT_DATA_NUM_1] = stage;
            PlayFromHand(g, p, dz, null);
            var added = p.HandZone.ToList();
            Check(added.Count == stage && added.All(c => c.Card.IsRace(Race.DEMON) && c.Card.Type == CardType.MINION && DuelsGenerationPool.Ineligible(c.Card) == null
                && c.Cost == Math.Max(0, c.Card.Cost - 2)),
                "stage " + stage + ": " + string.Join(",", added.Select(c => c.Card.Id + "(" + c.Card.Cost + "->" + c.Cost + ")").ToArray()));
        }
        var gf = WillowGame(WillowContent.DemonBlood);
        while (gf.Player1.HandZone.Count < 9) ToHand(gf.Player1, filler);
        var d3 = ToHand(gf.Player1, WillowContent.Demonizer);
        d3[GameTag.TAG_SCRIPT_DATA_NUM_1] = 3;
        PlayFromHand(gf, gf.Player1, d3, null);
        Check(gf.Player1.HandZone.Count == 10, "full hand " + gf.Player1.HandZone.Count);
    }

    static void TestJorasForWillow()
    {
        var g = WillowGame(WillowContent.DemonBlood);
        var p = g.Player1;
        var joras = (Minion)PlayFromHand(g, p, ToHand(p, IlluciaContent.JorasThuldoom), null);
        Check(joras.IsRush, "Rush");
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DamageTask(1, SabberStoneCore.Tasks.SimpleTasks.EntityType.HERO), g, p, p.Hero, null);
        g.DeathProcessingAndAuraUpdate();
        Check(p.BoardZone.Count(m => m.Card.Id == IlluciaContent.JorasThuldoom) == 2, "Willow's Health changed on her turn: " + p.BoardZone.Count(m => m.Card.Id == IlluciaContent.JorasThuldoom) + " Joras");
    }

    // ---- run -------------------------------------------------------------------------------------------------------------

    static void WillowRun()
    {
        long seed = SeedOffering(WillowContent.Hero, 3000);
        string folder = Work("willow-run");
        var m = Manager(folder);
        m.NewRun(seed);
        m.ChooseHero(WillowContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "WARLOCK" }), "classes");
        Check(m.Current.PowerOffer.Count == 3 && m.Current.PowerOffer.All(WillowContent.Powers.Contains) && !m.Current.PowerOffer.Contains(WillowContent.SoulcialStudies),
            "power offer " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(WillowContent.ForbiddenBargain);
        Check(m.Current.TreasureOffer.Count == 6 && m.Current.TreasureOffer.All(WillowContent.Treasures.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(WillowContent.Demonology101);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "WARLOCK" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("WARLOCK")), "a non-Warlock card is eligible");
        var priest = m.Pool.EligibleSingles(new[] { "PRIEST" }).First(c => c.Class == "PRIEST").Id;
        Check(m.ValidateDeck(eligible.Take(14).Select(c => c.Id).Concat(new[] { priest }).ToList()).Count > 0, "a Priest card was accepted in Willow's deck");
        var deck = AutoDeck(m, 3001);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == WillowContent.Hero && setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Count(id => WillowContent.Treasures.Contains(id)) == 1, "setup");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == WillowContent.Hero && g.Player1.HeroClass == CardClass.WARLOCK && g.Player1.Hero.HeroPower.Card.Id == WillowContent.ForbiddenBargain, "engine hero");
        var st = Reopen(folder).LoadCurrent();
        Check(st.HeroCardId == WillowContent.Hero && st.HeroPowerId == WillowContent.ForbiddenBargain && st.SignatureTreasureId == WillowContent.Demonology101 && st.Deck.SequenceEqual(deck), "save/load");
    }
}
