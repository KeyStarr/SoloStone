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

/// <summary>0.14: Instructor Fireheart (Shaman): Totemic Power, Ferocious Flurry, Stormcatcher, and the six Signature Treasures
/// (Zukara the Wild shared with Omu). All final historical versions, no custom cards.</summary>
public static partial class DuelsTests
{
    static void RunFireheartContentTests()
    {
        Run("hero: Instructor Fireheart starts as a Shaman; original powers/treasures, final costs/stats; client Overload flags fixed", TestFireheartHero, FireheartContent.Hero);
        Run("hero power: Stormcatcher (passive: no Overload owed/locked for its owner, keyword kept; replacement, switch back, clone, opponent, AI)", TestStormcatcher, FireheartContent.Stormcatcher);
        Run("hero power: Stormcatcher played by SoloStone's real AI (BotDriver) never leaves the AI Overloaded", TestStormcatcherRealAi, FireheartContent.Stormcatcher);
        Run("hero power: Ferocious Flurry (+1 Attack and Windfury this turn; attack limit 2 counting spent attacks; with/without weapon; expires)", TestFerociousFlurry, FireheartContent.FerociousFlurry);
        Run("hero power: Totemic Power (basic Totem, prefers new; non-basic when Overloaded: owed and locked; modes; full board; empty pool)", TestTotemicPower, FireheartContent.TotemicPower);
        Run("treasure: Fluctuating Totem (1/4 Totem, Stealth 1 turn; end of your turn adjacent minions evolve to Standard cost+1)", TestFluctuatingTotem, FireheartContent.FluctuatingTotem);
        Run("treasure: Tempest's Fury (2/3; real Lightning Bolt at a random enemy after each hero attack; Spell Damage; Windfury; no bolt after game over)", TestTempestsFury, FireheartContent.TempestsFury);
        Run("treasure: Invoke the Void (two summoned 7/7 Faceless, Overload 4 only; board limit; Stormcatcher; Zukara recast)", TestInvokeTheVoid, FireheartContent.InvokeTheVoid);
        Run("treasure: Payload Totem Specialist (4 Mana 3/3; @ non-basic Totems 2 less; improves during run; full hand)", TestPayloadTotemSpecialist, FireheartContent.PayloadTotemSpecialist);
        Run("treasure: Chaos Storm (this turn: each Overload card played -> a Standard Overload card; not casts; stacks; expires; Stormcatcher)", TestChaosStorm, FireheartContent.ChaosStorm);
        Run("treasure: Zukara the Wild works for Fireheart (Omu's script: recasts Invoke the Void incl. its Overload; Chaos Storm not recast)", TestZukaraForFireheart, OmuContent.Zukara);
    }

    static void RunFireheartRunTests()
    {
        Run("heroes 0.14: a Fireheart run (Shaman deck rules, all 3 powers and 6 treasures offered, native Hero Power records unlocked, engine game, save/load)", FireheartRun, null);
    }

    static Game FireheartGame(string power, bool ai = false, IList<string> deck = null)
    {
        return PowerGame(FireheartContent.Hero, power, CardClass.SHAMAN, ai, true, deck);
    }

    /// <summary>Full mana without touching Overload (the shared Mana helper clears it).</summary>
    static void Refill(Controller p) { p.BaseMana = 10; p.TemporaryMana = 0; p.UsedMana = 0; }

    /// <summary>Plays a card from hand without clearing Overload.</summary>
    static IPlayable PlayKeep(Game g, Controller p, string id, ICharacter target = null)
    {
        Refill(p);
        var card = ToHand(p, id);
        PlayKeep(g, p, card, target);
        return card;
    }

