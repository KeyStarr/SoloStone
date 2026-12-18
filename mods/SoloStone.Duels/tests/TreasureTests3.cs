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

/// <summary>0.21: behaviour tests for FinalTreasures2 (cost passives, school Spell Damage, Corpse/Discover passives, doubling,
/// Stargazing, trigger passives, six actives). Engine-state tests only.</summary>
public static partial class DuelsTests
{
    static void RunTreasureContentTests3()
    {
        Run("treasures 0.21: every scripted passive applies at Start of Game without an exception (both seats)", TAllPassivesApply, null);
        Run("treasure 0.21: Dragon Affinity", TDragonAffinity, FinalTreasures2.DragonAffinity);
        Run("treasure 0.21: Sticky Fingers", TStickyFingers, FinalTreasures2.StickyFingers);
        Run("treasure 0.21: Grommash's Armguards", TGrommash, FinalTreasures2.GrommashsArmguards);
        Run("treasure 0.21: All Together Now", TAllTogetherNow, FinalTreasures2.AllTogetherNow);
        Run("treasure 0.21: Endurance Training", TEnduranceTraining, FinalTreasures2.EnduranceTraining);
        Run("treasure 0.21: Emerald Goggles", TEmeraldGoggles, FinalTreasures2.EmeraldGoggles);
        Run("treasure 0.21: Khadgar's Scrying Orb", TKhadgar, FinalTreasures2.KhadgarsScryingOrb);
        Run("treasure 0.21: Scepter of Summoning", TScepter, FinalTreasures2.ScepterOfSummoning);
        Run("treasure 0.21: Ring of Haste", TRingOfHaste, FinalTreasures2.RingOfHaste);
        Run("treasure 0.21: Sunstrider's Crown", TSunstrider, FinalTreasures2.SunstridersCrown);
        Run("treasure 0.21: Greedy Gains", TGreedyGains, FinalTreasures2.GreedyGains);
        Run("treasure 0.21: Meek Mastery", TMeekMastery, FinalTreasures2.MeekMastery);
        Run("treasure 0.21: Kindling Flame", () => TSchoolSpellDamage(FinalTreasures2.KindlingFlame, "FIRE", "FROST"), FinalTreasures2.KindlingFlame);
        Run("treasure 0.21: Bitter Cold", () => TSchoolSpellDamage(FinalTreasures2.BitterCold, "FROST", "FIRE"), FinalTreasures2.BitterCold);
        Run("treasure 0.21: Natural Force", () => TSchoolSpellDamage(FinalTreasures2.NaturalForce, "NATURE", "FIRE"), FinalTreasures2.NaturalForce);
        Run("treasure 0.21: Blood Shields", TBloodShields, FinalTreasures2.BloodShields);
        Run("treasure 0.21: Cadaver Collector", TCadaverCollector, FinalTreasures2.CadaverCollector);
        Run("treasure 0.21: Ghouls Rush In", TGhoulsRushIn, FinalTreasures2.GhoulsRushIn);
        Run("treasure 0.21: Cold Feet Pact", TColdFeet, FinalTreasures2.ColdFeetPact);
        Run("treasure 0.21: Open the Doorways", TOpenDoorways, FinalTreasures2.OpenTheDoorways);
        Run("treasure 0.21: Orb of Revelation", TOrbOfRevelation, FinalTreasures2.OrbOfRevelation);
        Run("treasure 0.21: Battle Totem", TBattleTotem, FinalTreasures2.BattleTotem);
        Run("treasure 0.21: Totem of the Dead", TTotemOfTheDead, FinalTreasures2.TotemOfTheDead);
        Run("treasure 0.21: Stargazing", TStargazing, FinalTreasures2.Stargazing);
        Run("treasure 0.21: Pillage the Fallen", TPillage, FinalTreasures2.PillageTheFallen);
        Run("treasure 0.21: Potion of Sparking", TPotionOfSparking, FinalTreasures2.PotionOfSparking);
        Run("treasure 0.21: Brittle Bones", TBrittleBones, FinalTreasures2.BrittleBones);
        Run("treasure 0.21: Deathly Death!", TDeathlyDeath, FinalTreasures2.DeathlyDeath);
        Run("treasure 0.21: Ring of Black Ice", TRingOfBlackIce, FinalTreasures2.RingOfBlackIce);
        Run("treasure 0.21: Special Delivery", TSpecialDelivery, FinalTreasures2.SpecialDelivery);
        Run("treasure 0.21: Freeze Solid", TFreezeSolid, FinalTreasures2.FreezeSolid);
        Run("treasure 0.21: Gentleman's Top Hat", TTopHat, FinalTreasures2.TopHat);
        Run("treasure 0.21: Clockwork Assistant", TClockwork, FinalTreasures2.ClockworkAssistant);
        Run("treasure 0.21: Butch", TButch, FinalTreasures2.Butch);
        Run("treasure 0.21: Loyal Sidekick", TLoyalSidekick, FinalTreasures2.LoyalSidekick);
        Run("treasure 0.21: Blade of the Burning Sun", TBurningSun, FinalTreasures2.BladeOfTheBurningSun);
        Run("treasure 0.21: Princess", TPrincess, FinalTreasures2.Princess);
    }

