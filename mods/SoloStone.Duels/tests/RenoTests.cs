using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.35: Reno Jackson (Mage + Rogue): 3 Hero Powers, 6 Signature Treasures, the Reno Imbue choice, dual-class run rules.</summary>
public static partial class DuelsTests
{
    const string Frostbolt = "CORE_CS2_024", ArcaneIntellect = "CORE_CS2_023", Fireball = "CORE_CS2_029", Backstab = "CORE_CS2_072";

    static void RunRenoContentTests()
    {
        Run("hero: Reno Jackson is Mage + Rogue (one class set) and starts with the chosen power", TestRenoHero, RenoContent.Hero);
        Run("hero power: Amateur Mage (1 damage; Combo: 2; any character; both seats)", TestAmateurMage, RenoContent.AmateurMage);
        Run("hero power: Relicologist (next spell +2 Spell Damage, only that spell, ends with the turn)", TestRelicologist, RenoContent.Relicologist);
        Run("hero power: Arcane Craftiness (2 missiles; repeats while minions die; terminates)", TestArcaneCraftiness, RenoContent.ArcaneCraftiness);
        Run("treasure: Reno's Lucky Hat (+2/+2 and Spell Damage +2)", TestLuckyHat, RenoContent.LuckyHat);
        Run("treasure: Reno's Crafty Lasso (2/3; after the hero attacks, copy an opponent's hand card; hidden-card safe)", TestCraftyLasso, RenoContent.CraftyLasso);
        Run("treasure: Reno's Magical Torch (@ damage, Spell Damage; Combo shuffles an upgraded copy with its own @)", TestMagicalTorch, RenoContent.MagicalTorch);
        Run("treasure: Sr. Tomb Diver (5 Secrets played -> Uldum Treasure Cache, a Discover of 3 treasures)", TestTombDiver, RenoContent.SrTombDiver);
        Run("treasure: Lei Flamepaw (first spell each turn cast again on the same target; no loops)", TestLeiFlamepaw, RenoContent.LeiFlamepaw);
        Run("treasure: The Gatling Wand (@ = 3 + spells played, live text, split among enemy minions, no Spell Damage)", TestGatlingWand, RenoContent.GatlingWand);
        Run("Reno Imbue: first Imbue offers exactly Wisp + Bronze; the pick replaces the power at the current level", TestRenoImbueChoice, null);
        Run("Reno Imbue: later Imbues upgrade only that branch, once each; never re-shown, never switched", TestRenoImbueRepeat, null);
        Run("Reno Imbue: kept through game copies (AI search, resume), reset in a new match; Imbue while the choice is open", TestRenoImbuePersistence, null);
        Run("Reno Imbue: AI Reno picks by archetype preference, else by deck classes, without a choice", TestRenoImbueAi, null);
        Run("Reno Imbue: a replaced Hero Power (Sr. Tomb Diver) keeps the branch; the next Imbue reinstalls it", TestRenoImbueReplacement, null);
        Run("Reno Imbue: other heroes keep the engine's Imbue (Mozaki: Blessing of the Wisp, no choice)", TestOtherHeroImbue, null);
        Run("dual class: Duels 'your class' effects use Mage + Rogue for Reno only", TestDuelsClasses, null);
        Run("0.35.1 UI: the client's class -> hero lookup resolves the RUN's hero (Reno for Mage, never Mozaki), other heroes unchanged", TestHeroForClass, null);
    }

    static void RunRenoRunTests()
    {
        Run("heroes 0.35: a Reno run (Mage + Rogue + Neutral deck rules, loadout, engine game, health cap, save/load)", RenoRun, null);
        Run("heroes 0.35: Reno's 15 archetype profiles load with explicit legal starters (none of the 269 + 106 changed)", RenoProfiles, null);
    }

    static Game RenoGame(string power, IList<string> deck = null) { return HeroGame(RenoContent.Hero, power, CardClass.MAGE, deck, null); }

    static Minion EnemyMinion(Game g, int health)
    {
        var id = pool.All.Where(c => c.Type == "MINION" && c.Class == "NEUTRAL" && string.IsNullOrEmpty(c.Text) && c.Keywords.Count == 0 && c.Health == health && c.Implemented && c.Collectible
                && Cards.FromId(c.Id)[GameTag.CANT_BE_TARGETED_BY_SPELLS] == 0 && Cards.FromId(c.Id)[GameTag.STEALTH] == 0)
            .Select(c => c.Id).OrderBy(x => x).FirstOrDefault();
        Check(id != null, "no vanilla minion with " + health + " Health");
        return ToBoard(g.Player2, id);
    }

