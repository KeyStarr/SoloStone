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

/// <summary>0.16: Sai Shadestorm (Death Knight): Ghoul Blitz, Gathering Storm, Lichborne Might, six Signature Treasures,
/// Death Knight runes in Duels decks, Corpses, Reborn, Revive, Frost kill history.</summary>
public static partial class DuelsTests
{
    static void RunSaiContentTests()
    {
        Run("hero: Sai Shadestorm starts as a Death Knight; original powers/treasures, final costs/stats; tokens; no custom text", TestSaiHero, SaiContent.Hero);
        Run("hero power: Ghoul Blitz (2/1 Charge Ghoul, no Reborn, attacks at once, dies at end of turn; Corpses; board; silence/bounce/transform; twice)", TestGhoulBlitz, SaiContent.GhoulBlitz);
        Run("hero power: Gathering Storm (a real Corpse + a draw; full board, full hand, empty deck/fatigue, existing Corpses; both seats)", TestGatheringStorm, SaiContent.GatheringStorm);
        Run("hero power: Lichborne Might (friendly only, +3/+3 real stats, dies at end of turn; Deathrattle, Reborn, Divine Shield, silence, bounce, transform, twice)", TestLichborneMight, SaiContent.LichborneMight);
        Run("hero powers: Sai's powers played by SoloStone's real AI (BotDriver) with Corpses enabled", TestSaiRealAi, SaiContent.GhoulBlitz);
        Run("treasure: Gluth (5 Mana 4/2; other friendly Undead +2/+1 and real Reborn, once; not itself, not others; Reborn returns)", TestGluth, SaiContent.Gluth);
        Run("treasure: Glaciaxe (3/2; breaks -> 2/3 Windfury Wings; Wings breaks -> three 1/1 Reborn Zombies; board; replacement)", TestGlaciaxe, SaiContent.Glaciaxe);
        Run("treasure: Remembrance of Ice (only YOUR Frost spells' kills this game; Spell Damage; destroy; opponent/non-Frost/freeze excluded; board)", TestRemembranceOfIce, SaiContent.RemembranceOfIce);
        Run("treasure: Unholy Embrace (spend up to 10 real Corpses, one Standard Unholy Rune card each; 0/1/5/10/15; full hand)", TestUnholyEmbrace, SaiContent.UnholyEmbrace);
        Run("treasure: Gluth-sicle (7 Mana 6/4; two Undead from the ACTUAL deck to the board, Frozen; 0-3 in deck; board limit; Rush)", TestGluthSicle, SaiContent.GluthSicle);
        Run("treasure: Inexorable Ghoul (5/5 Rush; Revive (2): a new Dormant Ghoul in its slot, awakens after 2 of its turns; cycles; silence/transform/bounce; board; AI)", TestInexorableGhoul, SaiContent.InexorableGhoul);
        Run("death knight: runes in Duels decks (10 sets legal, >3 refused with a message, mixed runes, engine rule agreement, AI decks, buckets, save)", TestDuelsRunes, null);
        Run("death knight: Corpses per player (friendly/enemy deaths, simultaneous deaths, no-Corpse tag, spending at 0 / not enough)", TestCorpses, null);
    }

    static void RunSaiRunTests()
    {
        Run("death knight: AI Death Knight opponents and Death Knight buckets stay within 3 runes; the run saves its rune set", TestDuelsRunesInRuns, null);
        Run("heroes 0.16: a Sai run (in the full roster, 3 powers + 6 treasures, rune-legal deck, Corpses on, engine game, save/load, native records)", SaiRun, null);
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------

    /// <summary>A Sai game with Corpses enabled (as every Duels match: MatchConfigurator), history on.</summary>
    static Game SaiGame(string power, bool aiSeat = false, IList<string> deck = null, IList<string> opponentDeck = null)
    {
        var heroCard = EngineCards.HeroForMatch(catalog.Card(SaiContent.Hero), catalog.Card(power), 30);
        heroCard.Implemented = true;
        var mine = MatchConfigurator.Cards(deck ?? Enumerable.Repeat(filler, 20).ToList());
        var theirs = MatchConfigurator.Cards(opponentDeck ?? Enumerable.Repeat(filler, 20).ToList());
        var config = new GameConfig
        {
            Player1HeroClass = aiSeat ? CardClass.WARRIOR : CardClass.DEATHKNIGHT, Player2HeroClass = aiSeat ? CardClass.DEATHKNIGHT : CardClass.WARRIOR,
            Player1Deck = aiSeat ? theirs : mine, Player2Deck = aiSeat ? mine : theirs,
            FormatType = FormatType.FT_WILD, StartPlayer = aiSeat ? 2 : 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false, RandomSeed = 23,
            EnableCorpses = true
        };
        if (aiSeat) config.Player2HeroCard = heroCard; else config.Player1HeroCard = heroCard;
        var g = new Game(config);
        g.StartGame();
        Mana(g.CurrentPlayer, 10);
        return g;
    }

    static int Corpses(Controller p) { return CorpseRules.Available(p); }

    static string Undead(Func<Card, bool> extra = null)
    {
        var c = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.IsRace(Race.UNDEAD) && !k.IsRace(Race.ALL)
                && k[GameTag.REBORN] == 0 && k[GameTag.DIVINE_SHIELD] == 0 && k[GameTag.TAUNT] == 0 && k.Health >= 2 && (extra == null ? k.Power == null : extra(k)))
            .OrderBy(k => k.Cost).ThenBy(k => k.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(c != null, "no engine Undead minion for the test");
        return c.Id;
    }

    static string NotUndead() { return filler; }

    static void KillNow(Game g, Minion m) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }

    // ---- hero ----------------------------------------------------------------------------------------------------------