    static void TEngineTreasureRunReloads()
    {
        string folder = Work("engine-treasures");
        var m = ReadyRun(folder, 5151);
        m.Current.ActiveTreasures.Add(FinalTreasures.Deathcharger); m.Current.ActiveTreasures.Add(FinalTreasureActives.GoldenKobold);
        Check(m.Validate(m.Current) == null, "validate: " + m.Validate(m.Current));
        m.Store.Save(m.Current);
        var again = new RunManager(catalog, DuelsRules.Default(), pool, registry, new SaveStore(folder), id => EnginePool.HeroClasses(catalog.Card(id)));
        var st = again.LoadCurrent();
        Check(st != null && st.ActiveTreasures.Contains(FinalTreasures.Deathcharger) && st.ActiveTreasures.Contains(FinalTreasureActives.GoldenKobold), "run not reloaded: " + string.Join(" | ", again.Log.ToArray()));
    }

    static void TAllPassivesApply()
    {
        var bad = new List<string>();
        foreach (var e in registry.Entries.Where(x => x.Kind == "Passive").ToList())
            foreach (int seat in new[] { 1, 2 })
            {
                try
                {
                    var g = TG(); var c = seat == 1 ? g.Player1 : g.Player2;
                    var applied = registry.ApplyPassivesNow(c, new[] { e.Id }, false);
                    if (applied.Count != 1) bad.Add(e.Id + ": not applied (" + string.Join(";", registry.Log.Skip(Math.Max(0, registry.Log.Count - 2)).ToArray()) + ")");
                    g.DeathProcessingAndAuraUpdate();
                    // (an effect-less player enchantment is kept by the engine only when history is recorded: not checked here)
                }
                catch (Exception ex) { bad.Add(e.Id + " seat " + seat + ": " + ex.GetBaseException().GetType().Name + " " + ex.GetBaseException().Message + " @ " + (ex.GetBaseException().StackTrace ?? "").Split((char)10).FirstOrDefault()); }
            }
        Check(bad.Count == 0, string.Join(" | ", bad.Distinct().ToArray()));
    }

    static void Clear(Controller p) { while (p.HandZone.Count > 0) p.HandZone.Remove(p.HandZone[0]); }
    static string MinionOf(Func<PoolCard, bool> f) { return pool.All.Where(c => c.Type == "MINION" && c.Implemented && f(c)).OrderBy(c => (c.Text ?? "").Length).ThenBy(c => c.Id).Select(c => c.Id).First(); }
    static void Refresh(Game g) { g.DeathProcessingAndAuraUpdate(); }