    static void PlayKeep(Game g, Controller p, IPlayable card, ICharacter target)
    {
        Refill(p);
        var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && (target == null || o.Target == target));
        Check(option != null, "no play option for " + card.Card.Id + " (remaining mana " + p.RemainingMana + ")");
        Process(g, option);
    }

    static void PowerKeep(Game g, Controller p, ICharacter target = null)
    {
        Refill(p);
        var opt = p.Options().OfType<HeroPowerTask>().FirstOrDefault(o => target == null || o.Target == target);
        Check(opt != null, "Hero Power not usable");
        Process(g, opt);
    }

    static string Bolt { get { return FireheartContent.LightningBolt; } }

    static void ClearHand(Controller p) { foreach (var c in p.HandZone.ToList()) p.HandZone.Remove(c); }

    // ---- hero ----------------------------------------------------------------------------------------------------------

    static void TestFireheartHero()
    {
        var hero = catalog.Hero(FireheartContent.Hero);
        Check(hero.GuestHeroId == 119, "guest hero " + hero.GuestHeroId);
        Check(hero.Powers.SequenceEqual(FireheartContent.Powers), "powers " + string.Join(",", hero.Powers.ToArray()));
        Check(hero.InactivePowers.Count == 0 && !FireheartContent.Powers.Any(ContentRegistry.PowerReplacements.ContainsValue) && !FireheartContent.Powers.Any(ContentRegistry.PowerReplacements.ContainsKey), "no replaced power");
        Check(hero.Treasures.OrderBy(x => x).SequenceEqual(FireheartContent.Treasures.OrderBy(x => x)), "treasures");
        Check(EnginePool.HeroClasses(catalog.Card(FireheartContent.Hero)).SequenceEqual(new[] { "SHAMAN" }), "class");
        foreach (var id in FireheartContent.Powers.Concat(FireheartContent.Treasures))
            Check(!ContentRegistry.CustomNames.ContainsKey(id) && !ContentRegistry.CustomTexts.ContainsKey(id), id + " has a custom name/text");
        foreach (var power in FireheartContent.Powers)
        {
            var g = HeroGame(FireheartContent.Hero, power, CardClass.SHAMAN, null, null);
            Check(g.Player1.Hero.Card.Id == FireheartContent.Hero && g.Player1.HeroClass == CardClass.SHAMAN && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
        var totemic = Cards.FromId(FireheartContent.TotemicPower); var flurry = Cards.FromId(FireheartContent.FerociousFlurry); var storm = Cards.FromId(FireheartContent.Stormcatcher);
        var fluct = Cards.FromId(FireheartContent.FluctuatingTotem); var fury = Cards.FromId(FireheartContent.TempestsFury); var invoke = Cards.FromId(FireheartContent.InvokeTheVoid);
        var payload = Cards.FromId(FireheartContent.PayloadTotemSpecialist); var chaos = Cards.FromId(FireheartContent.ChaosStorm); var zukara = Cards.FromId(OmuContent.Zukara);
        Check(totemic.Cost == 2 && flurry.Cost == 2 && storm.Cost == 0, "power costs");
        Check(fluct.Cost == 2 && fluct.ATK == 1 && fluct.Health == 4 && fluct.IsRace(Race.TOTEM) && fluct[GameTag.STEALTH] == 1, "Fluctuating Totem 2 Mana 1/4 Totem Stealth");
        Check(fury.Type == CardType.WEAPON && fury.Cost == 5 && fury.ATK == 2 && Cards.FromId(FireheartContent.TempestsFury)[GameTag.DURABILITY] == 3, "Tempest's Fury 5 Mana 2/3 (durability " + fury[GameTag.DURABILITY] + ")");
        Check(invoke.Cost == 6 && invoke.HasOverload && invoke.Overload == 4, "Invoke the Void 6 Mana Overload 4 (" + invoke.Overload + ")");
        Check(payload.Cost == 4 && payload.ATK == 3 && payload.Health == 3 && payload[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1, "Payload 4 Mana 3/3 @1");
        Check(chaos.Cost == 2 && chaos.Type == CardType.SPELL, "Chaos Storm 2 Mana");
        Check(zukara.Cost == 3 && zukara.ATK == 3 && zukara.Health == 6, "Zukara 3 Mana 3/6");
        // the client stores OVERLOAD as a keyword flag: cards that only MENTION Overload must not Overload in the engine
        Check(!totemic.HasOverload && !storm.HasOverload && !chaos.HasOverload && totemic.Overload == 0 && chaos.Overload == 0, "flag-only Overload cards");
        Check(Cards.FromId(Bolt).Overload == 1 && Cards.FromId(FireheartContent.Faceless).Overload == 2 && Cards.FromId(FireheartContent.Faceless).ATK == 7, "engine Lightning Bolt / Faceless");
        Check(FireheartContent.BasicTotems.All(id => Cards.FromId(id).IsRace(Race.TOTEM)) && Cards.BasicTotems.Select(k => k.Id).OrderBy(x => x).SequenceEqual(FireheartContent.BasicTotems.OrderBy(x => x)), "basic Totems = engine Cards.BasicTotems");
        Check(registry.Upgrades.Describe().Contains(FireheartContent.PayloadTotemSpecialist), "Payload upgrade not defined: " + registry.Upgrades.Describe());
        Check(DuelsOverload.Installed && DuelsOverload.PreventingPowers.Contains(FireheartContent.Stormcatcher) && DuelsPassivePowers.Ids.Contains(FireheartContent.Stormcatcher), "Stormcatcher hook");
    }

    // ---- Stormcatcher ---------------------------------------------------------------------------------------------------

    static void TestStormcatcher()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            var g = FireheartGame(FireheartContent.Stormcatcher, ai);
            var p = g.CurrentPlayer;
            Check(!p.Options().OfType<HeroPowerTask>().Any(), seat + "Stormcatcher is usable");
            int enemy = p.Opponent.Hero.Health;
            int thisGame = p.OverloadThisGame;
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            Check(p.Opponent.Hero.Health == enemy - 3, seat + "Bolt damage");
            Check(p.OverloadOwed == 0 && p.OverloadLocked == 0, seat + "Bolt owed " + p.OverloadOwed);
            Check(p.OverloadThisGame == thisGame + 1, seat + "the Overload keyword must still count (this game " + p.OverloadThisGame + ")");
            PlayKeep(g, p, FireheartContent.Faceless);
            PlayKeep(g, p, FireheartContent.InvokeTheVoid);
            Check(p.OverloadOwed == 0, seat + "owed after Faceless + Invoke the Void: " + p.OverloadOwed);
            NextOwnTurn(g);
            Check(p.OverloadLocked == 0 && p.RemainingMana == p.BaseMana, seat + "locked next turn " + p.OverloadLocked);
            // the opponent still Overloads
            EndTurn(g);
            var o = g.CurrentPlayer;
            Check(o == p.Opponent, "turn order");
            PlayKeep(g, o, Bolt, p.Hero);
            Check(o.OverloadOwed == 1, seat + "the opponent's Bolt did not Overload: " + o.OverloadOwed);
            EndTurn(g);
            // replaced: Overload works again at once
            ReplacePower(g, p, FireheartContent.FerociousFlurry);
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            Check(p.OverloadOwed == 1, seat + "after replacement owed " + p.OverloadOwed);
            NextOwnTurn(g);
            Check(p.OverloadLocked == 1, seat + "after replacement locked " + p.OverloadLocked);
            // switched back (a new Stormcatcher entity): owed never grows, nothing locks next turn
            ReplacePower(g, p, FireheartContent.Stormcatcher);
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            Check(p.OverloadOwed == 0, seat + "after switching back owed " + p.OverloadOwed);
            // several replacements in one turn ending on Stormcatcher: still exactly 'no Overload'
            for (int i = 0; i < 3; i++) { ReplacePower(g, p, FireheartContent.TotemicPower); ReplacePower(g, p, FireheartContent.Stormcatcher); }
            PlayKeep(g, p, FireheartContent.InvokeTheVoid);
            Check(p.OverloadOwed == 0, seat + "after many replacements owed " + p.OverloadOwed);
            // Overload owed while another power was current is NOT locked once Stormcatcher is back at turn start
            ReplacePower(g, p, FireheartContent.TotemicPower);
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            Check(p.OverloadOwed == 1, seat + "owed under Totemic Power " + p.OverloadOwed);
            ReplacePower(g, p, FireheartContent.Stormcatcher);
            NextOwnTurn(g);
            Check(p.OverloadLocked == 0, seat + "Stormcatcher back: crystals locked " + p.OverloadLocked);
            // an AI search copy of the game keeps the rule
            var clone = g.CloneExact();
            var cp = clone.CurrentPlayer;
            Check(cp.PlayerId == p.PlayerId && cp.Hero.HeroPower.Card.Id == FireheartContent.Stormcatcher, seat + "clone power");
            Refill(cp);
            var cb = ToHand(cp, Bolt);
            var copt = cp.Options().OfType<PlayCardTask>().FirstOrDefault(x => x.Source == cb && x.Target == cp.Opponent.Hero);
            Check(copt != null && clone.Process(copt) && cp.OverloadOwed == 0, seat + "clone owed " + cp.OverloadOwed);
        }
        // a new match without Stormcatcher is unaffected (nothing leaks)
        var plain = FireheartGame(FireheartContent.TotemicPower);
        PlayKeep(plain, plain.Player1, Bolt, plain.Player2.Hero);
        Check(plain.Player1.OverloadOwed == 1, "a Totemic Power match does not Overload");
        // a direct OverloadOwed write (scripts like Winged Aberration add to it) is prevented too; lowering it is not
        var d = FireheartGame(FireheartContent.Stormcatcher);
        d.Player1.OverloadOwed += 2;
        Check(d.Player1.OverloadOwed == 0, "direct owed write " + d.Player1.OverloadOwed);
        ReplacePower(d, d.Player1, FireheartContent.TotemicPower);
        d.Player1.OverloadOwed = 3;
        ReplacePower(d, d.Player1, FireheartContent.Stormcatcher);
        d.Player1.OverloadOwed = 1;
        Check(d.Player1.OverloadOwed == 1, "lowering owed must stay possible");
    }

    static void TestStormcatcherRealAi()
    {
        // The AI seat holds Stormcatcher and a hand of Overload cards; SoloStone's real AI plays its turns.
        var deck = Enumerable.Repeat(Bolt, 10).Concat(Enumerable.Repeat(FireheartContent.Faceless, 10)).ToList();
        var g = FireheartGame(FireheartContent.Stormcatcher, true, deck);
        var ai = g.CurrentPlayer;
        var budget = BotBudget.ForStars(30).WithoutClock();
        Func<FairBotState, PilotDecision> search = state => PilotDecision.From(BotSearch.Choose(state, budget));
        int index = 0, played = 0, guard = 0;
        for (int turn = 0; turn < 3 && g.State != State.COMPLETE; turn++)
        {
            Mana(ai, 10);
            int start = g.Turn;
            while (g.CurrentPlayer == ai && g.State != State.COMPLETE && ++guard < 400)
            {
                var open = g.GetPendingDecisions().FirstOrDefault(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
                if (open != null) { AnswerAnyChoice(g); continue; }
                var result = BotDriver.Decide(g, ai.PlayerId, DeckStyle.Tempo, search, ref index);
                var task = result.Item1;
                if (task is PlayCardTask && task.Source != null && FireheartContent.HasOverload(task.Source)) played++;
                if (!g.Process(task)) g.Process(EndTurnTask.Any(ai));
                Check(ai.OverloadOwed == 0 && ai.OverloadLocked == 0, "AI Overloaded: owed " + ai.OverloadOwed + " locked " + ai.OverloadLocked);
            }
            if (g.State == State.COMPLETE) break;
            EndTurn(g);   // the other side passes
        }
        Check(played > 0, "the AI never played an Overload card");
    }

    // ---- Ferocious Flurry ----------------------------------------------------------------------------------------------

    static int HeroAttacksLeft(Game g, Controller p)
    {
        int n = 0;
        for (int guard = 0; guard < 6; guard++)
        {
            var atk = p.Options().OfType<HeroAttackTask>().FirstOrDefault(o => o.Target == p.Opponent.Hero);
            if (atk == null) break;
            Process(g, atk);
            n++;
        }
        return n;
    }

    static void TestFerociousFlurry()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            // no weapon: 0 Attack -> 1, two attacks
            var g = FireheartGame(FireheartContent.FerociousFlurry, ai);
            var p = g.CurrentPlayer;
            Check(!p.Options().OfType<HeroAttackTask>().Any(), seat + "hero attacks with 0 Attack");
            int mark = g.PowerHistory.Full.Count;
            PowerKeep(g, p);
            Check(p.Hero.AttackDamage == 1 && p.Hero.HasWindfury, seat + "after Flurry " + p.Hero.AttackDamage + " windfury " + p.Hero.HasWindfury);
            var sub = Rows(g, mark).OfType<PowerHistorySubSpellStart>().FirstOrDefault(x => x.SpellPrefabGuid == DuelsFx.LightningSparks);
            Check(sub != null && sub.Targets.SequenceEqual(new[] { p.Hero.Id }), seat + "lightning sparks on the hero");
            int enemy = p.Opponent.Hero.Health;
            Check(HeroAttacksLeft(g, p) == 2 && p.Opponent.Hero.Health == enemy - 2, seat + "attacks: enemy " + p.Opponent.Hero.Health);
            Check(!p.Options().OfType<HeroPowerTask>().Any(), seat + "Flurry twice in a turn");
            NextOwnTurn(g);
            Check(p.Hero.AttackDamage == 0 && !p.Hero.HasWindfury, seat + "expired: " + p.Hero.AttackDamage + " windfury " + p.Hero.HasWindfury);

            // with a weapon, one attack already spent: exactly one more
            string axe = EngineByName("Fiery War Axe");
            PlayKeep(g, p, axe);
            int baseAtk = p.Hero.AttackDamage;
            Check(HeroAttacksLeft(g, p) == 1, seat + "weapon: one attack");
            PowerKeep(g, p);
            Check(p.Hero.AttackDamage == baseAtk + 1 && p.Hero.HasWindfury, seat + "weapon + Flurry " + p.Hero.AttackDamage);
            Check(HeroAttacksLeft(g, p) == 1, seat + "spent attack not counted: one more expected");
            NextOwnTurn(g);
            Check(p.Hero.Weapon == null || !p.Hero.HasWindfury, seat + "weapon windfury after expiry");
            if (p.Hero.Weapon != null)
            {
                Check(p.Hero.AttackDamage == baseAtk, seat + "attack after expiry " + p.Hero.AttackDamage);
                Check(HeroAttacksLeft(g, p) == 1, seat + "next turn: one attack only");
            }
            // Flurry first, then a weapon: still Windfury this turn
            var g2 = FireheartGame(FireheartContent.FerociousFlurry, ai);
            var p2 = g2.CurrentPlayer;
            PowerKeep(g2, p2);
            PlayKeep(g2, p2, axe);
            Check(p2.Hero.HasWindfury && p2.Hero.AttackDamage == Cards.FromId(axe).ATK + 1, seat + "Flurry then weapon " + p2.Hero.AttackDamage);
            Check(HeroAttacksLeft(g2, p2) == 2, seat + "Flurry then weapon: two attacks");
        }
    }

    // ---- Totemic Power ---------------------------------------------------------------------------------------------------

    static Minion LastSummoned(Controller p, HashSet<int> before) { return p.BoardZone.FirstOrDefault(m => !before.Contains(m.Id)); }

    static Minion UseTotemic(Game g, Controller p)
    {
        var before = new HashSet<int>(p.BoardZone.Select(x => x.Id));
        PowerKeep(g, p);
        var m = LastSummoned(p, before);
        Check(m != null, "no Totem summoned");
        return m;
    }

    static void TestTotemicPower()
    {
        var nonBasic = FireheartContent.NonBasicTotems();
        Check(nonBasic.Count >= 2, "Standard non-basic Totem pool: " + string.Join(",", nonBasic.Select(k => k.Id).ToArray()));
        Check(nonBasic.All(k => k.IsRace(Race.TOTEM) && k.Type == CardType.MINION && DuelsGenerationPool.Ineligible(k) == null && !FireheartContent.BasicTotems.Contains(k.Id)), "non-basic pool content");
        Console.WriteLine("     non-basic Totems (" + nonBasic.Count + "): " + string.Join(", ", nonBasic.Select(k => k.Id + " " + k.Name).ToArray()));
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            // not Overloaded: four different basic Totems, then any basic one
            var g = FireheartGame(FireheartContent.TotemicPower, ai);
            var p = g.CurrentPlayer;
            var seen = new List<string>();
            for (int i = 0; i < 5; i++)
            {
                var t = UseTotemic(g, p);
                Check(FireheartContent.BasicTotems.Contains(t.Card.Id), seat + "not basic: " + t.Card.Id);
                seen.Add(t.Card.Id);
                NextOwnTurn(g);
            }
            Check(seen.Take(4).Distinct().Count() == 4, seat + "basic Totems repeat while one is missing: " + string.Join(",", seen.ToArray()));
            // full board: unusable
            while (!p.BoardZone.IsFull) ToBoard(p, filler);
            Refill(p);
            Check(!p.Options().OfType<HeroPowerTask>().Any(), seat + "usable with a full board");

            // Overloaded (owed for next turn)
            var go = FireheartGame(FireheartContent.TotemicPower, ai);
            var po = go.CurrentPlayer;
            PlayKeep(go, po, Bolt, po.Opponent.Hero);
            Check(po.OverloadOwed == 1 && po.OverloadLocked == 0, "setup owed");
            var t1 = UseTotemic(go, po);
            Check(!FireheartContent.BasicTotems.Contains(t1.Card.Id) && nonBasic.Any(k => k.Id == t1.Card.Id), seat + "owed: not a non-basic Totem " + t1.Card.Id);
            // prefers one you don't control
            NextOwnTurn(go);   // now locked = 1, owed = 0
            Check(po.OverloadLocked == 1 && po.OverloadOwed == 0, "setup locked " + po.OverloadLocked);
            var t2 = UseTotemic(go, po);
            Check(nonBasic.Any(k => k.Id == t2.Card.Id) && t2.Card.Id != t1.Card.Id, seat + "locked: non-basic Totem not already controlled, got " + t2.Card.Id + " again");
        }
        // config modes (labelled approximation)
        try
        {
            foreach (var mode in new[] { "locked", "owed" })
            {
                FireheartContent.OverloadedMeans = mode;
                var g = FireheartGame(FireheartContent.TotemicPower);
                var p = g.Player1;
                PlayKeep(g, p, Bolt, p.Opponent.Hero);              // owed 1
                var t = UseTotemic(g, p);
                Check(FireheartContent.BasicTotems.Contains(t.Card.Id) == (mode == "locked"), mode + " mode with owed Overload: " + t.Card.Id);
                NextOwnTurn(g);                                       // locked 1
                t = UseTotemic(g, p);
                Check(FireheartContent.BasicTotems.Contains(t.Card.Id) == (mode == "owed"), mode + " mode with locked Overload: " + t.Card.Id);
            }
        }
        finally { FireheartContent.OverloadedMeans = "either"; }
        // all non-basic Totems already controlled: one of them again
        {
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            foreach (var k in nonBasic.Take(6)) ToBoard(p, k.Id);
            if (nonBasic.Count <= 6)
            {
                PlayKeep(g, p, Bolt, p.Opponent.Hero);
                var t = UseTotemic(g, p);
                Check(nonBasic.Any(k => k.Id == t.Card.Id), "all controlled: still a non-basic Totem " + t.Card.Id);
            }
        }
        // empty Standard pool: a basic Totem instead (documented fallback)
        try
        {
            DuelsGenerationPool.Override = new List<Card>();
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            var t = UseTotemic(g, p);
            Check(FireheartContent.BasicTotems.Contains(t.Card.Id), "empty pool: " + t.Card.Id);
        }
        finally { DuelsGenerationPool.Override = null; }
        // basic Totems: any of the four when BasicTotemPrefersNew is off (approximation switch)
        try
        {
            FireheartContent.BasicTotemPrefersNew = false;
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            var ids = new List<string>();
            for (int i = 0; i < 6; i++) { ids.Add(UseTotemic(g, p).Card.Id); NextOwnTurn(g); }
            Check(ids.All(FireheartContent.BasicTotems.Contains), "prefers-new off: basic only");
        }
        finally { FireheartContent.BasicTotemPrefersNew = true; }
    }

    // ---- Fluctuating Totem -----------------------------------------------------------------------------------------------

    static void TestFluctuatingTotem()
    {
        var g = FireheartGame(FireheartContent.TotemicPower);
        var p = g.Player1;
        // played from hand: Stealth until the start of your next turn
        var played = (Minion)PlayKeep(g, p, FireheartContent.FluctuatingTotem);
        Check(played.Zone == p.BoardZone && played.HasStealth && played.AttackDamage == 1 && played.Health == 4, "played: stealth " + played.HasStealth);
        EndTurn(g);
        Check(played.HasStealth, "Stealth lost during the opponent's turn");
        Check(!g.CurrentPlayer.Options().OfType<MinionAttackTask>().Any(o => o.Target == played), "enemy can attack the stealthed Totem");
        EndTurn(g);
        Check(!played.HasStealth, "still stealthed on your next turn");

        // adjacent minions evolve at the end of YOUR turn, into Standard minions costing (1) more
        var g2 = FireheartGame(FireheartContent.TotemicPower);
        var q = g2.Player1;
        var far = ToBoard(q, filler);
        var left = ToBoard(q, filler);
        var totem = ToBoard(q, FireheartContent.FluctuatingTotem);
        var right = ToBoard(q, filler);
        var foe = ToBoard(q.Opponent, filler);
        int cost = Cards.FromId(filler).Cost;
        int leftId = left.Id, rightId = right.Id;
        int mark = g2.PowerHistory.Full.Count;
        EndTurn(g2);
        var l = g2.IdEntityDic[leftId] as Minion; var r = g2.IdEntityDic[rightId] as Minion;
        Check(l.Card.Id != filler && r.Card.Id != filler && l.Card.Cost == cost + 1 && r.Card.Cost == cost + 1, "evolved: " + l.Card.Id + "/" + r.Card.Id);
        Check(DuelsGenerationPool.Ineligible(l.Card) == null && DuelsGenerationPool.Ineligible(r.Card) == null, "evolved outside the Standard pool");
        Check(far.Card.Id == filler && foe.Card.Id == filler && totem.Card.Id == FireheartContent.FluctuatingTotem, "a non-adjacent / enemy / the Totem itself changed");
        Check(l.Zone == q.BoardZone && r.Zone == q.BoardZone && q.BoardZone.Count == 4, "board after evolve");
        var sub = Rows(g2, mark).OfType<PowerHistorySubSpellStart>().FirstOrDefault(x => x.SpellPrefabGuid == DuelsFx.LightningSparks);
        Check(sub != null && sub.Targets.Count == 2, "evolve effect rows");
        Check(Rows(g2, mark).OfType<PowerHistoryChangeEntity>().Count() >= 2, "no CHANGE_ENTITY rows");
        // the opponent's turn end does not evolve
        string lId = l.Card.Id;
        EndTurn(g2);
        Check(l.Card.Id == lId, "evolved at the opponent's turn end");
        // again at the end of your next turn (cost +1 once more), buffs cleared like Evolve
        int c1 = l.Card.Cost;
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.AddEnchantmentTask(SlateContent.BeastlyVigor, SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g2, q, totem, l);
        EndTurn(g2);
        Check(l.Card.Cost == c1 + 1 && l.AttackDamage == l.Card.ATK, "second evolve: cost " + l.Card.Cost + " atk " + l.AttackDamage + "/" + l.Card.ATK);
        // silenced: no more evolving
        EndTurn(g2);
        totem.Silence();
        string before = l.Card.Id;
        EndTurn(g2);
        Check(l.Card.Id == before, "a silenced Fluctuating Totem still evolves");
        // a lone Totem: nothing happens; a 10-Cost neighbour: no 11-Cost minion, unchanged
        var g3 = FireheartGame(FireheartContent.TotemicPower);
        var lone = ToBoard(g3.Player1, FireheartContent.FluctuatingTotem);
        // the most expensive Standard cost with no Standard minion one above it (10 -> 11 exists: TLC_248)
        int top = DuelsGenerationPool.Minions().Max(k => k.Cost);
        var ten = DuelsGenerationPool.Minions(top).Select(k => k.Id).FirstOrDefault();
        Check(DuelsGenerationPool.Minions(top + 1).Count == 0, "pool above " + top);
        Minion big = ten == null ? null : ToBoard(g3.Player1, ten);
        EndTurn(g3);
        Check(lone.Card.Id == FireheartContent.FluctuatingTotem && (big == null || big.Card.Id == ten), "lone / top-Cost neighbour: " + lone.Card.Id + " " + ten + " -> " + (big == null ? "-" : big.Card.Id + " cost " + big.Card.Cost) + " 11-cost pool " + DuelsGenerationPool.Minions(11).Count);
    }

    // ---- Tempest's Fury --------------------------------------------------------------------------------------------------

    static int EnemyTotal(Controller o) { return o.Hero.Health + o.BoardZone.Sum(m => m.Health); }

    static void TestTempestsFury()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            var g = FireheartGame(FireheartContent.TotemicPower, ai);
            var p = g.CurrentPlayer;
            ToBoard(p.Opponent, BigMinion(6));
            PlayKeep(g, p, FireheartContent.TempestsFury);
            Check(p.Hero.Weapon != null && p.Hero.Weapon.AttackDamage == 2 && p.Hero.Weapon.Durability == 3, seat + "weapon 2/3");
            Check(p.OverloadOwed == 0, seat + "equip Overloaded");
            int total = EnemyTotal(p.Opponent), bolts = FireheartContent.BoltsCast, owed = p.OverloadOwed;
            int mark = g.PowerHistory.Full.Count;
            Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == p.Opponent.Hero));
            Check(FireheartContent.BoltsCast == bolts + 1, seat + "bolts " + (FireheartContent.BoltsCast - bolts));
            Check(EnemyTotal(p.Opponent) == total - 2 - 3, seat + "damage: " + (total - EnemyTotal(p.Opponent)));
            Check(p.OverloadOwed == owed + 1, seat + "Bolt Overload (engine cast rule) owed " + p.OverloadOwed);
            var boltEntity = Rows(g, mark).OfType<PowerHistoryFullEntity>().Select(x => g.IdEntityDic.ContainsKey(x.Entity.Id) ? g.IdEntityDic[x.Entity.Id] : null)
                .FirstOrDefault(e => e != null && e.Card.Id == Bolt);
            Check(boltEntity != null, seat + "no Lightning Bolt entity sent to the client");
            Check(p.Hero.Weapon.Durability == 2, seat + "durability " + p.Hero.Weapon.Durability);
        }
        // Spell Damage: no enemy minion -> the Bolt hits the hero for 4 with +1 Spell Damage
        {
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            ToBoard(p, EngineByName("Kobold Geomancer"));
            PlayKeep(g, p, FireheartContent.TempestsFury);
            int hp = p.Opponent.Hero.Health;
            Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == p.Opponent.Hero));
            Check(p.Opponent.Hero.Health == hp - 2 - 4 && FireheartContent.LastBoltTarget == p.Opponent.Hero.Id, "Spell Damage bolt: " + (hp - p.Opponent.Hero.Health));
        }
        // Windfury (Ferocious Flurry): two attacks, two Bolts
        {
            var g = FireheartGame(FireheartContent.FerociousFlurry);
            var p = g.Player1;
            PlayKeep(g, p, FireheartContent.TempestsFury);
            PowerKeep(g, p);
            int hp = p.Opponent.Hero.Health, bolts = FireheartContent.BoltsCast;
            Check(HeroAttacksLeft(g, p) == 2, "Windfury attacks");
            Check(FireheartContent.BoltsCast == bolts + 2 && p.Opponent.Hero.Health == hp - 3 - 3 - 3 - 3, "Windfury bolts " + (FireheartContent.BoltsCast - bolts) + " damage " + (hp - p.Opponent.Hero.Health));
        }
        // the attack kills the enemy hero: no Bolt (27.0 fix)
        {
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            ToBoard(p.Opponent, BigMinion(6));
            PlayKeep(g, p, FireheartContent.TempestsFury);
            p.Opponent.Hero.Damage = p.Opponent.Hero.BaseHealth - 2;
            int bolts = FireheartContent.BoltsCast;
            Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == p.Opponent.Hero));
            Check(FireheartContent.BoltsCast == bolts, "a Bolt after the enemy hero died");
            Check(g.State == State.COMPLETE || p.Opponent.Hero.Health <= 0, "enemy hero should be dead");
        }
        // attacking a minion also triggers it; Stormcatcher prevents the Bolt's Overload; the switch turns it off
        {
            var g = FireheartGame(FireheartContent.Stormcatcher);
            var p = g.Player1;
            var foe = ToBoard(p.Opponent, BigMinion(6));
            PlayKeep(g, p, FireheartContent.TempestsFury);
            int bolts = FireheartContent.BoltsCast;
            Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == foe));
            Check(FireheartContent.BoltsCast == bolts + 1 && p.OverloadOwed == 0, "Stormcatcher + Fury owed " + p.OverloadOwed);
        }
        try
        {
            FireheartContent.TempestBoltOverloads = false;
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            PlayKeep(g, p, FireheartContent.TempestsFury);
            Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == p.Opponent.Hero));
            Check(p.OverloadOwed == 0, "TempestBoltOverloads=false owed " + p.OverloadOwed);
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            Check(p.OverloadOwed == 1, "a played Bolt must still Overload with the switch off");
        }
        finally { FireheartContent.TempestBoltOverloads = true; }
    }

    // ---- Invoke the Void -------------------------------------------------------------------------------------------------

    static void TestInvokeTheVoid()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            var g = FireheartGame(FireheartContent.TotemicPower, ai);
            var p = g.CurrentPlayer;
            int mark = g.PowerHistory.Full.Count;
            PlayKeep(g, p, FireheartContent.InvokeTheVoid);
            var faceless = p.BoardZone.Where(m => m.Card.Id == FireheartContent.Faceless).ToList();
            Check(faceless.Count == 2 && faceless.All(m => m.AttackDamage == 7 && m.Health == 7), seat + "Faceless " + faceless.Count);
            Check(p.OverloadOwed == 4, seat + "owed " + p.OverloadOwed + " (summoned Faceless must not Overload)");
            Check(Rows(g, mark).OfType<PowerHistorySubSpellStart>().Count(x => x.SpellPrefabGuid == DuelsFx.ShadowHopSpawn) == 2, seat + "spawn effects");
            NextOwnTurn(g);
            Check(p.OverloadLocked == 4 && p.RemainingMana == p.BaseMana - 4, seat + "locked " + p.OverloadLocked);
        }
        // board limit: 6 minions -> one Faceless; full board -> none, Overload (4) still
        {
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            for (int i = 0; i < 6; i++) ToBoard(p, filler);
            PlayKeep(g, p, FireheartContent.InvokeTheVoid);
            Check(p.BoardZone.Count == 7 && p.BoardZone.Count(m => m.Card.Id == FireheartContent.Faceless) == 1 && p.OverloadOwed == 4, "one slot");
            Mana(p, 10);
            PlayKeep(g, p, FireheartContent.InvokeTheVoid);
            Check(p.BoardZone.Count == 7 && p.OverloadOwed == 4, "full board owed " + p.OverloadOwed);
        }
        // Stormcatcher: two Faceless, no Overload
        {
            var g = FireheartGame(FireheartContent.Stormcatcher);
            var p = g.Player1;
            PlayKeep(g, p, FireheartContent.InvokeTheVoid);
            Check(p.BoardZone.Count(m => m.Card.Id == FireheartContent.Faceless) == 2 && p.OverloadOwed == 0, "Stormcatcher Invoke owed " + p.OverloadOwed);
        }
    }

    // ---- Payload Totem Specialist ----------------------------------------------------------------------------------------

    static void TestPayloadTotemSpecialist()
    {
        foreach (int stage in new[] { 1, 2, 3 })
        {
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            ClearHand(p);
            var card = ToHand(p, FireheartContent.PayloadTotemSpecialist);
            card[GameTag.TAG_SCRIPT_DATA_NUM_1] = stage;
            int mark = g.PowerHistory.Full.Count;
            PlayKeep(g, p, card, null);
            var added = p.HandZone.ToList();
            Check(added.Count == stage, "stage " + stage + ": added " + added.Count);
            Check(added.All(c => c.Card.IsRace(Race.TOTEM) && !FireheartContent.BasicTotems.Contains(c.Card.Id) && DuelsGenerationPool.Ineligible(c.Card) == null), "stage " + stage + ": not Standard non-basic Totems");
            Check(added.All(c => c.Cost == Math.Max(0, c.Card.Cost - 2)), "stage " + stage + ": discount " + string.Join(",", added.Select(c => c.Card.Id + "=" + c.Cost).ToArray()));
            if (FireheartContent.NonBasicTotems().Count >= stage) Check(added.Select(c => c.Card.Id).Distinct().Count() == stage, "stage " + stage + ": duplicates");
            Check(Rows(g, mark).OfType<PowerHistorySubSpellStart>().Any(x => x.SpellPrefabGuid == DuelsFx.EarthSandSpawnToHand), "spawn-to-hand effect");
            Check(p.BoardZone.Any(m => m.Card.Id == FireheartContent.PayloadTotemSpecialist && m.AttackDamage == 3 && m.Health == 3), "3/3 on board");
            // played later: the discount stays
            var first = added[0];
            int cost = first.Cost;
            if (first.Card.Type == CardType.MINION && !p.BoardZone.IsFull)
            {
                Refill(p);
                int before = p.RemainingMana;
                var opt = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == first);
                if (opt != null) { Process(g, opt); Check(before - p.RemainingMana == cost, "paid " + (before - p.RemainingMana) + " for a " + cost + "-cost Totem"); }
            }
        }
        // full hand: the specialist frees one slot; with stage 3 only one Totem fits
        {
            var g = FireheartGame(FireheartContent.TotemicPower);
            var p = g.Player1;
            ClearHand(p);
            var card = ToHand(p, FireheartContent.PayloadTotemSpecialist);
            card[GameTag.TAG_SCRIPT_DATA_NUM_1] = 3;
            while (!p.HandZone.IsFull) ToHand(p, filler);
            PlayKeep(g, p, card, null);
            Check(p.HandZone.IsFull && p.HandZone.Count(c => c.Card.IsRace(Race.TOTEM)) == 1, "full hand: " + p.HandZone.Count(c => c.Card.IsRace(Race.TOTEM)));
        }
        // the run upgrade stages are the shared ones
        var def = registry.Entry(FireheartContent.PayloadTotemSpecialist);
        Check(def.ImprovesDuringRun && def.Upgrade.SequenceEqual(DuelsTreasureUpgradeService.Ladder(1)), "upgrade stages");
    }

    // ---- Chaos Storm -----------------------------------------------------------------------------------------------------

    static int OverloadCardsInHand(Controller p, HashSet<int> before)
    {
        return p.HandZone.Count(c => !before.Contains(c.Id));
    }

    static void TestChaosStorm()
    {
        var pool = FireheartContent.OverloadCards();
        Check(pool.Count >= 3 && pool.All(k => k.HasOverload && k.Overload > 0 && DuelsGenerationPool.Ineligible(k) == null) && !pool.Any(k => k.Id == "GVG_042"), "Overload pool " + pool.Count);
        Console.WriteLine("     Chaos Storm pool (" + pool.Count + "): " + string.Join(", ", pool.Select(k => k.Id + " " + k.Name + " (" + k.Overload + ")").ToArray()));
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            var g = FireheartGame(FireheartContent.TotemicPower, ai);
            var p = g.CurrentPlayer;
            ClearHand(p);
            int mark = g.PowerHistory.Full.Count;
            PlayKeep(g, p, FireheartContent.ChaosStorm);
            Check(p.HandZone.Count == 0 && p.OverloadOwed == 0, seat + "Chaos Storm itself: hand " + p.HandZone.Count + " owed " + p.OverloadOwed);
            Check(Rows(g, mark).OfType<PowerHistorySubSpellStart>().Any(x => x.SpellPrefabGuid == DuelsFx.LightningSparks), seat + "cast effect");
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            Check(p.HandZone.Count == 1 && FireheartContent.HasOverload(p.HandZone[0]) && pool.Any(k => k.Id == p.HandZone[0].Card.Id), seat + "after a Bolt: " + string.Join(",", p.HandZone.Select(c => c.Card.Id).ToArray()));
            PlayKeep(g, p, FireheartContent.Faceless);
            Check(p.HandZone.Count == 2, seat + "after an Overload minion: " + p.HandZone.Count);
            PlayKeep(g, p, filler);
            Check(p.HandZone.Count == 2, seat + "a card without Overload added one");
            NextOwnTurn(g);
            int hand = p.HandZone.Count;
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            Check(p.HandZone.Count == hand, seat + "Chaos Storm still active next turn");
        }
        // two Chaos Storms stack; full hand; Stormcatcher keeps the trigger; a Tempest's Fury cast is not a play
        {
            var g = FireheartGame(FireheartContent.Stormcatcher);
            var p = g.Player1;
            ClearHand(p);
            PlayKeep(g, p, FireheartContent.ChaosStorm);
            PlayKeep(g, p, FireheartContent.ChaosStorm);
            PlayKeep(g, p, Bolt, p.Opponent.Hero);
            Check(p.HandZone.Count == 2 && p.OverloadOwed == 0, "two Chaos Storms + Stormcatcher: hand " + p.HandZone.Count + " owed " + p.OverloadOwed);
            ClearHand(p);
            PlayKeep(g, p, FireheartContent.TempestsFury);
            int hand = p.HandZone.Count;
            Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == p.Opponent.Hero));
            Check(p.HandZone.Count == hand, "a Tempest's Fury Bolt counted as played");
            while (!p.HandZone.IsFull) ToHand(p, filler);
            var b = p.HandZone[0];
            p.HandZone.Remove(b);
            var bolt = ToHand(p, Bolt);
            PlayKeep(g, p, bolt, p.Opponent.Hero);
            Check(p.HandZone.Count == 10, "full hand " + p.HandZone.Count);
        }
    }

    // ---- Zukara ------------------------------------------------------------------------------------------------------------

    static void TestZukaraForFireheart()
    {
        var g = FireheartGame(FireheartContent.TotemicPower);
        var p = g.Player1;
        ClearHand(p);
        ToBoard(p, OmuContent.Zukara);
        PlayKeep(g, p, FireheartContent.ChaosStorm);   // 2 Mana: not recast
        Check(p.HandZone.Count == 0, "Chaos Storm recast?");
        PlayKeep(g, p, FireheartContent.InvokeTheVoid);
        int faceless = p.BoardZone.Count(m => m.Card.Id == FireheartContent.Faceless);
        Check(faceless == 4, "Zukara recast Faceless " + faceless);
        Check(p.OverloadOwed == 8, "Zukara recast Overload: owed " + p.OverloadOwed);
        Check(p.HandZone.Count == 1, "Chaos Storm: one card for the PLAYED Invoke only, got " + p.HandZone.Count);
        // with Stormcatcher nothing is owed
        var g2 = FireheartGame(FireheartContent.Stormcatcher);
        var q = g2.Player1;
        ToBoard(q, OmuContent.Zukara);
        PlayKeep(g2, q, FireheartContent.InvokeTheVoid);
        Check(q.BoardZone.Count(m => m.Card.Id == FireheartContent.Faceless) == 4 && q.OverloadOwed == 0, "Zukara + Stormcatcher owed " + q.OverloadOwed);
    }

    // ---- run -------------------------------------------------------------------------------------------------------------

    static void FireheartRun()
    {
        long seed = SeedOffering(FireheartContent.Hero, 4000);
        string folder = Work("fireheart-run");
        var m = Manager(folder);
        m.NewRun(seed);
        m.ChooseHero(FireheartContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "SHAMAN" }), "classes");
        Check(m.Current.PowerOffer.Count == 3 && FireheartContent.Powers.All(m.Current.PowerOffer.Contains), "power offer " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(FireheartContent.Stormcatcher);
        Check(m.Current.TreasureOffer.Count == 6 && FireheartContent.Treasures.All(m.Current.TreasureOffer.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(FireheartContent.TempestsFury);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "SHAMAN" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("SHAMAN")), "a non-Shaman card is eligible");
        var deck = AutoDeck(m, 4001);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == FireheartContent.Hero && setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Count(id => FireheartContent.Treasures.Contains(id)) == 1, "setup");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == FireheartContent.Hero && g.Player1.HeroClass == CardClass.SHAMAN && g.Player1.Hero.HeroPower.Card.Id == FireheartContent.Stormcatcher, "engine hero");
        Check(DuelsOverload.Prevents(g.Player1) && !DuelsOverload.Prevents(g.Player2), "Stormcatcher in the run game");
        var st = Reopen(folder).LoadCurrent();
        Check(st.HeroCardId == FireheartContent.Hero && st.HeroPowerId == FireheartContent.Stormcatcher && st.SignatureTreasureId == FireheartContent.TempestsFury && st.Deck.SequenceEqual(deck), "save/load");
        // native Hero Power screen: the client's own three records of guest hero 119, each unlocked (the play mat locks only
        // cards that are not playable: NativeDuelsUI.LockUnimplemented), no replacement record needed
        var rows = System.IO.File.ReadAllLines(System.IO.Path.Combine(dataDir, "duels_hero_powers.tsv")).Skip(1).Select(l => l.Split('\t'))
            .Where(c => c.Length > 7 && c[2] == "119").ToList();
        Check(rows.Count >= 3, "client Hero Power records for guest hero 119: " + rows.Count);
        foreach (var group in rows.GroupBy(c => c[0]))
            Check(group.Select(c => c[6]).OrderBy(x => x).SequenceEqual(FireheartContent.Powers.OrderBy(x => x)), "adventure " + group.Key + " records " + string.Join(",", group.Select(c => c[6]).ToArray()));
        foreach (var power in FireheartContent.Powers)
        {
            Check(registry.IsPlayable(power), power + " would show 'Coming Soon'");
            Check(catalog.Card(power).Dbf == int.Parse(rows.First(c => c[6] == power)[7]), power + " dbf");
        }
        foreach (var t in FireheartContent.Treasures) Check(registry.IsPlayable(t), t + " locked");
    }
}