    static void TestSaiHero()
    {
        var hero = catalog.Hero(SaiContent.Hero);
        Check(hero.GuestHeroId == 369 && hero.Powers.SequenceEqual(SaiContent.Powers) && hero.InactivePowers.Count == 0, "powers " + string.Join(",", hero.Powers.ToArray()));
        Check(hero.Treasures.OrderBy(x => x).SequenceEqual(SaiContent.Treasures.OrderBy(x => x)), "treasures");
        Check(EnginePool.HeroClasses(catalog.Card(SaiContent.Hero)).SequenceEqual(new[] { "DEATHKNIGHT" }), "class");
        foreach (var id in SaiContent.Powers.Concat(SaiContent.Treasures))
            Check(!ContentRegistry.CustomNames.ContainsKey(id) && !ContentRegistry.CustomTexts.ContainsKey(id), id + " custom text");
        foreach (var power in SaiContent.Powers)
        {
            var g = SaiGame(power);
            Check(g.Player1.Hero.Card.Id == SaiContent.Hero && g.Player1.HeroClass == CardClass.DEATHKNIGHT && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
        Func<string, Card> C = Cards.FromId;
        Check(SaiContent.Powers.All(p => C(p).Cost == 2), "powers cost 2 (Lichborne Might 26.0.4)");
        var ghoul = C(SaiContent.RelentlessGhoul);
        Check(ghoul.ATK == 2 && ghoul.Health == 1 && ghoul[GameTag.CHARGE] == 1 && ghoul[GameTag.REBORN] == 0 && ghoul.IsRace(Race.UNDEAD) && ghoul[(GameTag)2217] == 0, "Relentless Ghoul 2/1 Charge Undead, no Reborn, leaves a Corpse");
        var gluth = C(SaiContent.Gluth);
        Check(gluth.Cost == 5 && gluth.ATK == 4 && gluth.Health == 2 && gluth.IsRace(Race.UNDEAD) && gluth.IsRace(Race.BEAST) && gluth[GameTag.REBORN] == 0, "Gluth 5 Mana 4/2 Undead Beast: " + gluth.Cost + " " + gluth.ATK + "/" + gluth.Health + " races " + string.Join(",", gluth.Races.Select(x => x.ToString()).ToArray()));
        var axe = C(SaiContent.Glaciaxe); var wings = C(SaiContent.WingsOfGlaciaxe); var zombie = C(SaiContent.ShamblingZombie);
        Check(axe.Type == CardType.WEAPON && axe.Cost == 4 && axe.ATK == 3 && axe[GameTag.DURABILITY] == 2, "Glaciaxe 4 Mana 3/2 (durability " + axe[GameTag.DURABILITY] + ")");
        Check(wings.Type == CardType.WEAPON && wings.ATK == 2 && wings[GameTag.DURABILITY] == 3 && wings[GameTag.WINDFURY] == 1 && wings[GameTag.REBORN] == 0, "Wings of Glaciaxe 2/3 Windfury (final 26.6.2)");
        Check(zombie.ATK == 1 && zombie.Health == 1 && zombie[GameTag.REBORN] == 1 && zombie.IsRace(Race.UNDEAD), "Shambling Zombie 1/1 Reborn Undead");
        Check(C(SaiContent.RemembranceOfIce).Cost == 6 && C(SaiContent.RemembranceOfIce)[GameTag.SPELL_SCHOOL] == SaiContent.FrostSchool, "Remembrance 6 Mana Frost");
        Check(C(SaiContent.UnholyEmbrace).Cost == 4, "Unholy Embrace 4");
        var sicle = C(SaiContent.GluthSicle);
        Check(sicle.Cost == 7 && sicle.ATK == 6 && sicle.Health == 4 && sicle.IsRace(Race.UNDEAD) && sicle.IsRace(Race.BEAST), "Gluth-sicle 7 Mana 6/4 Undead Beast");
        var ig = C(SaiContent.InexorableGhoul);
        Check(ig.Cost == 5 && ig.ATK == 5 && ig.Health == 5 && ig[GameTag.RUSH] == 1 && ig.IsRace(Race.UNDEAD), "Inexorable Ghoul 5 Mana 5/5 Rush Undead");
        Check(C(DuelsRevive.RevivingEnchantment).Type == CardType.ENCHANTMENT && DuelsRevive.Installed && DuelsRevive.Turns[SaiContent.InexorableGhoul] == 2, "Revive setup");
    }

    // ---- Ghoul Blitz -----------------------------------------------------------------------------------------------------

    static Minion BlitzGhoul(Game g, Controller p)
    {
        var before = new HashSet<int>(p.BoardZone.Select(m => m.Id));
        PowerKeep(g, p);
        var made = p.BoardZone.FirstOrDefault(x => !before.Contains(x.Id));
        Check(made != null && made.Card.Id == SaiContent.RelentlessGhoul, "no Relentless Ghoul");
        return made;
    }

    static void TestGhoulBlitz()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            var g = SaiGame(SaiContent.GhoulBlitz, ai);
            var p = g.CurrentPlayer;
            int corpses = Corpses(p);
            var ghoul = BlitzGhoul(g, p);
            Check(ghoul.AttackDamage == 2 && ghoul.Health == 1 && ghoul.HasCharge && ghoul[GameTag.REBORN] == 0 && ghoul.IsRace(Race.UNDEAD), seat + "2/1 Charge, no Reborn");
            int hp = p.Opponent.Hero.Health;
            Process(g, p.Options().OfType<MinionAttackTask>().First(o => o.Source == ghoul && o.Target == p.Opponent.Hero));
            Check(p.Opponent.Hero.Health == hp - 2, seat + "immediate attack");
            Check(Corpses(p) == corpses, seat + "Corpse before death");
            EndTurn(g);
            Check(ghoul.Zone == p.GraveyardZone && Corpses(p) == corpses + 1, seat + "dies at end of turn, one Corpse (" + Corpses(p) + ")");
            Check(!p.BoardZone.Any(m => m.Card.Id == SaiContent.RelentlessGhoul), seat + "a Ghoul came back (Reborn?)");
        }
        // killed in combat: one Corpse, nothing more at end of turn
        {
            var g = SaiGame(SaiContent.GhoulBlitz);
            var p = g.Player1;
            var foe = ToBoard(p.Opponent, BigMinion(6));
            int c0 = Corpses(p);
            var ghoul = BlitzGhoul(g, p);
            Process(g, p.Options().OfType<MinionAttackTask>().First(o => o.Source == ghoul && o.Target == foe));
            Check(ghoul.Zone == p.GraveyardZone && Corpses(p) == c0 + 1, "combat death Corpse " + Corpses(p));
            EndTurn(g);
            Check(Corpses(p) == c0 + 1, "a second Corpse at end of turn");
        }
        // board: one slot -> summon, full -> unusable; silence -> survives; bounce -> replayed dies; transform -> survives; twice
        {
            var g = SaiGame(SaiContent.GhoulBlitz);
            var p = g.Player1;
            for (int i = 0; i < 6; i++) ToBoard(p, filler);
            BlitzGhoul(g, p);
            Refill(p);
            p.Hero.HeroPower.IsExhausted = false;
            Check(!p.Options().OfType<HeroPowerTask>().Any(), "usable with a full board");
            var g2 = SaiGame(SaiContent.GhoulBlitz);
            var q = g2.Player1;
            var silenced = BlitzGhoul(g2, q);
            silenced.Silence();
            q.Hero.HeroPower.IsExhausted = false;   // "used multiple times through other effects"
            var bounced = BlitzGhoul(g2, q);
            q.Hero.HeroPower.IsExhausted = false;
            var transformed = BlitzGhoul(g2, q);
            q.Hero.HeroPower.IsExhausted = false;
            var plain = BlitzGhoul(g2, q);
            TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.ReturnHandTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g2, q, q.Hero, bounced);
            Check(bounced.Zone == q.HandZone, "bounce");
            Generic.ChangeEntityBlock(q, transformed, Cards.FromId(filler), true);
            int c0 = Corpses(q);
            EndTurn(g2);
            Check(silenced.Zone == q.BoardZone && transformed.Zone == q.BoardZone && plain.Zone == q.GraveyardZone && bounced.Zone == q.HandZone, "silence/transform survive, plain dies");
            Check(Corpses(q) == c0 + 1, "Corpses after end of turn " + (Corpses(q) - c0));
            EndTurn(g2);
            PlayKeep(g2, q, bounced, null);
            Check(bounced.Zone == q.BoardZone && bounced.HasCharge, "replayed Ghoul");
            EndTurn(g2);
            Check(bounced.Zone == q.GraveyardZone, "replayed Ghoul did not die at end of turn");
        }
    }

    // ---- Gathering Storm ------------------------------------------------------------------------------------------------

    static void TestGatheringStorm()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            var g = SaiGame(SaiContent.GatheringStorm, ai);
            var p = g.CurrentPlayer;
            int c0 = Corpses(p), hand = p.HandZone.Count, deck = p.DeckZone.Count;
            int mark = g.PowerHistory.Full.Count;
            PowerKeep(g, p);
            Check(Corpses(p) == c0 + 1 && p[GameTag.CORPSES] == c0 + 1, seat + "Corpse " + Corpses(p));
            Check(p.HandZone.Count == hand + 1 && p.DeckZone.Count == deck - 1, seat + "draw");
            Check(Rows(g, mark).OfType<PowerHistoryTagChange>().Any(r => r.EntityId == p.Id && r.Tag == GameTag.CORPSES && r.Value == c0 + 1), seat + "no CORPSES row for the client");
            // full board: still usable (26.6.2)
            NextOwnTurn(g);
            while (!p.BoardZone.IsFull) ToBoard(p, filler);
            PowerKeep(g, p);
            Check(Corpses(p) == c0 + 2, seat + "full board");
            // full hand: the drawn card burns, the Corpse is gained, the power is used
            NextOwnTurn(g);
            while (!p.HandZone.IsFull) ToHand(p, filler);
            deck = p.DeckZone.Count;
            PowerKeep(g, p);
            Check(Corpses(p) == c0 + 3 && p.HandZone.Count == 10 && p.DeckZone.Count == deck - 1, seat + "full hand");
            // high Corpse count
            CorpseRules.Gain(p, 40);
            NextOwnTurn(g);
            PowerKeep(g, p);
            Check(Corpses(p) == c0 + 44, seat + "high count " + Corpses(p));
        }
        // empty deck: fatigue
        {
            var g = SaiGame(SaiContent.GatheringStorm, false, new List<string> { filler });
            var p = g.Player1;
            foreach (var c in p.DeckZone.ToList()) p.DeckZone.Remove(c);
            int hp = p.Hero.Health, c0 = Corpses(p);
            PowerKeep(g, p);
            Check(p.Hero.Health < hp && Corpses(p) == c0 + 1, "fatigue " + hp + " -> " + p.Hero.Health);
        }
    }

    // ---- Lichborne Might -------------------------------------------------------------------------------------------------

    static void TestLichborneMight()
    {
        var g = SaiGame(SaiContent.LichborneMight);
        var p = g.Player1;
        var foe = ToBoard(p.Opponent, filler);
        var m = ToBoard(p, filler);
        Refill(p);
        Check(!p.Options().OfType<HeroPowerTask>().Any(o => o.Target == foe) && !p.Options().OfType<HeroPowerTask>().Any(o => o.Target == p.Hero), "enemy/hero targetable");
        int a = m.AttackDamage, h = m.Health, c0 = Corpses(p);
        int mark = g.PowerHistory.Full.Count;
        PowerKeep(g, p, m);
        Check(m.AttackDamage == a + 3 && m.Health == h + 3, "+3/+3: " + m.AttackDamage + "/" + m.Health);
        Check(Rows(g, mark).OfType<PowerHistorySubSpellStart>().Any(x => x.SpellPrefabGuid == SaiContent.NecroticBuff && x.Targets.SequenceEqual(new[] { m.Id })), "buff effect");
        Check(m.AppliedEnchantments.Any(e => e.Card.Id == SaiContent.LichborneE), "client enchantment");
        EndTurn(g);
        Check(m.Zone == p.GraveyardZone && Corpses(p) == c0 + 1, "dies at end of turn, one Corpse");
        Check(foe.Zone == p.Opponent.BoardZone, "an unrelated minion died");
        // Deathrattle, Reborn, Divine Shield, two buffs, silence, bounce, transform, target dies early
        var g2 = SaiGame(SaiContent.LichborneMight);
        var q = g2.Player1;
        var golem = ToBoard(q, HarvestGolem);
        var reborn = ToBoard(q, SaiContent.ShamblingZombie);
        var shield = ToBoard(q, EngineByName("Argent Squire"));
        var silenced = ToBoard(q, filler);
        var bounced = ToBoard(q, filler);
        var transformed = ToBoard(q, filler);
        var early = ToBoard(q, filler);
        foreach (var t in new[] { golem, reborn, shield, silenced, bounced, transformed, early }) { q.Hero.HeroPower.IsExhausted = false; PowerKeep(g2, q, t); }
        q.Hero.HeroPower.IsExhausted = false; PowerKeep(g2, q, golem);   // twice on the golem
        Check(golem.AttackDamage == golem.Card.ATK + 6 && golem.Health == golem.Card.Health + 6, "two buffs +6/+6");
        silenced.Silence();
        Check(silenced.AttackDamage == silenced.Card.ATK, "silence removes the buff");
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.ReturnHandTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g2, q, q.Hero, bounced);
        Generic.ChangeEntityBlock(q, transformed, Cards.FromId(filler), true);
        KillNow(g2, early);
        int c1 = Corpses(q);
        EndTurn(g2);
        Check(golem.Zone == q.GraveyardZone && q.BoardZone.Any(x => x.Card.Id != golem.Card.Id && x.Card.Name.Contains("Golem")), "Deathrattle after Lichborne death");
        Check(reborn.Zone == q.GraveyardZone && q.BoardZone.Any(x => x.Card.Id == SaiContent.ShamblingZombie && x.Health == 1 && x[GameTag.REBORN] == 0), "Reborn returned");
        Check(shield.Zone == q.GraveyardZone, "Divine Shield saved it (destroy ignores shields)");
        Check(silenced.Zone == q.BoardZone && bounced.Zone == q.HandZone && transformed.Zone == q.BoardZone, "silence/bounce/transform survive");
        Check(Corpses(q) == c1 + 3, "Corpses " + (Corpses(q) - c1) + " (golem, zombie, squire)");
    }

    // ---- real AI ----------------------------------------------------------------------------------------------------------

    static void TestSaiRealAi()
    {
        var undead = Undead();
        foreach (var power in SaiContent.Powers)
        {
            var deck = Enumerable.Repeat(undead, 10).Concat(Enumerable.Repeat(filler, 10)).ToList();
            var g = SaiGame(power, true, deck);
            var ai = g.CurrentPlayer;
            var budget = BotBudget.ForStars(30).WithoutClock();
            Func<FairBotState, PilotDecision> search = state => PilotDecision.From(BotSearch.Choose(state, budget));
            int index = 0, guard = 0, powers = 0;
            for (int turn = 0; turn < 3 && g.State != State.COMPLETE; turn++)
            {
                Mana(ai, 10);
                while (g.CurrentPlayer == ai && g.State != State.COMPLETE && ++guard < 400)
                {
                    var open = g.GetPendingDecisions().FirstOrDefault(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
                    if (open != null) { AnswerAnyChoice(g); continue; }
                    var result = BotDriver.Decide(g, ai.PlayerId, DeckStyle.Tempo, search, ref index);
                    if (result.Item1 is HeroPowerTask) powers++;
                    if (!g.Process(result.Item1)) g.Process(EndTurnTask.Any(ai));
                    Check(Corpses(ai) >= 0 && ai.RemainingMana >= 0, power + ": state");
                }
                if (g.State == State.COMPLETE) break;
                EndTurn(g);
            }
            Check(powers > 0, power + ": the AI never used it");
        }
    }

    // ---- Gluth -----------------------------------------------------------------------------------------------------------

    static void TestGluth()
    {
        var g = SaiGame(SaiContent.GhoulBlitz);
        var p = g.Player1;
        var u1 = ToBoard(p, Undead());
        var u2 = ToBoard(p, SaiContent.ShamblingZombie);   // already has Reborn
        var other = ToBoard(p, NotUndead());
        var enemyUndead = ToBoard(p.Opponent, Undead());
        int a1 = u1.AttackDamage, h1 = u1.Health;
        var gluth = (Minion)PlayKeep(g, p, SaiContent.Gluth);
        Check(gluth.AttackDamage == 4 && gluth.Health == 2 && gluth[GameTag.REBORN] == 0, "Gluth itself changed: " + gluth.AttackDamage + "/" + gluth.Health + " reborn " + gluth[GameTag.REBORN] + " zone " + gluth.Zone);
        Check(u1.AttackDamage == a1 + 2 && u1.Health == h1 + 1 && u1[GameTag.REBORN] == 1, "Undead +2/+1 Reborn");
        Check(u2.AttackDamage == 3 && u2.Health == 2 && u2[GameTag.REBORN] == 1, "existing Reborn: still one Reborn " + u2[GameTag.REBORN]);
        Check(other.AttackDamage == other.Card.ATK && other[GameTag.REBORN] == 0 && enemyUndead.AttackDamage == enemyUndead.Card.ATK, "others changed");
        // the Reborn works: it returns once with 1 Health and without the buff
        int c0 = Corpses(p);
        KillNow(g, u1);
        var back = p.BoardZone.FirstOrDefault(m => m.Card.Id == u1.Card.Id && m != u1);
        Check(back != null && back.Health == 1 && back[GameTag.REBORN] == 0 && back.AttackDamage == back.Card.ATK, "Reborn copy " + (back == null ? "none" : back.AttackDamage + "/" + back.Health));
        Check(Corpses(p) == c0 + 1, "Corpse from the Reborn death");
        KillNow(g, back);
        Check(!p.BoardZone.Any(m => m.Card.Id == u1.Card.Id), "reborn twice");
        // silence removes both
        var g2 = SaiGame(SaiContent.GhoulBlitz);
        var q = g2.Player1;
        var s = ToBoard(q, Undead());
        PlayKeep(g2, q, SaiContent.Gluth);
        s.Silence();
        Check(s[GameTag.REBORN] == 0 && s.AttackDamage == s.Card.ATK, "silence keeps Gluth's buff");
    }

    // ---- Glaciaxe --------------------------------------------------------------------------------------------------------

    static void TestGlaciaxe()
    {
        var g = SaiGame(SaiContent.GhoulBlitz);
        var p = g.Player1;
        PlayKeep(g, p, SaiContent.Glaciaxe);
        Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == SaiContent.Glaciaxe && p.Hero.Weapon.AttackDamage == 3 && p.Hero.Weapon.Durability == 2, "Glaciaxe 3/2");
        Check(HeroAttacksLeft(g, p) == 1, "Glaciaxe attack 1");
        Check(p.Hero.Weapon.Card.Id == SaiContent.Glaciaxe && p.Hero.Weapon.Durability == 1, "Glaciaxe after one attack");
        NextOwnTurn(g);
        // the second attack breaks Glaciaxe; its Deathrattle equips Wings (Windfury), so the hero, who attacked once this turn,
        // may attack once more with Wings (the engine's attack-limit rule)
        Check(HeroAttacksLeft(g, p) == 2, "Glaciaxe last attack + one Wings attack");
        Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == SaiContent.WingsOfGlaciaxe && p.Hero.Weapon.AttackDamage == 2 && p.Hero.Weapon.Durability == 2, "Wings 2/3 equipped, one used: "
            + (p.Hero.Weapon == null ? "none" : p.Hero.Weapon.Card.Id + " " + p.Hero.Weapon.AttackDamage + "/" + p.Hero.Weapon.Durability));
        Check(p.GraveyardZone.Count(x => x.Card.Id == SaiContent.Glaciaxe) == 1 && g.IdEntityDic.Values.OfType<Weapon>().Count(w => w.Controller == p && w.Card.Id == SaiContent.WingsOfGlaciaxe) == 1, "exactly one Glaciaxe broke, one Wings");
        NextOwnTurn(g);
        Check(HeroAttacksLeft(g, p) == 2, "Wings Windfury: two attacks (breaks on the second)");
        Check(p.Hero.Weapon == null, "a weapon after Wings broke");
        var zombies = p.BoardZone.Where(m => m.Card.Id == SaiContent.ShamblingZombie).ToList();
        Check(zombies.Count == 3 && zombies.All(z => z.AttackDamage == 1 && z.Health == 1 && z[GameTag.REBORN] == 1), "three 1/1 Reborn Zombies (" + zombies.Count + ")");
        KillNow(g, zombies[0]);
        Check(p.BoardZone.Count(m => m.Card.Id == SaiContent.ShamblingZombie) == 3, "Zombie Reborn");
        // full board: Wings' Zombies stop at the limit
        var g2 = SaiGame(SaiContent.GhoulBlitz);
        var q = g2.Player1;
        for (int i = 0; i < 6; i++) ToBoard(q, filler);
        PlayKeep(g2, q, SaiContent.WingsOfGlaciaxe);
        q.Hero.Weapon.Durability = 1;
        HeroAttacksLeft(g2, q);
        Check(q.BoardZone.Count == 7 && q.BoardZone.Count(m => m.Card.Id == SaiContent.ShamblingZombie) == 1, "full board zombies");
        // replaced by another weapon: exactly one weapon afterwards, never a loop
        var g3 = SaiGame(SaiContent.GhoulBlitz);
        var r = g3.Player1;
        PlayKeep(g3, r, SaiContent.Glaciaxe);
        PlayKeep(g3, r, EngineByName("Fiery War Axe"));
        int weapons = g3.IdEntityDic.Values.OfType<Weapon>().Count(w => w.Controller == r && w.Zone != null && w.Zone.Type == Zone.PLAY);
        Check(r.Hero.Weapon != null && weapons <= 1, "weapons in play " + weapons);
        Check(r.GraveyardZone.Any(x => x.Card.Id == SaiContent.Glaciaxe), "replaced Glaciaxe is destroyed");
        Console.WriteLine("     Glaciaxe replaced by Fiery War Axe -> equipped: " + r.Hero.Weapon.Card.Id + " (engine Deathrattle timing)");
    }

    // ---- Remembrance of Ice ----------------------------------------------------------------------------------------------

    static void TestRemembranceOfIce()
    {
        string frostbolt = EngineByName("Frostbolt"), fireball = EngineByName("Fireball"), frostNova = EngineByName("Frost Nova");
        Check(Cards.FromId(frostbolt)[GameTag.SPELL_SCHOOL] == SaiContent.FrostSchool && Cards.FromId(fireball)[GameTag.SPELL_SCHOOL] != SaiContent.FrostSchool, "schools");
        string small = OneHealthMinion();
        var g = SaiGame(SaiContent.GhoulBlitz);
        var p = g.Player1; var o = p.Opponent;
        // 1. my Frostbolt kills an enemy minion -> counts; 2. my Fireball kill -> no; 3. Frost Nova freeze + combat kill -> no
        var e1 = ToBoard(o, small);
        PlayKeep(g, p, frostbolt, e1);
        var e2 = ToBoard(o, small);
        PlayKeep(g, p, fireball, e2);
        var e3 = ToBoard(o, filler);
        PlayKeep(g, p, frostNova);
        Check(e3.IsFrozen, "frozen");
        KillNow(g, e3);
        // 4. Spell Damage-enhanced Frostbolt kills a 4-Health minion -> counts
        var geo = ToBoard(p, EngineByName("Kobold Geomancer"));
        var four = ToBoard(o, Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Health == 4 && k.Power == null && k[GameTag.DIVINE_SHIELD] == 0 && k[GameTag.TAUNT] == 0)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id);
        PlayKeep(g, p, frostbolt, four);
        Check(four.Zone == o.GraveyardZone, "Spell Damage Frostbolt kill");
        KillNow(g, geo);
        // 5. the opponent's Frostbolt kills MY minion -> never counts (27.4.2 fix)
        EndTurn(g);
        var mine = ToBoard(p, small);
        PlayKeep(g, o, frostbolt, mine);
        Check(mine.Zone == p.GraveyardZone, "opponent kill");
        EndTurn(g);
        var kills = SaiContent.FrostKills(g, p);
        Check(kills.Count == 2 && kills.Select(k => k.Id).OrderBy(x => x).SequenceEqual(new[] { small, four.Card.Id }.OrderBy(x => x)), "kills " + string.Join(",", kills.Select(k => k.Id).ToArray()));
        Check(SaiContent.FrostKills(g, o).Count == 1, "the opponent's own Frost kill list");
        int mark = g.PowerHistory.Full.Count;
        var before = new HashSet<int>(p.BoardZone.Select(m => m.Id));
        PlayKeep(g, p, SaiContent.RemembranceOfIce);
        var back = p.BoardZone.Where(m => !before.Contains(m.Id)).ToList();
        Check(back.Count == 2 && back.Select(m => m.Card.Id).OrderBy(x => x).SequenceEqual(new[] { small, four.Card.Id }.OrderBy(x => x)) && back.All(m => m.Health == m.Card.Health && m.Controller == p),
            "resurrected " + string.Join(",", back.Select(m => m.Card.Id).ToArray()));
        Check(Rows(g, mark).OfType<PowerHistorySubSpellStart>().Count(x => x.SpellPrefabGuid == SaiContent.SpawnFromCorpse) == 2, "resurrect effects");
        Check(!p.BoardZone.Any(m => m.Card.Id == fireball) && o.BoardZone.All(m => m.Id != e1.Id), "wrong entity resurrected");
        // a second cast resurrects them again (kills this game, not consumed); full board limits it
        var g2 = SaiGame(SaiContent.GhoulBlitz);
        var q = g2.Player1;
        for (int i = 0; i < 4; i++) { var t = ToBoard(q.Opponent, small); PlayKeep(g2, q, frostbolt, t); }
        for (int i = 0; i < 5; i++) ToBoard(q, filler);
        PlayKeep(g2, q, SaiContent.RemembranceOfIce);
        Check(q.BoardZone.Count == 7 && q.BoardZone.Count(m => m.Card.Id == small) == 2, "full board: two of four");
        // a Reborn minion killed twice by Frost spells comes back twice
        var g3 = SaiGame(SaiContent.GhoulBlitz);
        var r = g3.Player1;
        var z = ToBoard(r.Opponent, SaiContent.ShamblingZombie);
        PlayKeep(g3, r, frostbolt, z);
        var z2 = r.Opponent.BoardZone.First(m => m.Card.Id == SaiContent.ShamblingZombie);
        PlayKeep(g3, r, frostbolt, z2);
        Check(SaiContent.FrostKills(g3, r).Count == 2, "Reborn deaths counted " + SaiContent.FrostKills(g3, r).Count);
        PlayKeep(g3, r, SaiContent.RemembranceOfIce);
        Check(r.BoardZone.Count(m => m.Card.Id == SaiContent.ShamblingZombie && m[GameTag.REBORN] == 1) == 2, "two fresh Zombies with Reborn");
        // nothing killed: nothing happens
        var g4 = SaiGame(SaiContent.GhoulBlitz);
        PlayKeep(g4, g4.Player1, SaiContent.RemembranceOfIce);
        Check(g4.Player1.BoardZone.Count == 0, "empty history");
    }

    // ---- Unholy Embrace ---------------------------------------------------------------------------------------------------

    static void TestUnholyEmbrace()
    {
        var pool = SaiContent.UnholyRuneCards();
        Check(pool.Count >= 5 && pool.All(k => k.Class == CardClass.DEATHKNIGHT && k[GameTag.COST_UNHOLY] > 0 && DuelsGenerationPool.Ineligible(k) == null), "pool " + pool.Count);
        Console.WriteLine("     Unholy Rune pool: " + pool.Count + " Standard Death Knight cards (" + pool.Count(k => k[GameTag.COST_BLOOD] + k[GameTag.COST_FROST] > 0) + " multi-rune)");
        foreach (int start in new[] { 0, 1, 5, 10, 15 })
        {
            var g = SaiGame(SaiContent.GhoulBlitz);
            var p = g.Player1;
            ClearHand(p);
            CorpseRules.Gain(p, start);
            int spentBefore = p[GameTag.CORPSES_SPENT_THIS_GAME];
            int mark = g.PowerHistory.Full.Count;
            PlayKeep(g, p, SaiContent.UnholyEmbrace);
            int n = Math.Min(10, start);
            Check(Corpses(p) == start - n && p[GameTag.CORPSES_SPENT_THIS_GAME] == spentBefore + n, start + ": Corpses left " + Corpses(p));
            Check(p.HandZone.Count == n && p.HandZone.All(c => pool.Any(k => k.Id == c.Card.Id)), start + ": cards " + p.HandZone.Count);
            if (n > 0) Check(Rows(g, mark).OfType<PowerHistorySubSpellStart>().Any(x => x.SpellPrefabGuid == SaiContent.ConsumeCorpse) && Rows(g, mark).OfType<PowerHistoryTagChange>().Any(r => r.EntityId == p.Id && r.Tag == GameTag.CORPSES_SPENT_THIS_GAME), start + ": rows");
        }
        // nearly full hand: all Corpses spent, only the cards that fit arrive
        var g2 = SaiGame(SaiContent.GhoulBlitz);
        var q = g2.Player1;
        ClearHand(q);
        for (int i = 0; i < 7; i++) ToHand(q, filler);
        CorpseRules.Gain(q, 6);
        PlayKeep(g2, q, SaiContent.UnholyEmbrace);
        Check(Corpses(q) == 0 && q.HandZone.Count == 10, "full hand: Corpses " + Corpses(q) + " hand " + q.HandZone.Count);
    }

    // ---- Gluth-sicle -------------------------------------------------------------------------------------------------------

    static void TestGluthSicle()
    {
        string undead = Undead();
        foreach (int count in new[] { 0, 1, 2, 3 })
        {
            var deck = Enumerable.Repeat(undead, count).Concat(Enumerable.Repeat(filler, 10)).ToList();
            var g = SaiGame(SaiContent.GhoulBlitz, false, deck);
            var p = g.Player1;
            var inDeck = p.DeckZone.Where(e => e.Card.IsRace(Race.UNDEAD)).Select(e => e.Id).ToList();
            int deckCount = p.DeckZone.Count;
            var sicle = (Minion)PlayKeep(g, p, SaiContent.GluthSicle);
            var summoned = p.BoardZone.Where(m => m != sicle).ToList();
            int expect = Math.Min(2, inDeck.Count);
            Check(summoned.Count == expect && summoned.All(m => inDeck.Contains(m.Id) && m.IsFrozen && m.Controller == p), count + ": summoned " + summoned.Count);
            Check(p.DeckZone.Count == deckCount - expect && !p.DeckZone.Any(e => summoned.Any(m => m.Id == e.Id)), count + ": deck " + p.DeckZone.Count);
            Check(!sicle.IsFrozen && sicle.AttackDamage == 6 && sicle.Health == 4, count + ": Gluth-sicle frozen");
        }
        // board: one free slot
        {
            var g = SaiGame(SaiContent.GhoulBlitz, false, Enumerable.Repeat(filler, 5).Concat(Enumerable.Repeat(undead, 3)).Concat(Enumerable.Repeat(filler, 5)).ToList());
            var p = g.Player1;
            Check(p.DeckZone.Count(e => e.Card.IsRace(Race.UNDEAD)) >= 1, "setup: no Undead left in the deck");
            for (int i = 0; i < 5; i++) ToBoard(p, filler);
            int deck = p.DeckZone.Count;
            PlayKeep(g, p, SaiContent.GluthSicle);
            Check(p.BoardZone.Count == 7 && p.DeckZone.Count == deck - 1, "one slot: board " + p.BoardZone.Count + " deck " + deck + " -> " + p.DeckZone.Count);
        }
        // Rush Undead: frozen, cannot attack, thaws by the engine's rule
        var rushId = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.IsRace(Race.UNDEAD) && k[GameTag.RUSH] == 1)
            .OrderBy(k => k.Id, StringComparer.Ordinal).Select(k => k.Id).FirstOrDefault();
        if (rushId != null)
        {
            var g = SaiGame(SaiContent.GhoulBlitz, false, Enumerable.Repeat(filler, 6).Concat(new[] { rushId }).Concat(Enumerable.Repeat(filler, 6)).ToList());
            var p = g.Player1;
            PlayKeep(g, p, SaiContent.GluthSicle);
            var rush = p.BoardZone.FirstOrDefault(m => m.Card.Id == rushId);
            Check(rush != null && rush.IsFrozen && !p.Options().OfType<MinionAttackTask>().Any(o => o.Source == rush), "a frozen Rush minion attacks: " + (rush == null ? "not summoned" : "frozen " + rush.IsFrozen + " options " + p.Options().OfType<MinionAttackTask>().Count(o => o.Source == rush) + " board " + string.Join(",", p.BoardZone.Select(x => x.Card.Id).ToArray())));
            NextOwnTurn(g);
            NextOwnTurn(g);
            Check(!rush.IsFrozen, "never thaws");
        }
    }

    // ---- Inexorable Ghoul ---------------------------------------------------------------------------------------------------

    static Minion DormantGhoul(Controller p) { return p.BoardZone.FirstOrDefault(m => m.Card.Id == SaiContent.InexorableGhoul && m.IsDormant); }

    static void TestInexorableGhoul()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            var g = SaiGame(SaiContent.GhoulBlitz, ai);
            var p = g.CurrentPlayer;
            var foe = ToBoard(p.Opponent, filler);
            ToBoard(p, filler);
            var ghoul = (Minion)PlayKeep(g, p, SaiContent.InexorableGhoul);
            int slot = ghoul.ZonePosition;
            Check(p.Options().OfType<MinionAttackTask>().Any(o => o.Source == ghoul && o.Target == foe) && !p.Options().OfType<MinionAttackTask>().Any(o => o.Source == ghoul && o.Target is Hero), seat + "Rush");
            int c0 = Corpses(p), mark = g.PowerHistory.Full.Count;
            KillNow(g, ghoul);
            var d = DormantGhoul(p);
            Check(ghoul.Zone == p.GraveyardZone && d != null && d.Id != ghoul.Id && d.ZonePosition == slot, seat + "a new Dormant Ghoul in its slot");
            Check(d.Untouchable && d[GameTag.DORMANT] == 1 && DormantRules.TurnsRemaining(d) == 2 && d.AttackDamage == 5 && d.Health == 5, seat + "Dormant (2)");
            Check(Corpses(p) == c0 + 1, seat + "one Corpse");
            Check(Rows(g, mark).OfType<PowerHistoryFullEntity>().Any(x => x.Entity.Id == d.Id), seat + "client gets the new entity");
            Check(d.AppliedEnchantments.Any(e => e.Card.Id == DuelsRevive.RevivingEnchantment), seat + "Reviving enchantment");
            EndTurn(g);                                    // opponent's turn
            Check(DormantRules.TurnsRemaining(d) == 2 && d.IsDormant, seat + "ticked on the opponent's turn");
            EndTurn(g);                                    // my turn 1
            Check(DormantRules.TurnsRemaining(d) == 1 && d.IsDormant, seat + "after 1 turn " + DormantRules.TurnsRemaining(d));
            NextOwnTurn(g);                                // my turn 2: awake
            Check(!d.IsDormant && !d.Untouchable && d.AttackDamage == 5 && d.Health == 5 && d[GameTag.RUSH] == 1, seat + "awake 5/5 Rush");
            Check(p.Options().OfType<MinionAttackTask>().Any(o => o.Source == d), seat + "cannot attack after reviving");
            // second cycle
            KillNow(g, d);
            var d2 = DormantGhoul(p);
            Check(d2 != null && d2.Id != d.Id && Corpses(p) == c0 + 2, seat + "second Revive");
            // silenced: no Revive
            NextOwnTurn(g); NextOwnTurn(g);
            Check(!d2.IsDormant, seat + "second awake");
            d2.Silence();
            KillNow(g, d2);
            Check(DormantGhoul(p) == null && !p.BoardZone.Any(m => m.Card.Id == SaiContent.InexorableGhoul), seat + "a silenced Ghoul revived");
        }
        // transform, bounce, full board
        {
            var g = SaiGame(SaiContent.GhoulBlitz);
            var p = g.Player1;
            var t = ToBoard(p, SaiContent.InexorableGhoul);
            Generic.ChangeEntityBlock(p, t, Cards.FromId(filler), true);
            KillNow(g, t);
            Check(DormantGhoul(p) == null, "transformed revived");
            var b = ToBoard(p, SaiContent.InexorableGhoul);
            TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.ReturnHandTask(SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g, p, p.Hero, b);
            Check(b.Zone == p.HandZone && DormantGhoul(p) == null, "bounce revived");
            // full board: the dying Ghoul's slot is free, so it revives; a full board after a simultaneous summon is skipped
            for (int i = p.BoardZone.Count; i < 6; i++) ToBoard(p, filler);
            var f = ToBoard(p, SaiContent.InexorableGhoul);
            KillNow(g, f);
            Check(DormantGhoul(p) != null && p.BoardZone.Count == 7, "revive into its own slot on a full board");
        }
        // dies on the opponent's turn: awakens at the start of its controller's 2nd turn
        {
            var g = SaiGame(SaiContent.GhoulBlitz);
            var p = g.Player1;
            var x = ToBoard(p, SaiContent.InexorableGhoul);
            EndTurn(g);
            KillNow(g, x);
            var d = DormantGhoul(p);
            EndTurn(g);
            Check(d.IsDormant && DormantRules.TurnsRemaining(d) == 1, "opponent-turn death after 1 own turn " + DormantRules.TurnsRemaining(d));
            NextOwnTurn(g);
            Check(!d.IsDormant, "opponent-turn death awake");
        }
    }

    // ---- runes --------------------------------------------------------------------------------------------------------------

    static PoolCard RuneCard(int b, int f, int u)
    {
        return pool.EligibleSingles(new[] { "DEATHKNIGHT" }).Where(c => c.Class == "DEATHKNIGHT" && c.RuneBlood == b && c.RuneFrost == f && c.RuneUnholy == u)
            .OrderBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>A legal 15-card Death Knight deck inside one rune set.</summary>
    static List<string> RuneDeck(int[] set, int seed)
    {
        var eligible = pool.EligibleSingles(new[] { "DEATHKNIGHT" }).Where(c => pool.FitsRuneSet(c.Id, set)).ToList();
        var rng = DuelsRandom.For(seed, "runedeck", 0);
        var deck = rng.WeightedDistinct(eligible, c => c.Class == "DEATHKNIGHT" ? 2.0 : 1.0, 15).Select(c => c.Id).ToList();
        Check(deck.Count == 15, "rune set " + CardPool.Describe(set) + ": only " + eligible.Count + " cards");
        return deck;
    }

    static void TestDuelsRunes()
    {
        var sets = CardPool.AllRuneSets();
        Check(sets.Count == 10 && sets.Select(CardPool.Describe).Distinct().Count() == 10 && sets.All(s => CardPool.Total(s) == 3), "ten sets: " + string.Join(",", sets.Select(CardPool.Describe).ToArray()));
        var dk = new List<string> { "DEATHKNIGHT" };
        foreach (var set in sets)
        {
            var deck = RuneDeck(set, 7 + CardPool.Total(set) * 13 + set[0] * 3 + set[1]);
            var problems = pool.ValidateStartingDeck(deck, dk, 15);
            Check(problems.Count == 0, CardPool.Describe(set) + ": " + string.Join("; ", problems.ToArray()));
            var r = pool.Runes(deck);
            Check(r[0] <= set[0] && r[1] <= set[1] && r[2] <= set[2], CardPool.Describe(set) + " deck needs " + CardPool.Describe(r));
        }
        // illegal: FF + BB, BBB + F, single-rune cards across three types plus a double, mixed B+U needs both
        var ff = RuneCard(0, 2, 0); var bb = RuneCard(2, 0, 0); var bbb = RuneCard(3, 0, 0); var f = RuneCard(0, 1, 0); var u = RuneCard(0, 0, 1); var b = RuneCard(1, 0, 0);
        var bu = pool.EligibleSingles(dk).FirstOrDefault(c => c.RuneBlood == 1 && c.RuneUnholy == 1 && c.RuneFrost == 0);
        Check(ff != null && bb != null && f != null && u != null && b != null, "rune cards missing in the Standard pool");
        var filler14 = pool.EligibleSingles(dk).Where(c => c.RuneBlood + c.RuneFrost + c.RuneUnholy == 0).Select(c => c.Id).Take(13).ToList();
        Func<IEnumerable<PoolCard>, List<string>> deckOf = cards => filler14.Take(15 - cards.Count()).Concat(cards.Select(c => c.Id)).ToList();
        Check(pool.ValidateStartingDeck(deckOf(new[] { ff, bb }), dk, 15).Any(x => x.Contains("Death Knight runes")), "FF + BB accepted");
        Check(pool.ValidateStartingDeck(deckOf(new[] { ff, b }), dk, 15).Count == 0, "FF + B refused");
        if (bbb != null) Check(pool.ValidateStartingDeck(deckOf(new[] { bbb, f }), dk, 15).Count > 0 && pool.ValidateStartingDeck(deckOf(new[] { bbb, b }), dk, 15).Count == 0, "BBB rules");
        Check(pool.ValidateStartingDeck(deckOf(new[] { b, f, u }), dk, 15).Count == 0 && pool.ValidateStartingDeck(deckOf(new[] { b, f, u, ff }), dk, 15).Count > 0, "BFU / BFFU");
        if (bu != null)
        {
            Check(pool.Runes(new[] { bu.Id }).SequenceEqual(new[] { 1, 0, 1 }), "B+U card needs both");
            Check(pool.ValidateStartingDeck(deckOf(new[] { bu, ff }), dk, 15).Count > 0 && pool.ValidateStartingDeck(deckOf(new[] { bu, f }), dk, 15).Count == 0, "BU + FF / BU + F");
        }
        var msg = pool.ValidateStartingDeck(deckOf(new[] { ff, bb }), dk, 15).First(x => x.Contains("runes"));
        Check(msg.Contains(ff.Name) && msg.Contains(bb.Name) && msg.Contains("BBFF"), "message: " + msg);
        // non-Death Knights: no rune rule at all
        Check(pool.RuneProblems(deckOf(new[] { ff, bb }), new[] { "PALADIN" }).Count == 0, "rune rule for a Paladin");
        // one validator: the pool's counts are the engine's RuneRules; the card-data fallback agrees
        var plain = new CardPool(pool.All, pool.Format);
        var rng = DuelsRandom.For(5, "runecheck", 0);
        var dkCards = pool.EligibleSingles(dk).Select(c => c.Id).ToList();
        for (int i = 0; i < 60; i++)
        {
            var sample = rng.WeightedDistinct(dkCards, c => 1.0, 15);
            var engine = RuneRules.FromCards(sample.Select(id => Cards.FromId(id)));
            Check(pool.Runes(sample).SequenceEqual(new[] { engine.Blood, engine.Frost, engine.Unholy }) && plain.Runes(sample).SequenceEqual(pool.Runes(sample)), "rune counts differ");
            Check((pool.RuneProblems(sample, dk).Count == 0) == RuneRules.IsLegalForClass(engine, CardClass.DEATHKNIGHT), "legality differs from the engine");
        }
    }

    static void TestDuelsRunesInRuns()
    {
        var dk = new List<string> { "DEATHKNIGHT" };
        // AI Death Knight opponents: always rune-legal
        int dkOpponents = 0;
        for (int s = 0; s < 200 && dkOpponents < 12; s++)
        {
            var m = Manager(Work("rune-opp"));
            m.NewRun(9000 + s);
            m.ChooseHero(FireheartContent.Hero);
            m.ChoosePower(m.Current.PowerOffer[0]);
            m.ChooseSignatureTreasure(m.Current.TreasureOffer[0]);
            m.ConfirmDeck(AutoDeck(m, s));
            var opp = m.Current.NextOpponent;
            if (opp.Class != "DEATHKNIGHT") continue;
            dkOpponents++;
            var deck = opp.Deck.Where(id => pool.Get(id) != null).ToList();
            Check(CardPool.Total(pool.Runes(deck)) <= 3, "AI Death Knight deck needs " + CardPool.Describe(pool.Runes(deck)));
        }
        Check(dkOpponents > 0, "no Death Knight opponent in 200 seeds");
        // buckets keep a Death Knight run legal; save/load of the rune set
        string folder = Work("rune-run");
        var run = Manager(folder);
        run.NewRun(SeedOffering(SaiContent.Hero, 77));
        run.ChooseHero(SaiContent.Hero);
        run.ChoosePower(SaiContent.GatheringStorm);
        run.ChooseSignatureTreasure(SaiContent.UnholyEmbrace);
        var start = RuneDeck(new[] { 0, 2, 1 }, 31);
        run.ConfirmDeck(start);
        Check(run.Current.DeckRunes == CardPool.Describe(pool.Runes(start)) && Reopen(folder).LoadCurrent().DeckRunes == run.Current.DeckRunes, "rune set saved " + run.Current.DeckRunes);
        for (int round = 1; round <= 8; round++)
        {
            var offer = run.Rewards.Buckets(run.Current, round, 500 + round);
            if (offer.Buckets.Count == 0) throw new Exception("no bucket at round " + round + " deck runes " + run.Current.DeckRunes + "; hybrid: " + string.Join(" || ", run.Rewards.Hybrid == null ? new string[0] : run.Rewards.Hybrid.Log.Skip(Math.Max(0, run.Rewards.Hybrid.Log.Count - 5)).ToArray()));
            foreach (var bucket in offer.Buckets) foreach (var c in bucket.Cards) Check(pool.FitsRunes(run.Current.Deck, c), "bucket card " + c + " breaks the deck runes " + run.Current.DeckRunes);
            run.Current.Deck.AddRange(offer.Buckets[0].Cards);
        }
        Check(CardPool.Total(pool.Runes(run.Current.Deck)) <= 3, "run deck after buckets " + CardPool.Describe(pool.Runes(run.Current.Deck)));
    }

    // ---- Corpses ------------------------------------------------------------------------------------------------------------

    static void TestCorpses()
    {
        var g = SaiGame(SaiContent.GhoulBlitz);
        var p = g.Player1; var o = p.Opponent;
        int mine = Corpses(p), theirs = Corpses(o);
        var a = ToBoard(p, filler); var b = ToBoard(p, filler); var e = ToBoard(o, filler);
        a.Destroy(); b.Destroy(); e.Destroy();
        g.DeathProcessingAndAuraUpdate();
        Check(Corpses(p) == mine + 2 && Corpses(o) == theirs + 1, "per player: " + Corpses(p) + "/" + Corpses(o));
        var noCorpse = Cards.All.FirstOrDefault(k => k != null && k.Type == CardType.MINION && k[(GameTag)2217] != 0);
        if (noCorpse != null)
        {
            var nc = ToBoard(p, noCorpse.Id);
            int before = Corpses(p);
            KillNow(g, nc);
            Check(Corpses(p) == before, noCorpse.Id + " (no Corpse tag) left a Corpse");
        }
        int have = Corpses(p);
        Check(!CorpseRules.TrySpend(p, have + 1) && Corpses(p) == have, "spending more than available");
        Check(CorpseRules.TrySpend(p, 0) && CorpseRules.SpendUpTo(p, 100) == have && Corpses(p) == 0 && !CorpseRules.TrySpend(p, 1), "spend to zero");
        // a game without Corpses enabled (non-Duels config) gains none: Duels matches enable them (MatchConfigurator)
        var setup = new MatchSetup { PlayerHeroCardId = SaiContent.Hero, PlayerHeroPowerId = SaiContent.GhoulBlitz, PlayerHealth = 20, PlayerDeck = Enumerable.Repeat(filler, 16).ToList(),
            Opponent = new OpponentSetup { HeroCardId = pool.ClassHeroes["WARRIOR"], Class = "WARRIOR", Health = 20, Deck = Enumerable.Repeat(filler, 16).ToList() } };
        var cfg = new GameConfig();
        MatchConfigurator.Apply(cfg, setup, catalog);
        Check(cfg.EnableCorpses, "Duels match config without Corpses");
    }

    // ---- run --------------------------------------------------------------------------------------------------------------

    static void SaiRun()
    {
        var all = Manager(Work("sai-roster")).HeroRoster();
        Check(all.Contains(SaiContent.Hero), "Sai not in the full roster");
        long seed = SeedOffering(SaiContent.Hero, 5000);
        string folder = Work("sai-run");
        var m = Manager(folder);
        m.NewRun(seed);
        Check(m.Current.HeroOffer.SequenceEqual(all), "the full roster is offered");
        m.ChooseHero(SaiContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "DEATHKNIGHT" }), "classes");
        Check(m.Current.PowerOffer.SequenceEqual(SaiContent.Powers), "powers " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(SaiContent.LichborneMight);
        Check(m.Current.TreasureOffer.Count == 6 && SaiContent.Treasures.All(m.Current.TreasureOffer.Contains), "treasures");
        m.ChooseSignatureTreasure(SaiContent.InexorableGhoul);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "DEATHKNIGHT" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("DEATHKNIGHT")), "a non-Death Knight card is eligible");
        Check(eligible.All(c => !c.Id.StartsWith("PVPDR")) && !eligible.Any(c => c.Name == "Timethief Rafaam"), "treasures or banned cards in the pool");
        var blood = RuneCard(3, 0, 0) ?? RuneCard(2, 0, 0);
        var bad = new List<string>(RuneDeck(new[] { 0, 2, 1 }, 3).Where(id => id != RuneCard(0, 2, 0).Id).Take(13)) { RuneCard(0, 2, 0).Id, blood.Id };
        Check(m.ValidateDeck(bad).Any(x => x.Contains("runes")), "an illegal rune deck was accepted");
        var deck = RuneDeck(new[] { 1, 1, 1 }, 5001);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == SaiContent.Hero && setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Count(id => SaiContent.Treasures.Contains(id)) == 1, "setup");
        var g = GameFor(setup);
        Check(g.EnableCorpses && g.Player1.Hero.Card.Id == SaiContent.Hero && g.Player1.HeroClass == CardClass.DEATHKNIGHT && g.Player1.Hero.HeroPower.Card.Id == SaiContent.LichborneMight, "engine game");
        var st = Reopen(folder).LoadCurrent();
        Check(st.HeroCardId == SaiContent.Hero && st.HeroPowerId == SaiContent.LichborneMight && st.SignatureTreasureId == SaiContent.InexorableGhoul && st.Deck.SequenceEqual(deck) && st.DeckRunes == m.Current.DeckRunes, "save/load");
        // native Hero Power records of guest hero 369 (the play mat): the three powers, unlocked
        var rows = System.IO.File.ReadAllLines(System.IO.Path.Combine(dataDir, "duels_hero_powers.tsv")).Skip(1).Select(l => l.Split('\t')).Where(c => c.Length > 7 && c[2] == "369").ToList();
        Check(rows.Count >= 3, "records " + rows.Count);
        foreach (var grp in rows.GroupBy(c => c[0])) Check(grp.Select(c => c[6]).OrderBy(x => x).SequenceEqual(SaiContent.Powers.OrderBy(x => x)), "adventure " + grp.Key);
        foreach (var id in SaiContent.Powers.Concat(SaiContent.Treasures)) Check(registry.IsPlayable(id), id + " would be locked");
        Check(!SaiContent.Powers.Any(ContentRegistry.PowerReplacements.ContainsKey) && !SaiContent.Powers.Any(ContentRegistry.PowerReplacements.ContainsValue), "replacement records");
    }
}