    static void TDragonAffinity()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.DragonAffinity); Clear(p);
        string dragon = MinionOf(c => c.Races.Contains("DRAGON") && c.Cost >= 2 && c.Cost <= 6 && !c.Keywords.Contains("BATTLECRY"));
        var a = ToHand(p, dragon); var b = ToHand(p, dragon); Refresh(g);
        Check(a.Cost == a.Card.Cost - 1 && b.Cost == b.Card.Cost - 1, "before: " + a.Cost);
        Mana(p, 10); Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == a)); Refresh(g);
        Check(b.Cost == b.Card.Cost, "after the first Dragon: " + b.Cost);
        Pass(g); Refresh(g);
        Check(b.Cost == b.Card.Cost - 1, "next turn: " + b.Cost);
    }

    static void TStickyFingers()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.StickyFingers); Clear(p);
        var original = ToHand(p, Vanilla(3));
        Play(g, p, TreasureContent.BagOfCoins, null);      // Coins are created by an effect
        var made = FinalTreasures.AddToHand(p, Cards.FromId(Vanilla(3)), p.Hero); made[GameTag.CREATOR] = p.Hero.Id; Refresh(g);
        Check(original.Cost == 3 && made.Cost == 2, "sticky: original " + original.Cost + " created " + made.Cost);
        Check(p.HandZone.Where(x => x.Card.Id == TreasureContent.Coin).All(x => x.Cost == 0), "coin went below 0");
    }

    static void TGrommash()
    {
        var g = TG(); var p = g.Player1; Create(p, "CS2_106", p.DeckZone);
        ApplyPassive(g, FinalTreasures2.GrommashsArmguards); Refresh(g);
        var w = p.HandZone.FirstOrDefault(x => x.Card.Id == "CS2_106");
        Check(w != null && w.Cost == w.Card.Cost - 1, "weapon drawn / cost " + (w == null ? "none" : w.Cost.ToString()));
    }

    static void TAllTogetherNow()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.AllTogetherNow); Clear(p);
        var big = ToHand(p, MinionOf(c => c.Keywords.Contains("BATTLECRY") && c.Cost == 4));
        var two = ToHand(p, MinionOf(c => c.Keywords.Contains("BATTLECRY") && c.Cost == 2));
        var plain = ToHand(p, Vanilla(4)); Refresh(g);
        Check(big.Cost == 3 && two.Cost == 2 && plain.Cost == 4, "all together " + big.Cost + "/" + two.Cost + "/" + plain.Cost);
    }

    static void TEnduranceTraining()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.EnduranceTraining); Clear(p);
        var t5 = ToHand(p, MinionOf(c => c.Keywords.Contains("TAUNT") && c.Cost == 5));
        var t2 = ToHand(p, MinionOf(c => c.Keywords.Contains("TAUNT") && c.Cost == 2));
        var plain = ToHand(p, Vanilla(5)); Refresh(g);
        Check(t5.Cost == 3 && t2.Cost == 1 && plain.Cost == 5, "endurance " + t5.Cost + "/" + t2.Cost + "/" + plain.Cost);
    }

    static void TEmeraldGoggles()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.EmeraldGoggles); Clear(p);
        var left = ToHand(p, Vanilla(4)); var right = ToHand(p, Vanilla(4)); Refresh(g);
        Check(left.Cost == 2 && right.Cost == 4, "goggles " + left.Cost + "/" + right.Cost);
        p.HandZone.Remove(left); Refresh(g);
        Check(right.Cost == 2, "new left-most " + right.Cost);
    }

    static void TKhadgar()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.KhadgarsScryingOrb); Clear(p);
        var s = ToHand(p, TreasureContent.PureCold); var m = ToHand(p, Vanilla(3)); Refresh(g);
        Check(s.Cost == 4 && m.Cost == 3, "khadgar " + s.Cost + "/" + m.Cost);
    }

    static void TScepter()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.ScepterOfSummoning); Clear(p);
        var big = ToHand(p, Vanilla(7)); var small = ToHand(p, Vanilla(4)); Refresh(g);
        Check(big.Cost == 5 && small.Cost == 4, "scepter " + big.Cost + "/" + small.Cost);
    }

    static void TRingOfHaste()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.RingOfHaste); Clear(p);
        var third = ToHand(p, Vanilla(5)); Refresh(g);
        Check(third.Cost == 5, "before " + third.Cost);
        PlayMinion(g, p, filler); PlayMinion(g, p, filler); Refresh(g);
        Check(third.Cost == 1, "third minion " + third.Cost);
        PlayMinion(g, p, filler); Refresh(g);
        Check(third.Cost == 5, "fourth " + third.Cost);
    }

    static void TSunstrider()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.SunstridersCrown); Clear(p);
        var third = ToHand(p, TreasureContent.PureCold);
        Play(g, p, TreasureContent.MageArmor, null); Play(g, p, TreasureContent.MageArmor, null); Refresh(g);
        Check(third.Cost == 1, "third spell " + third.Cost);
    }

    static void TGreedyGains()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.GreedyGains); Clear(p);
        var m = (Minion)ToHand(p, Vanilla(3)); var nine = ToHand(p, MinionOf(c => c.Cost == 9)); Refresh(g);
        Check(m.Cost == 5 && m.AttackDamage == m.Card.ATK + 2 && nine.Cost == 10, "greedy " + m.Cost + " atk " + m.AttackDamage + " nine " + nine.Cost);
        var b = Board(p, Vanilla(3)); Refresh(g);
        Check(b.AttackDamage == b.Card.ATK + 2 && b.Health == b.Card.Health + 2, "board +2/+2");
    }

    static void TMeekMastery()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.MeekMastery); Clear(p);
        var n = (Minion)ToHand(p, Vanilla(4)); var two = ToHand(p, Vanilla(2)); Refresh(g);
        Check(n.Cost == 3 && n.AttackDamage == n.Card.ATK + 1 && two.Cost == 2, "meek " + n.Cost + "/" + two.Cost);
    }

    static void TSchoolSpellDamage(string passive, string school, string other)
    {
        // the engine's Spell Damage bonus of a spell of that school (used by every $ damage): +1 with the passive, and
        // nothing for a spell of another school or for the opponent
        var g = TG(); var p = g.Player1;
        Func<string, Controller, IPlayable> spellOf = (sch, owner) => ToHand(owner, pool.All.Where(c => c.Type == "SPELL" && c.SpellSchool == sch && c.Implemented).OrderBy(c => c.Id).Select(c => c.Id).First());
        var mine = spellOf(school, p); var otherSchool = spellOf(other, p); var theirs = spellOf(school, g.Player2);
        int b0 = SpellDamageRules.Bonus(mine), o0 = SpellDamageRules.Bonus(otherSchool), t0 = SpellDamageRules.Bonus(theirs);
        ApplyPassive(g, passive);
        Check(SpellDamageRules.Bonus(mine) == b0 + 1, school + " bonus " + b0 + "->" + SpellDamageRules.Bonus(mine));
        Check(SpellDamageRules.Bonus(otherSchool) == o0 && SpellDamageRules.Bonus(theirs) == t0, "bonus leaked to another school / the opponent");
        Check(DuelsTreasureHooks.Installed, "hook not installed");
        // 0.27.2 (client report "spell school damage treasures don't work"): the bonus must reach REAL damage, with Power History
        // on as in the client - cast a damage spell of that school at the enemy hero with and without the passive
        Func<bool, int> dealt = with =>
        {
            HistoryGames = true;
            try
            {
                var g2 = TG(); var p2 = g2.Player1; if (with) ApplyPassive(g2, passive);
                foreach (var id in pool.All.Where(c => c.Type == "SPELL" && c.SpellSchool == school && c.Implemented && c.Cost <= 6
                    && (c.Text ?? "").IndexOf("Deal $", StringComparison.Ordinal) >= 0).OrderBy(c => (c.Text ?? "").Length).ThenBy(c => c.Id).Select(c => c.Id).Take(30))
                {
                    Mana(p2, 10);
                    var card = ToHand(p2, id);
                    var opt = p2.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && o.Target == g2.Player2.Hero);
                    if (opt == null) continue;
                    int before = g2.Player2.Hero.Health + g2.Player2.Hero.Armor;
                    if (!g2.Process(opt)) continue;
                    AnswerAll(g2);
                    lastSchoolSpell = id;
                    return before - (g2.Player2.Hero.Health + g2.Player2.Hero.Armor);
                }
                return -1;
            }
            finally { HistoryGames = false; }
        };
        int without = dealt(false), withPassive = dealt(true);
        Check(without > 0, "no " + school + " damage spell could hit the enemy hero");
        Check(withPassive == without + 1, school + " spell " + lastSchoolSpell + " dealt " + withPassive + " with the passive, " + without + " without (expected +1)");
    }
    static string lastSchoolSpell;

    static Game DkGame()
    {
        var g = TG(); typeof(Game).GetProperty("EnableCorpses").GetSetMethod(true).Invoke(g, new object[] { true }); return g;
    }

    static void TBloodShields()
    {
        var g = DkGame(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.BloodShields);
        CorpseRules.Gain(p, 5); int hp = p.Hero.BaseHealth;
        CorpseRules.TrySpend(p, 1); CorpseRules.TrySpend(p, 1);
        Check(p.Hero.BaseHealth == hp + 2, "blood shields " + hp + "->" + p.Hero.BaseHealth);
    }

    static void TCadaverCollector()
    {
        var g = DkGame(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.CadaverCollector);
        CorpseRules.Gain(p, 1); int a = CorpseRules.Available(p);
        CorpseRules.Gain(p, 1);
        Check(a == 2 && CorpseRules.Available(p) == 3, "cadaver " + a + "/" + CorpseRules.Available(p));
    }

    static void TGhoulsRushIn()
    {
        var g = DkGame(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.GhoulsRushIn);
        CorpseRules.Gain(p, 3); CorpseRules.TrySpend(p, 1); CorpseRules.TrySpend(p, 1);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures2.RisenGhoul) == 1 && Rush(p.BoardZone.First(m => m.Card.Id == FinalTreasures2.RisenGhoul)), "ghouls");
    }

    static void TColdFeet()
    {
        var g = DkGame(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.ColdFeetPact);
        CorpseRules.Gain(p, 7); EndTurn(g);
        var groom = p.BoardZone.FirstOrDefault(m => m.Card.Id == FinalTreasures2.RisenGroom);
        Check(groom != null && groom.AttackDamage == 3 && groom.Health == 3, "groom");
    }

    static IPlayable DiscoverOnce(Game g, Controller p)
    {
        Mana(p, 10);
        var disc = Discovering(pool.All.Where(c => c.Type == "SPELL" && c.Implemented && c.Keywords.Contains("DISCOVER") && c.Cost <= 3 && (c.Text ?? "").Length < 60).OrderBy(c => c.Id).Select(c => c.Id)).First();
        var card = ToHand(p, disc);
        Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == card));
        var d = g.GetPendingDecisions().FirstOrDefault(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
        Check(d != null, "no Discover choice from " + disc);
        string error; g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, new[] { d.Options[0].OptionId }), out error);
        return p.HandZone.LastOrDefault();
    }

    static void TOpenDoorways()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.OpenTheDoorways); Clear(p);
        var chosen = DiscoverOnce(g, p);
        Check(p.HandZone.Count(x => x.Card.Id == chosen.Card.Id) == 2, "copies " + p.HandZone.Count(x => x.Card.Id == chosen.Card.Id));
        int n = p.HandZone.Count; DiscoverOnce(g, p);
        Check(p.HandZone.Count == n + 1, "second Discover gave an extra copy");
    }

    static void TOrbOfRevelation()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.OrbOfRevelation); Clear(p);
        var s5 = ToHand(p, TreasureContent.PureCold); var s2 = ToHand(p, FinalTreasures.Spyglass);
        DiscoverOnce(g, p);
        Check(s5.Cost == 4 && s2.Cost == s2.Card.Cost, "orb " + s5.Cost + "/" + s2.Cost);
    }

    static void TBattleTotem()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.BattleTotem); g.DeathProcessingAndAuraUpdate();
        Check(p.ExtraBattlecry, "no Battlecry doubling");
        Check(!g.Player2.ExtraBattlecry, "opponent doubled");
    }

    static void TTotemOfTheDead()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.TotemOfTheDead); g.DeathProcessingAndAuraUpdate();
        var dc = Board(p, FinalTreasures.Deathcharger); int hp = p.Hero.Health;
        Play(g, p, TreasureContent.NecroticPoison, dc);
        Check(p.Hero.Health == hp - 6, "deathrattle ran " + (hp - p.Hero.Health) / 3 + " time(s)");
    }

    static void TStargazing()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.Stargazing); g.DeathProcessingAndAuraUpdate();
        int cost = p.Hero.HeroPower.Cost;
        Check(cost == p.Hero.HeroPower.Card.Cost - 1, "hero power cost " + cost);
        Mana(p, 10);
        Process(g, HeroPowerTask.Any(p));
        Check(!p.Hero.HeroPower.IsExhausted, "not refreshed after the first use");
        Process(g, HeroPowerTask.Any(p));
        Check(p.Hero.HeroPower.IsExhausted, "a third use is possible");
    }

    static void TPillage()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.PillageTheFallen);
        Play(g, p, FinalTreasureActives.BladeOfQuelDelar, null);
        var w = p.Hero.Weapon; w.Damage = w.Durability - 1;
        p.Hero.IsExhausted = false;
        Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == g.Player2.Hero));
        Check(p.Hero.Weapon != null && p.Hero.Weapon != w && p.Hero.Weapon.Card.Cost == 1 && p.Hero.Weapon.AttackDamage == p.Hero.Weapon.Card.ATK + 1, "pillage " + (p.Hero.Weapon == null ? "none" : p.Hero.Weapon.Card.Id));
        // 0.25 regression: equipping a new weapon over the current one keeps the NEW weapon (it used to loop forever)
        var g2 = TG(); var p2 = g2.Player1; ApplyPassive(g2, FinalTreasures2.PillageTheFallen);
        Play(g2, p2, FinalTreasureActives.BladeOfQuelDelar, null);
        var old = p2.Hero.Weapon;
        var next = PoolWeapon(x => x.Id != FinalTreasureActives.BladeOfQuelDelar);
        var played = ToHand(p2, next.Id); Mana(p2, 10);
        Process(g2, p2.Options().OfType<PlayCardTask>().First(o => o.Source == played));
        Check(p2.Hero.Weapon != null && p2.Hero.Weapon.Card.Id == next.Id && p2.Hero.Weapon != old, "replacing a weapon with Pillage: now " + (p2.Hero.Weapon == null ? "none" : p2.Hero.Weapon.Card.Id));
    }

    static PoolCard PoolWeapon(Func<PoolCard, bool> extra)
    {
        return pool.All.Where(c => c.Collectible && c.Implemented && c.Type == "WEAPON" && c.Text != null && !c.Text.Contains("Battlecry") && extra(c))
            .OrderBy(c => c.Cost).ThenBy(c => c.Id, StringComparer.Ordinal).First();
    }

    static void TPotionOfSparking()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.PotionOfSparking);
        var a = Board(g.Player2, Vanilla(4)); var mid = Board(g.Player2, Vanilla(4)); var c = Board(g.Player2, Vanilla(4));
        var rush = (Minion)PlayMinion(g, p, MinionOf(x => x.Keywords.Contains("RUSH") && x.Cost <= 4));
        int before = a.Damage + c.Damage;
        Process(g, p.Options().OfType<MinionAttackTask>().First(o => o.Source == rush && o.Target == mid));
        Check(a.Damage + c.Damage == before + 1, "adjacent damage " + (a.Damage + c.Damage - before));
    }

    static void TBrittleBones()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.BrittleBones);
        var e = Board(g.Player2, filler);
        Play(g, p, TreasureContent.NecroticPoison, e);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures2.VolatileSkeleton) == 1, "no skeleton");
        Play(g, p, TreasureContent.MageArmor, null);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures2.VolatileSkeleton) == 1, "skeleton without a kill");
        var sk = p.BoardZone.First(m => m.Card.Id == FinalTreasures2.VolatileSkeleton); int hp = g.Player2.Hero.Health;
        Play(g, p, TreasureContent.NecroticPoison, sk);
        Check(g.Player2.Hero.Health == hp - 2, "skeleton deathrattle");
    }

    static void TDeathlyDeath()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.DeathlyDeath);
        var a = Board(p, FinalTreasures.Deathcharger); var b = Board(p, FinalTreasures.Deathcharger); int hp = p.Hero.Health;
        Play(g, p, TreasureContent.NecroticPoison, a);
        Check(p.Hero.Health == hp - 6 && b.Zone == p.BoardZone, "deathly death " + (hp - p.Hero.Health));
    }

    static void TRingOfBlackIce()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.RingOfBlackIce);
        string five = Vanilla(5); var e = Board(g.Player2, five);
        e.IsFrozen = true; TaskRunnerFlush(g);
        var copy = p.HandZone.LastOrDefault(x => x.Card.Id == five);
        Check(copy != null && copy.Cost == 3, "copy " + (copy == null ? "none" : copy.Cost.ToString()));
        Pass(g); Check(copy.Cost == 5, "discount lasted");
    }

    static void TSpecialDelivery()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.SpecialDelivery);
        string rush = MinionOf(x => x.Keywords.Contains("RUSH") && x.Cost <= 4 && (x.Text ?? "").Length < 12);
        PlayMinion(g, p, rush);
        var copies = p.BoardZone.Where(m => m.Card.Id == rush).ToList();
        Check(copies.Count == 2 && copies.Any(m => m.Health == 1), "special delivery " + copies.Count);
        PlayMinion(g, p, rush);
        Check(p.BoardZone.Count(m => m.Card.Id == rush) == 3, "second Rush minion copied");
    }

    static void TFreezeSolid()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures2.FreezeSolid);
        var e = Board(g.Player2, Vanilla(6)); e.IsFrozen = true;
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DamageTask(1, SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g, p, p.Hero, e);
        Check(e.Damage == 3, "frozen enemy took " + e.Damage + " (1 + 2)");
        var f = Board(g.Player2, Vanilla(6));
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DamageTask(1, SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g, p, p.Hero, f);
        Check(f.Damage == 1, "unfrozen enemy took " + f.Damage);
    }

    static void TTopHat()
    {
        var g = TG(); var p = g.Player1; var a = Board(p, filler); var b = Board(p, filler);
        Play(g, p, FinalTreasures2.TopHat, a);
        Check(a.AttackDamage == a.Card.ATK + 2, "hat");
        Play(g, p, TreasureContent.NecroticPoison, a);
        Check(b.AttackDamage == b.Card.ATK + 2 && b.Health == b.Card.Health + 2, "hat not passed on");
    }

    static void TClockwork()
    {
        var g = TG(); var p = g.Player1;
        Play(g, p, TreasureContent.MageArmor, null); Play(g, p, TreasureContent.MageArmor, null);
        var m = (Minion)PlayMinion(g, p, FinalTreasures2.ClockworkAssistant); Refresh(g);
        Check(m.AttackDamage == 3 && m.Health == 3, "clockwork " + m.AttackDamage + "/" + m.Health);
    }

    static void TButch()
    {
        var g = TG(); var p = g.Player1; string beast = OfRace("BEAST");
        var b1 = Board(p, beast); Play(g, p, TreasureContent.NecroticPoison, b1);
        var e = Board(g.Player2, beast); Play(g, p, TreasureContent.NecroticPoison, e);   // an enemy Beast does not count
        var m = (Minion)PlayMinion(g, p, FinalTreasures2.Butch); Refresh(g);
        Check(m.AttackDamage == 3 && m.Health == 3 && Rush(m), "butch " + m.AttackDamage + "/" + m.Health);
    }

    static void TLoyalSidekick()
    {
        var g = TG(); var p = g.Player1; registry.ApplyRunUpgrades(g, 4, 0);
        var m = (Minion)PlayMinion(g, p, FinalTreasures2.LoyalSidekick); Refresh(g);
        Check(m.AttackDamage == 6 && m.Health == 6 && m.HasTaunt, "sidekick " + m.AttackDamage + "/" + m.Health);
        var g2 = TG(); var m2 = (Minion)PlayMinion(g2, g2.Player1, FinalTreasures2.LoyalSidekick); Refresh(g2);
        Check(m2.AttackDamage == 2, "no run: " + m2.AttackDamage);
    }

    static void TBurningSun()
    {
        var g = TG(); var p = g.Player1; var d = (Minion)Create(p, Vanilla(3), p.DeckZone); int atk = d.AttackDamage;
        Play(g, p, FinalTreasures2.BladeOfTheBurningSun, null);
        Check(d.AttackDamage == atk + 2, "deck minion attack");
        Ops_DestroyWeapon(g, p);
        Check(p.HandZone.Any(x => x.Card.Id == FinalTreasures2.BladeOfTheBurningSun), "not returned to hand");
    }

    static void Ops_DestroyWeapon(Game g, Controller p)
    {
        var w = p.Hero.Weapon; w.Damage = w.Durability - 1;
        p.Hero.IsExhausted = false;
        Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == g.Player2.Hero));
    }

    static void TPrincess()
    {
        var g = TG(); var p = g.Player1;
        Create(p, FinalTreasures.Deathcharger, p.DeckZone);
        var pr = (Minion)PlayMinion(g, p, FinalTreasures2.Princess);
        Check(pr[GameTag.TAG_SCRIPT_DATA_NUM_1] == Cards.FromId(FinalTreasures.Deathcharger).AssetId, "deathrattle not gained");
        int hp = p.Hero.Health;
        Play(g, p, TreasureContent.NecroticPoison, pr);
        Check(p.Hero.Health == hp - 3, "gained deathrattle did not run: " + (hp - p.Hero.Health));
    }
}