    static void TestRenoHero()
    {
        var hero = catalog.Hero(RenoContent.Hero);
        Check(hero != null && hero.GuestHeroId == 348, "catalog hero");
        Check(hero.Powers.OrderBy(x => x).SequenceEqual(RenoContent.Powers.OrderBy(x => x)), "powers " + string.Join(",", hero.Powers.ToArray()));
        Check(hero.Treasures.OrderBy(x => x).SequenceEqual(RenoContent.Treasures.OrderBy(x => x)), "treasures " + string.Join(",", hero.Treasures.ToArray()));
        Check(EnginePool.HeroClasses(catalog.Card(RenoContent.Hero)).SequenceEqual(new[] { "MAGE", "ROGUE" }), "classes " + string.Join("/", EnginePool.HeroClasses(catalog.Card(RenoContent.Hero)).ToArray()));
        foreach (var power in RenoContent.Powers)
        {
            var g = RenoGame(power);
            Check(g.Player1.Hero.Card.Id == RenoContent.Hero && g.Player1.HeroClass == CardClass.MAGE && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
        // client costs (final Duels versions), not the 23.0 launch values
        Check(Cards.FromId(RenoContent.AmateurMage).Cost == 2 && Cards.FromId(RenoContent.Relicologist).Cost == 1 && Cards.FromId(RenoContent.ArcaneCraftiness).Cost == 3, "power costs");
        Check(Cards.FromId(RenoContent.CraftyLasso).ATK == 2 && Cards.FromId(RenoContent.CraftyLasso)[GameTag.DURABILITY] + Cards.FromId(RenoContent.CraftyLasso).Health >= 3, "Lasso stats");
        Check(Cards.FromId(RenoContent.GatlingWand).Cost == 3 && Cards.FromId(RenoContent.LeiFlamepaw).ATK == 2 && Cards.FromId(RenoContent.SrTombDiver).ATK == 5, "treasure stats");
        Check(Cards.FromId(RenoImbue.Wisp).Implemented && Cards.FromId(RenoImbue.Bronze).Implemented, "Blessings implemented in the engine");
    }

    static void TestAmateurMage()
    {
        foreach (bool ai in new[] { false, true })
        {
            var g = PowerGame(RenoContent.Hero, RenoContent.AmateurMage, CardClass.MAGE, ai, true);
            var me = g.CurrentPlayer; var op = me.Opponent;
            int hp = op.Hero.Health;
            UsePower(g, me, op.Hero);
            Check(op.Hero.Health == hp - 1, (ai ? "AI " : "") + "no combo: " + (hp - op.Hero.Health));
            NextOwnTurn(g);
            PlayFromHand(g, me, ToHand(me, filler), null);
            hp = op.Hero.Health;
            UsePower(g, me, op.Hero);
            Check(op.Hero.Health == hp - 2, (ai ? "AI " : "") + "combo: " + (hp - op.Hero.Health));
        }
        var g2 = RenoGame(RenoContent.AmateurMage);
        var m = EnemyMinion(g2, 3);
        UsePower(g2, g2.Player1, m);
        Check(m.Damage == 1, "minion target");
    }

    static void TestRelicologist()
    {
        var g = RenoGame(RenoContent.Relicologist);
        var p = g.Player1; var op = p.Opponent;
        int baseSp = p.CurrentSpellPower;
        UsePower(g, p, null);
        Check(p.CurrentSpellPower == baseSp + 2, "Spell Damage shown before the spell: " + p.CurrentSpellPower);
        Check(p.Hero.AppliedEnchantments == null || p.Hero.AppliedEnchantments.Any(e => e.Card.Id == RenoContent.RelicPower), "client enchantment ULDA_Reno_HP2e");
        int hp = op.Hero.Health;
        PlayFromHand(g, p, ToHand(p, Frostbolt), op.Hero);
        Check(hp - op.Hero.Health == 5, "next spell: 3 + 2 = " + (hp - op.Hero.Health));
        Check(p.CurrentSpellPower == baseSp, "consumed");
        hp = op.Hero.Health;
        PlayFromHand(g, p, ToHand(p, Frostbolt), op.Hero);
        Check(hp - op.Hero.Health == 3, "only the next spell: " + (hp - op.Hero.Health));
        // unused: gone at the end of the turn
        NextOwnTurn(g);
        UsePower(g, p, null);
        EndTurn(g);
        Check(p.CurrentSpellPower == baseSp, "ends with the turn");
    }

    static void TestArcaneCraftiness()
    {
        var g = RenoGame(RenoContent.ArcaneCraftiness);
        var p = g.Player1;
        Check(!p.Options().OfType<HeroPowerTask>().Any(), "usable without an enemy minion");
        var big = EnemyMinion(g, 7);
        int hp = p.Opponent.Hero.Health;
        UsePower(g, p, null);
        Check(big.Damage == 2 && RenoContent.LastCraftinessVolleys == 1 && p.Opponent.Hero.Health == hp, "no death: one volley of 2 on minions only (" + big.Damage + ", " + RenoContent.LastCraftinessVolleys + ")");
        // a board of 1-Health minions: repeats while one dies and ends when none is left (never loops)
        var g2 = RenoGame(RenoContent.ArcaneCraftiness);
        for (int i = 0; i < 5; i++) EnemyMinion(g2, 1);
        UsePower(g2, g2.Player1, null);
        Check(g2.Player2.BoardZone.Count == 0 && RenoContent.LastCraftinessVolleys >= 3 && RenoContent.LastCraftinessVolleys <= RenoContent.MaxCraftinessVolleys,
            "five 1-Health minions: board " + g2.Player2.BoardZone.Count + ", volleys " + RenoContent.LastCraftinessVolleys);
    }

    static void TestLuckyHat()
    {
        var g = RenoGame(RenoContent.AmateurMage);
        var p = g.Player1;
        var m = ToBoard(p, filler);
        int atk = m.AttackDamage, health = m.Health, sp = p.CurrentSpellPower;
        PlayFromHand(g, p, ToHand(p, RenoContent.LuckyHat), m);
        Check(m.AttackDamage == atk + 2 && m.Health == health + 2, "+2/+2: " + m.AttackDamage + "/" + m.Health);
        Check(p.CurrentSpellPower == sp + 2, "Spell Damage +2: " + p.CurrentSpellPower);
        Check(m.AppliedEnchantments == null || m.AppliedEnchantments.Any(e => e.Card.Id == RenoContent.LuckyHatBuff), "client enchantment ULDA_203e");   // kept only with history on
    }

    static void TestCraftyLasso()
    {
        var g = RenoGame(RenoContent.AmateurMage);
        var p = g.Player1; var op = p.Opponent;
        var secret = ToHand(op, Fireball);
        int opHand = op.HandZone.Count;
        PlayFromHand(g, p, ToHand(p, RenoContent.CraftyLasso), null);
        Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == RenoContent.CraftyLasso, "equipped");
        var before = new HashSet<int>(p.HandZone.Select(x => x.Id));
        HeroAttack(g, p, op.Hero);
        var added = p.HandZone.Where(x => !before.Contains(x.Id)).ToList();
        Check(added.Count == 1 && op.HandZone.Count == opHand, "one copy, the original stays: " + added.Count + ", " + op.HandZone.Count);
        Check(op.HandZone.Any(x => x.Card.Id == added[0].Card.Id) && !op.HandZone.Contains(added[0]) && added[0].Controller == p, "a copy of an opponent's hand card");
        // empty opponent hand: nothing
        var g2 = RenoGame(RenoContent.AmateurMage);
        foreach (var c in g2.Player2.HandZone.ToList()) Generic.RemoveFromZone(g2.Player2, c);
        PlayFromHand(g2, g2.Player1, ToHand(g2.Player1, RenoContent.CraftyLasso), null);
        int hand = g2.Player1.HandZone.Count;
        HeroAttack(g2, g2.Player1, g2.Player2.Hero);
        Check(g2.Player1.HandZone.Count == hand, "empty hand: nothing copied");
    }

    static void TestMagicalTorch()
    {
        var g = RenoGame(RenoContent.AmateurMage);
        var p = g.Player1; var op = p.Opponent;
        int hp = op.Hero.Health;
        PlayFromHand(g, p, ToHand(p, RenoContent.MagicalTorch), op.Hero);
        Check(hp - op.Hero.Health == 4, "4 damage without Combo: " + (hp - op.Hero.Health));
        Check(!p.DeckZone.Any(x => x.Card.Id == RenoContent.MagicalTorch), "no copy without Combo");
        NextOwnTurn(g);
        PlayFromHand(g, p, ToHand(p, filler), null);   // Combo
        hp = op.Hero.Health;
        PlayFromHand(g, p, ToHand(p, RenoContent.MagicalTorch), op.Hero);
        Check(hp - op.Hero.Health == 4, "4 damage with Combo");
        var copy = p.DeckZone.FirstOrDefault(x => x.Card.Id == RenoContent.MagicalTorch);
        Check(copy != null && copy[GameTag.TAG_SCRIPT_DATA_NUM_1] == 5, "shuffled copy with @ 5: " + (copy == null ? "none" : copy[GameTag.TAG_SCRIPT_DATA_NUM_1].ToString()));
        // the copy deals 5 (+ Spell Damage) and shuffles a 6
        Generic.RemoveFromZone(p, copy); p.HandZone.Add(copy);
        ToBoard(p, "CORE_EX1_012");   // Bloodmage Thalnos: Spell Damage +1
        NextOwnTurn(g);
        PlayFromHand(g, p, ToHand(p, filler), null);
        hp = op.Hero.Health;
        PlayFromHand(g, p, copy, op.Hero);
        Check(hp - op.Hero.Health == 6, "copy: 5 + Spell Damage 1 = " + (hp - op.Hero.Health));
        Check(p.DeckZone.Any(x => x.Card.Id == RenoContent.MagicalTorch && x[GameTag.TAG_SCRIPT_DATA_NUM_1] == 6), "next copy @ 6");
    }

    static void TestTombDiver()
    {
        var g = RenoGame(RenoContent.AmateurMage);
        var p = g.Player1;
        p.NumSecretsPlayedThisGame = 4;
        PlayFromHand(g, p, ToHand(p, RenoContent.SrTombDiver), null);
        Check(p.Hero.HeroPower.Card.Id == RenoContent.AmateurMage, "4 Secrets: power unchanged");
        NextOwnTurn(g);
        p.NumSecretsPlayedThisGame = 5;
        PlayFromHand(g, p, ToHand(p, RenoContent.SrTombDiver), null);
        Check(p.Hero.HeroPower.Card.Id == RenoContent.TreasureCache, "5 Secrets: Uldum Treasure Cache, got " + p.Hero.HeroPower.Card.Id);
        var pool3 = RenoContent.TreasureCachePool(registry.IsImplemented);   // this suite marks treasures tested only after their own tests
        Check(pool3.Count >= 3 && !pool3.Contains("PVPDR_GUEST_Diablot6s4"), "treasure pool " + pool3.Count);
        NextOwnTurn(g);
        RenoContent.TreasureCacheFilter = registry.IsImplemented;
        try { UsePower(g, p, null); } finally { RenoContent.TreasureCacheFilter = null; }
        Check(p.Choice != null && p.Choice.Choices.Count == 3, "Discover of 3: " + (p.Choice == null ? "none" : p.Choice.Choices.Count.ToString()));
        var offered = p.Choice.Choices.Select(id => g.IdEntityDic[id].Card.Id).ToList();
        Check(offered.Distinct().Count() == 3 && offered.All(pool3.Contains), "offers " + string.Join(",", offered.ToArray()));
        int hand = p.HandZone.Count;
        Process(g, ChooseTask.Pick(p, p.Choice.Choices[0]));
        Check(p.HandZone.Count == hand + 1 && p.HandZone.Last().Card.Id == offered[0], "picked treasure in hand");
        // real Secrets count (played from hand)
        var g2 = RenoGame(RenoContent.AmateurMage);
        PlayFromHand(g2, g2.Player1, ToHand(g2.Player1, "CORE_EX1_289"), null);   // Ice Barrier
        Check(g2.Player1.NumSecretsPlayedThisGame == 1, "a played Secret counts: " + g2.Player1.NumSecretsPlayedThisGame);
    }

    static void TestLeiFlamepaw()
    {
        var g = RenoGame(RenoContent.AmateurMage);
        var p = g.Player1; var op = p.Opponent;
        PlayFromHand(g, p, ToHand(p, RenoContent.LeiFlamepaw), null);
        NextOwnTurn(g);
        var m = EnemyMinion(g, 7);
        int before = RenoContent.LeiRecasts;
        PlayFromHand(g, p, ToHand(p, Frostbolt), m);
        Check(m.Damage == 6 && m.IsFrozen && RenoContent.LeiRecasts == before + 1, "first spell twice on the same target: damage " + m.Damage + ", recasts " + (RenoContent.LeiRecasts - before));
        int hp = op.Hero.Health;
        PlayFromHand(g, p, ToHand(p, Frostbolt), op.Hero);
        Check(hp - op.Hero.Health == 3, "second spell of the turn: once");
        // untargeted spell, next turn: Arcane Intellect twice
        NextOwnTurn(g);
        foreach (var c in p.HandZone.ToList()) Generic.RemoveFromZone(p, c);
        int hand = p.HandZone.Count;
        PlayFromHand(g, p, ToHand(p, ArcaneIntellect), null);
        Check(p.HandZone.Count == hand + 4, "Arcane Intellect cast again: hand " + hand + " -> " + p.HandZone.Count);
        // a target that died: no copy, no loop
        NextOwnTurn(g);
        foreach (var c in p.HandZone.ToList()) Generic.RemoveFromZone(p, c);
        var small = EnemyMinion(g, 2);
        before = RenoContent.LeiRecasts;
        PlayFromHand(g, p, ToHand(p, Frostbolt), small);
        Check(small.IsDead || small.Zone != op.BoardZone, "target died");
        Check(RenoContent.LeiRecasts == before, "dead target: no recast");
    }

    static void TestGatlingWand()
    {
        var g = RenoGame(RenoContent.AmateurMage);
        var p = g.Player1;
        Check(RenoImbue.Installed, "Reno engine hook: " + RenoImbue.InstallError);
        var wand = ToHand(p, RenoContent.GatlingWand);
        Check(!p.Options().OfType<PlayCardTask>().Any(o => o.Source == wand), "playable without an enemy minion");
        PlayFromHand(g, p, ToHand(p, Backstab), EnemyMinion(g, 7));
        PlayFromHand(g, p, ToHand(p, Frostbolt), p.Opponent.Hero);
        Check(wand[GameTag.TAG_SCRIPT_DATA_NUM_1] == 5, "@ in hand after 2 spells: " + wand[GameTag.TAG_SCRIPT_DATA_NUM_1]);
        foreach (var x in p.Opponent.BoardZone.ToList()) Generic.RemoveFromZone(p.Opponent, x);
        var targets = new List<Minion> { EnemyMinion(g, 7), EnemyMinion(g, 7) };
        ToBoard(p, "CORE_EX1_012");   // Spell Damage +1 must NOT add (ImmuneToSpellpower)
        int hp = p.Opponent.Hero.Health;
        PlayFromHand(g, p, wand, null);
        int dealt = targets.Sum(t => t.Damage);
        Check(dealt == 5 && p.Opponent.Hero.Health == hp, "5 damage split among enemy minions only: " + dealt);
        var later = ToHand(p, RenoContent.GatlingWand);
        PlayFromHand(g, p, ToHand(p, Backstab), EnemyMinion(g, 7));
        Check(later[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3 + p.NumSpellsPlayedThisGame, "@ follows the count: " + later[GameTag.TAG_SCRIPT_DATA_NUM_1]);
    }

    // ---- Imbue ----------------------------------------------------------------------------------------------------------

    static Game RenoSeatGame(bool aiSeat, IList<string> deck = null, string preference = null)
    {
        var g = PowerGame(RenoContent.Hero, RenoContent.AmateurMage, CardClass.MAGE, aiSeat, false, deck);
        RenoImbue.MarkSeats(g, preference);
        return g;
    }

    static List<string> ChoiceIds(Game g, Controller c)
    {
        var ch = c.Choice;
        Check(ch != null, "no choice open");
        return ch.Choices.Select(id => g.IdEntityDic[id].Card.Id).ToList();
    }

    static void TestRenoImbueChoice()
    {
        foreach (var pick in new[] { RenoImbue.Wisp, RenoImbue.Bronze })
        {
            var g = RenoSeatGame(false);
            var p = g.Player1;
            ImbueRules.Imbue(p, p.Hero, 1);
            var ids = ChoiceIds(g, p);
            Check(ids.Count == 2 && ids.Contains(RenoImbue.Wisp) && ids.Contains(RenoImbue.Bronze), "exactly Wisp + Bronze: " + string.Join(",", ids.ToArray()));
            Check(p.Hero.HeroPower.Card.Id == RenoContent.AmateurMage, "power unchanged before the pick");
            Check(p.Choice.Choices.All(id => g.IdEntityDic[id][GameTag.TAG_SCRIPT_DATA_NUM_1] == 1), "options show level 1");
            Process(g, ChooseTask.Pick(p, p.Choice.Choices[ids.IndexOf(pick)]));
            Check(p.Hero.HeroPower.Card.Id == pick && p.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1, "picked " + pick + ": " + p.Hero.HeroPower.Card.Id);
            Check(p[RenoImbue.Branch] == (pick == RenoImbue.Wisp ? RenoImbue.WispBranch : RenoImbue.BronzeBranch) && p[GameTag.IMBUE] == 1, "branch stored");
        }
    }

    static void TestRenoImbueRepeat()
    {
        var g = RenoSeatGame(false);
        var p = g.Player1;
        ImbueRules.Imbue(p, p.Hero, 1);
        var ids = ChoiceIds(g, p);
        Process(g, ChooseTask.Pick(p, p.Choice.Choices[ids.IndexOf(RenoImbue.Bronze)]));
        var power = p.Hero.HeroPower;
        int opened = RenoImbue.ChoicesOpened;
        ImbueRules.Imbue(p, p.Hero, 1);
        Check(p.Choice == null && RenoImbue.ChoicesOpened == opened, "no second choice");
        Check(p.Hero.HeroPower == power && power.Card.Id == RenoImbue.Bronze && power[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2 && power[GameTag.TAG_SCRIPT_DATA_NUM_2] == 2,
            "second Imbue upgrades Bronze to 2: " + power[GameTag.TAG_SCRIPT_DATA_NUM_1] + "/" + power[GameTag.TAG_SCRIPT_DATA_NUM_2]);
        ImbueRules.Imbue(p, p.Hero, 1);
        Check(power[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3 && p[GameTag.IMBUE] == 3, "third: 3 (no double upgrade)");
        ImbueRules.Imbue(p, p.Hero, 2);
        Check(power[GameTag.TAG_SCRIPT_DATA_NUM_1] == 5 && p.Hero.HeroPower.Card.Id == RenoImbue.Bronze, "two at once: 5, still Bronze");
    }

    static void TestRenoImbuePersistence()
    {
        var g = RenoSeatGame(false);
        var p = g.Player1;
        ImbueRules.Imbue(p, p.Hero, 1);
        // an Imbue while the choice is open: counted, no second choice; the pick installs at the reached level
        ImbueRules.Imbue(p, p.Hero, 1);
        Check(p[GameTag.IMBUE] == 2 && p.Choice != null && p.Choice.NextChoice == null, "second Imbue while open: count 2, one choice");
        var ids = ChoiceIds(g, p);
        Process(g, ChooseTask.Pick(p, p.Choice.Choices[ids.IndexOf(RenoImbue.Wisp)]));
        Check(p.Hero.HeroPower.Card.Id == RenoImbue.Wisp && p.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2, "installed at level 2");
        // a game copy (AI search, Rewind snapshot) keeps the branch and level
        var copy = g.Clone();
        var cp = copy.Player1;
        Check(cp[RenoImbue.Branch] == RenoImbue.WispBranch && cp.Hero.HeroPower.Card.Id == RenoImbue.Wisp, "copy keeps the branch");
        ImbueRules.Imbue(cp, cp.Hero, 1);
        Check(cp.Choice == null && cp.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3, "copy upgrades without a choice");
        Check(p.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2, "original untouched by the copy");
        // a new match: nothing carried over
        var g2 = RenoSeatGame(false);
        Check(g2.Player1[RenoImbue.Branch] == 0 && g2.Player1[GameTag.IMBUE] == 0, "new match starts clean");
        ImbueRules.Imbue(g2.Player1, g2.Player1.Hero, 1);
        Check(g2.Player1.Choice != null, "new match: the choice is offered again");
    }

    static void TestRenoImbueAi()
    {
        var rogue = pool.All.Where(c => c.Class == "ROGUE" && c.Implemented && c.Collectible && c.Type == "MINION").Select(c => c.Id).OrderBy(x => x).Take(20).ToList();
        var mage = pool.All.Where(c => c.Class == "MAGE" && c.Implemented && c.Collectible && c.Type == "MINION").Select(c => c.Id).OrderBy(x => x).Take(20).ToList();
        var g = RenoSeatGame(true, rogue);
        var ai = g.Player2;
        ImbueRules.Imbue(ai, ai.Hero, 1);
        Check(ai.Choice == null && ai.Hero.HeroPower.Card.Id == RenoImbue.Bronze, "Rogue deck -> Bronze without a choice: " + ai.Hero.HeroPower.Card.Id);
        var g2 = RenoSeatGame(true, mage);
        ImbueRules.Imbue(g2.Player2, g2.Player2.Hero, 1);
        Check(g2.Player2.Hero.HeroPower.Card.Id == RenoImbue.Wisp, "Mage deck -> Wisp");
        var g3 = RenoSeatGame(true, rogue, "wisp");
        ImbueRules.Imbue(g3.Player2, g3.Player2.Hero, 1);
        Check(g3.Player2.Hero.HeroPower.Card.Id == RenoImbue.Wisp, "archetype preference wins over the deck");
        ImbueRules.Imbue(g3.Player2, g3.Player2.Hero, 1);
        Check(g3.Player2.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2, "AI upgrade");
    }

    static void TestRenoImbueReplacement()
    {
        var g = RenoSeatGame(false);
        var p = g.Player1;
        ImbueRules.Imbue(p, p.Hero, 1);
        var ids = ChoiceIds(g, p);
        Process(g, ChooseTask.Pick(p, p.Choice.Choices[ids.IndexOf(RenoImbue.Wisp)]));
        p.NumSecretsPlayedThisGame = 5;
        PlayFromHand(g, p, ToHand(p, RenoContent.SrTombDiver), null);
        Check(p.Hero.HeroPower.Card.Id == RenoContent.TreasureCache && p[RenoImbue.Branch] == RenoImbue.WispBranch, "replaced; branch kept");
        ImbueRules.Imbue(p, p.Hero, 1);
        Check(p.Choice == null && p.Hero.HeroPower.Card.Id == RenoImbue.Wisp && p.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2,
            "next Imbue reinstalls Wisp at level 2: " + p.Hero.HeroPower.Card.Id + " " + p.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1]);
    }

    static void TestOtherHeroImbue()
    {
        var g = HeroGame(MozakiContent.Hero, MozakiContent.WyrmBolt, CardClass.MAGE, null, null);
        var p = g.Player1;
        int opened = RenoImbue.ChoicesOpened;
        ImbueRules.Imbue(p, p.Hero, 1);
        Check(p.Choice == null && RenoImbue.ChoicesOpened == opened && p.Hero.HeroPower.Card.Id == RenoImbue.Wisp, "Mozaki: engine Blessing of the Wisp");
        var g2 = HeroGame(LilianContent.Hero, LilianContent.RoguishManeuvers, CardClass.ROGUE, null, null);
        ImbueRules.Imbue(g2.Player1, g2.Player1.Hero, 1);
        Check(g2.Player1.Hero.HeroPower.Card.Id == RenoImbue.Bronze && g2.Player1.Choice == null, "Lilian: engine Blessing of the Bronze");
    }

    static void TestDuelsClasses()
    {
        var g = RenoGame(RenoContent.AmateurMage);
        Check(DuelsClasses.Of(g.Player1).SequenceEqual(new[] { CardClass.MAGE, CardClass.ROGUE }), "Reno: Mage + Rogue");
        Check(DuelsClasses.Has(g.Player1, CardClass.ROGUE) && !DuelsClasses.Has(g.Player1, CardClass.NEUTRAL) && !DuelsClasses.Has(g.Player1, CardClass.DRUID), "Reno has");
        var m = HeroGame(MozakiContent.Hero, MozakiContent.WyrmBolt, CardClass.MAGE, null, null);
        Check(DuelsClasses.Of(m.Player1).SequenceEqual(new[] { CardClass.MAGE }) && !DuelsClasses.Has(m.Player1, CardClass.ROGUE), "Mozaki: Mage only");
        Check(DuelsClasses.Of(g.Player2).SequenceEqual(new[] { CardClass.WARRIOR }), "opponent unchanged");
    }

    static void TestHeroForClass()
    {
        var reno = catalog.Hero(RenoContent.Hero); var mozaki = catalog.Hero(MozakiContent.Hero); var lilian = catalog.Hero(LilianContent.Hero);
        var renoClasses = EnginePool.HeroClasses(catalog.Card(RenoContent.Hero));
        Check(HeroSelection.HeroForClass(RenoContent.Hero, renoClasses, "MAGE") == RenoContent.Hero, "Reno run, Mage -> Reno");
        Check(HeroSelection.HeroForClass(RenoContent.Hero, renoClasses, "ROGUE") == RenoContent.Hero, "Reno run, Rogue -> Reno");
        Check(HeroSelection.HeroForClass(RenoContent.Hero, renoClasses, "DRUID") == null, "Reno run, Druid -> client's own answer");
        Check(HeroSelection.HeroForClass(MozakiContent.Hero, new[] { "MAGE" }, "MAGE") == MozakiContent.Hero, "Mozaki run, Mage -> Mozaki");
        Check(HeroSelection.HeroForClass(LilianContent.Hero, new[] { "ROGUE" }, "ROGUE") == LilianContent.Hero, "Lilian run, Rogue -> Lilian");
        Check(HeroSelection.HeroForClass(null, null, "MAGE") == null, "no run hero: client's own answer");
        // two playable heroes share Mage: the client's "first hero of the class" cannot be right for both
        var mages = catalog.Heroes.Where(h => registry.IsImplemented(h.HeroCardId) && EnginePool.HeroClasses(catalog.Card(h.HeroCardId)).Contains("MAGE")).Select(h => h.HeroCardId).ToList();
        Check(mages.Contains(RenoContent.Hero) && mages.Contains(MozakiContent.Hero), "Mage heroes " + string.Join(",", mages.ToArray()));
        // the safety net: Mozaki's three powers on a Reno screen are recognised as another hero's
        Check(HeroSelection.WrongHeroPowers(mozaki.Powers, reno.Powers), "Mozaki's powers on Reno's screen detected");
        Check(!HeroSelection.WrongHeroPowers(reno.Powers, reno.Powers) && !HeroSelection.WrongHeroPowers(mozaki.Powers, mozaki.Powers), "own powers accepted");
        Check(reno.Powers.Count == 3 && reno.Treasures.Count == 6 && reno.Powers.All(registry.IsImplemented) && reno.Treasures.All(registry.IsImplemented), "3 powers + 6 treasures scripted");
        Check(!reno.Powers.Intersect(mozaki.Powers).Any() && reno.GuestHeroId != mozaki.GuestHeroId && catalog.Card(RenoContent.Hero).Dbf != catalog.Card(MozakiContent.Hero).Dbf, "no id collision with Mozaki");
        Check(lilian.Powers.Count == 3, "Lilian loadout intact");
    }

    // ---- run ----------------------------------------------------------------------------------------------------------------

    static void RenoRun()
    {
        string folder = Work("reno-run");
        var m = Manager(folder);
        m.NewRun(SeedOffering(RenoContent.Hero, 3480));
        Check(m.Current.HeroOffer.Contains(RenoContent.Hero), "hero offer");
        m.ChooseHero(RenoContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "MAGE", "ROGUE" }), "classes " + string.Join("/", m.Current.HeroClasses.ToArray()));
        Check(m.Current.PowerOffer.Count == 3 && m.Current.PowerOffer.All(RenoContent.Powers.Contains), "power offer");
        m.ChoosePower(RenoContent.Relicologist);
        Check(m.Current.TreasureOffer.Count == 6 && m.Current.TreasureOffer.All(RenoContent.Treasures.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(RenoContent.LeiFlamepaw);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.Any(c => c.Class == "MAGE") && eligible.Any(c => c.Class == "ROGUE") && eligible.Any(c => c.Class == "NEUTRAL"), "one set: Mage + Rogue + Neutral");
        Check(eligible.All(c => c.Class == "MAGE" || c.Class == "ROGUE" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("MAGE") || c.AllowedFor.Contains("ROGUE")), "a foreign card is eligible");
        Check(m.Pool.EligibleSingles(new[] { "MAGE" }).All(c => c.Class != "ROGUE"), "Mage eligibility for other heroes unchanged");
        var druid = m.Pool.EligibleSingles(new[] { "DRUID" }).First(c => c.Class == "DRUID").Id;
        var mixed = eligible.Where(c => c.Class == "MAGE").Take(7).Concat(eligible.Where(c => c.Class == "ROGUE").Take(7)).Concat(eligible.Where(c => c.Class == "NEUTRAL").Take(1)).Select(c => c.Id).ToList();
        Check(m.ValidateDeck(mixed).Count == 0, "a 7 Mage + 7 Rogue + 1 Neutral deck is legal: " + string.Join("; ", m.ValidateDeck(mixed).ToArray()));
        Check(m.ValidateDeck(mixed.Take(14).Concat(new[] { druid }).ToList()).Count > 0, "a Druid card was accepted in Reno's deck");
        Check(m.ValidateDeck(mixed.Take(14).Concat(new[] { mixed[0] }).ToList()).Count > 0, "a duplicate was accepted in the starting deck");
        var deck = AutoDeck(m, 3480);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == RenoContent.Hero && setup.PlayerHeroPowerId == RenoContent.Relicologist && setup.PlayerDeck.Count == 16 && setup.PlayerDeck.Contains(RenoContent.LeiFlamepaw), "setup");
        Check(setup.PlayerHealth <= 40, "health cap 40: " + setup.PlayerHealth);
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == RenoContent.Hero && g.Player1.Hero.HeroPower.Card.Id == RenoContent.Relicologist && g.Player1.HeroClass == CardClass.MAGE, "engine hero");
        var st = Reopen(folder).LoadCurrent();
        Check(st.HeroCardId == RenoContent.Hero && st.HeroClasses.SequenceEqual(new[] { "MAGE", "ROGUE" }) && st.SignatureTreasureId == RenoContent.LeiFlamepaw && st.Deck.SequenceEqual(deck), "save/load");
        // the run never stores an Imbue branch (one match's choice never shapes the run's rewards)
        Check(System.IO.File.ReadAllText(System.IO.Path.Combine(folder, "current-run.json")).IndexOf("Branch", StringComparison.OrdinalIgnoreCase) < 0, "no Imbue branch in the run save");
    }

    static void RenoProfiles()
    {
        var json = System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.Combine(dataDir, "opponents"), "profiles-reno.json"));
        var cat = SoloStoneMods.Duels.Core.Opponents.ArchetypeProfileCatalog.Parse(json);
        Check(cat.All.Count == 15 && cat.All.All(a => a.HeroCardId == RenoContent.Hero && a.Id.StartsWith("RENO-")), "15 Reno profiles: " + cat.All.Count);
        foreach (var a in cat.All)
        {
            Check(a.Starter.Count == 15 && a.Starter.Distinct().Count() == 15, a.Id + " starter size");
            Check(a.DeckClasses.SequenceEqual(new[] { "MAGE", "ROGUE" }), a.Id + " classes");
            Check(a.HeroPowers.Count == 1 && RenoContent.Powers.Contains(a.HeroPowers[0]) && RenoContent.Treasures.Contains(a.Treasure), a.Id + " power/treasure");
            Check(a.ImbuePreference == "wisp" || a.ImbuePreference == "bronze", a.Id + " imbue");
            Check(a.KeyCards.All(a.Starter.Contains) && a.Mulligan.All(a.Starter.Contains) && a.Activators.All(a.Starter.Contains), a.Id + " keys/mulligan/activators in the starter");
            // card ids against the pool WITH the expansion plugins: tests\buckets22 -Mode reno (this suite loads no expansions)
        }
        var p22 = SoloStoneMods.Duels.Core.Opponents.ArchetypeProfileCatalog.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.Combine(dataDir, "opponents"), "profiles-22.json")));
        Check(p22.All.Count == 165 && p22.Enabled.Count() == 106 && p22.All.All(a => !a.HeroBound), "profiles-22 unchanged: " + p22.All.Count + "/" + p22.Enabled.Count());
        var research = SoloStoneMods.Duels.Core.Opponents.OpponentArchetype.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.Combine(dataDir, "opponents"), "archetypes.tsv")));
        Check(research.Count == 269, "269 research archetypes: " + research.Count);
    }
}
