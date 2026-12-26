// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Linq;
using System.Collections.Generic;
using SoloStone.Mercenaries;
using Side = SoloStone.Mercenaries.CombatSide;
using Role = SoloStone.Mercenaries.MercenaryRole;
using Kind = SoloStone.Mercenaries.CombatEffectKind;
using Recipient = SoloStone.Mercenaries.EffectRecipients;

internal static class Program
{
    private static int assertions;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        assertions++;
    }
    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException) { Check(true, message); return; }
        Check(false, message);
    }
    private static CombatEffect E(Kind kind, Recipient recipient = Recipient.Selected, int amount = 0, int second = 0) =>
        new CombatEffect(kind, recipient, amount, second);
    private static CombatAbility A(string name, int speed, Kind effect, int amount = 0,
        TargetMode target = TargetMode.Enemy, int cooldown = 0, bool unlocked = true) =>
        new CombatAbility(name, speed, cooldown, target, new[] { E(effect, target == TargetMode.None ? Recipient.Self : Recipient.Selected, amount) }, unlocked);
    private static CombatantDefinition U(string name, Role role, int attack, int hp, params CombatAbility[] abilities) =>
        new CombatantDefinition(name, role, attack, hp, abilities);
    private static MercenariesCombat B(CombatantDefinition[] player, CombatantDefinition[] enemy, int seed = 7, int limit = 20) =>
        new MercenariesCombat(player, enemy, seed, limit);
    private static int Id(MercenariesCombat combat, string name, Side side = Side.Player) =>
        combat.Units.Single(x => x.Definition.Id == name && x.Side == side).RuntimeId;
    private static CombatantView V(MercenariesCombat combat, string id, Side side = Side.Player) => combat.FindUnit(Id(combat, id, side));
    private static int[] ResolveOrder(MercenariesCombat c, int turn = 1) => c.Events
        .Where(e => e.Kind == CombatEventKind.Resolved && e.Turn == turn).Select(e => e.Actor).ToArray();

    public static void Main()
    {
        RolesAndAttack();
        DeploymentAndReplacement();
        OrderedCombatAndTargeting();
        StatusAndEffects();
        CooldownAndAi();
        PassiveAndSummon();
        ComboAndSchool();
        AdjacentAndRepeatedEffects();
        DebuffsAndReactions();
        ValidationAndDeterminism();
        Console.WriteLine("PASS: " + assertions + " Mercenaries combat assertions");
    }
    private static void RolesAndAttack()
    {
        foreach (Role a in Enum.GetValues<Role>())
        foreach (Role b in Enum.GetValues<Role>())
        {
            bool expected = (a == Role.Protector && b == Role.Fighter) || (a == Role.Fighter && b == Role.Caster) ||
                (a == Role.Caster && b == Role.Protector);
            Check(MercenariesCombat.HasRoleAdvantage(a,b) == expected, "role triangle " + a + "/" + b);
        }
        var p = U("p", Role.Protector, 4, 20, A("strike", 3, Kind.Strike));
        var e = U("e", Role.Fighter, 3, 7);
        var c = B(new[] { p }, new[] { e });
        c.ConfirmNomination();
        int player = Id(c, "p"), enemy = Id(c, "e", Side.Opponent);
        Check(c.TryChooseAction(Side.Player, player, 0, enemy), "strike chosen");
        c.ResolveTurn();
        Check(c.Result == CombatResult.PlayerWin, "role crit kills enemy");
        Check(V(c, "p").Health == 17, "killed defender still retaliates");
        var damage = c.Events.Where(x => x.Kind == CombatEventKind.Damage).ToArray();
        Check(damage.Length == 2 && damage[0].Critical && !damage[1].Critical, "crit event and retaliation");
        Check(damage[0].TargetAfter.Health == 0, "damage snapshot captures lethal");
        var d = B(new[] { U("a", Role.Neutral, 5, 5, A("hit", 2, Kind.Strike)) }, new[] { U("b", Role.Neutral, 5, 5) });
        d.ConfirmNomination();
        d.TryChooseAction(Side.Player, Id(d, "a"), 0, Id(d, "b", Side.Opponent));
        d.ResolveTurn();
        Check(d.Result == CombatResult.Draw, "simultaneous lethal is draw");
        Check(!d.ResolveTurn() && !d.ConfirmNomination(), "finished battle immutable");
    }
    private static void DeploymentAndReplacement()
    {
        var party = Enumerable.Range(1,6).Select(x => U("p" + x, Role.Neutral, 0, 3)).ToArray();
        var c = B(party, new[] { U("enemy", Role.Neutral, 0, 99, A("blast", 1, Kind.Damage, 4)) });
        Check(c.RequiredNomination(Side.Player) == 3, "three opening slots");
        Check(!c.TryDeploy(Side.Opponent, Id(c, "p1")), "wrong side rejected");
        Check(c.TryDeploy(Side.Player, Id(c, "p6")), "choose reserve");
        Check(!c.TryDeploy(Side.Player, Id(c, "p6")), "cannot deploy twice");
        c.ConfirmNomination();
        Check(c.Phase == CombatPhase.Preparation && c.Turn == 1, "turn one");
        Check(c.Units.Count(x => x.Side == Side.Player && x.Zone == CombatZone.Active) == 3, "three active");
        Check(V(c, "p6").BoardPosition == 0 && V(c, "p1").BoardPosition == 1, "chosen deployment order");
        Check(!c.TryDeploy(Side.Player, Id(c, "p4")), "deployment outside nomination");
        Check(!c.TryChooseAction(Side.Player, Id(c, "p4"), 0), "reserve cannot act");
        c.TryChooseAction(Side.Opponent, Id(c, "enemy", Side.Opponent), 0, Id(c, "p6"));
        c.ResolveTurn();
        Check(c.Result == CombatResult.Ongoing && c.Phase == CombatPhase.Nomination, "reserve keeps party alive");
        Check(V(c, "p6").Zone == CombatZone.Defeated && c.RequiredNomination(Side.Player) == 1, "replacement opens");
        Check(c.TryDeploy(Side.Player, Id(c, "p5")), "replacement choice");
        c.ConfirmNomination();
        Check(c.Turn == 2 && V(c, "p5").BoardPosition == 2, "replacement after existing units");
    }
    private static void OrderedCombatAndTargeting()
    {
        var slow = A("slow", 7, Kind.Damage, 1);
        var speedy = new CombatAbility("speedup", 0, 0, TargetMode.Friendly, new[] { E(Kind.Speed, Recipient.Selected, -6) });
        var medium = A("medium", 4, Kind.Damage, 1);
        var c = B(new[] { U("slow", Role.Neutral, 0, 30, slow), U("fast", Role.Neutral, 0, 30, speedy) },
            new[] { U("medium", Role.Neutral, 0, 30, medium) });
        c.ConfirmNomination();
        var s = Id(c, "slow"); var f = Id(c, "fast"); var m = Id(c, "medium", Side.Opponent);
        c.TryChooseAction(Side.Player, s, 0, m);
        c.TryChooseAction(Side.Player, f, 0, s);
        c.TryChooseAction(Side.Opponent, m, 0, s);
        c.ResolveTurn();
        Check(ResolveOrder(c).SequenceEqual(new[] { f, s, m }), "mid-turn speed reorders actions");

        var attack = A("attack", 5, Kind.Strike);
        var spell = A("spell", 2, Kind.Damage, 1);
        var taunt = new CombatantDefinition("taunt", Role.Neutral, 0, 15, Array.Empty<CombatAbility>(), permanentTaunt:true);
        var c2 = B(new[] { U("a", Role.Neutral, 1, 20, attack, spell) },
            new[] { U("b", Role.Neutral, 0, 20), taunt });
        c2.ConfirmNomination();
        int a = Id(c2, "a"), b = Id(c2, "b", Side.Opponent), t = Id(c2, "taunt", Side.Opponent);
        Check(c2.LegalTargets(a,0).SequenceEqual(new[] { t }), "taunt blocks attacks");
        Check(c2.LegalTargets(a,1).Count == 2, "taunt does not block spell");
        Check(!c2.TryChooseAction(Side.Player,a,0,b), "invalid attack target rejected");
        Check(c2.TryChooseAction(Side.Player,a,1,b), "spell can bypass taunt");
        Check(c2.TryChooseAction(Side.Player,a,0,t), "replacement action allowed");
        c2.ResolveTurn();
        Check(V(c2,"taunt",Side.Opponent).Health == 14 && V(c2,"b",Side.Opponent).Health == 20, "only latest choice resolves");

        var nuke = A("nuke",1,Kind.Damage,10);
        var l = B(new[] { U("a",Role.Neutral,0,10,nuke), U("b",Role.Neutral,0,10,medium) },
            new[] { U("x",Role.Neutral,0,2,medium), U("y",Role.Neutral,0,20) });
        l.ConfirmNomination();
        int x = Id(l,"x",Side.Opponent);
        l.TryChooseAction(Side.Player,Id(l,"a"),0,x);
        l.TryChooseAction(Side.Player,Id(l,"b"),0,x);
        l.TryChooseAction(Side.Opponent,x,0,Id(l,"a"));
        l.ResolveTurn();
        Check(V(l,"y",Side.Opponent).Health == 19, "dead target retargets to remaining legal enemy");
        Check(l.Events.Any(e => e.Kind == CombatEventKind.Skipped && e.Actor == x), "dead actor skips");

        for(int seed=0;seed<20;seed++)
        {
            var tied = B(new[] { U("a",Role.Neutral,0,99,medium), U("b",Role.Neutral,0,99,medium) },
                new[] { U("x",Role.Neutral,0,99,medium), U("y",Role.Neutral,0,99,medium) },seed);
            tied.ConfirmNomination();
            int pa=Id(tied,"a"),pb=Id(tied,"b"),ex=Id(tied,"x",Side.Opponent),ey=Id(tied,"y",Side.Opponent);
            tied.TryChooseAction(Side.Player,pb,0,ex);
            tied.TryChooseAction(Side.Opponent,ey,0,pa);
            tied.TryChooseAction(Side.Player,pa,0,ex);
            tied.TryChooseAction(Side.Opponent,ex,0,pa);
            tied.ResolveTurn();
            var order=ResolveOrder(tied);
            Check(order.SequenceEqual(new[] { pb,pa,ey,ex }) || order.SequenceEqual(new[] { ey,ex,pb,pa }), "ties preserve within-side selection order");
        }
    }
    private static void StatusAndEffects()
    {
        var freeze = A("freeze", 1, Kind.Freeze, 1);
        var strike = A("strike", 5, Kind.Strike);
        var c = B(new[] { U("fast",Role.Neutral,0,20,freeze) }, new[] { U("slow",Role.Neutral,4,20,strike) });
        c.ConfirmNomination();
        int p=Id(c,"fast"), e=Id(c,"slow",Side.Opponent);
        c.TryChooseAction(Side.Player,p,0,e); c.TryChooseAction(Side.Opponent,e,0,p);
        c.ResolveTurn();
        Check(V(c,"fast").Health==20 && c.Events.Any(x=>x.Kind==CombatEventKind.Skipped && x.Actor==e), "freeze cancels queued action");
        Check(c.TryChooseAction(Side.Opponent,e,0,p), "one-turn freeze expires");
        var shielded = new CombatantDefinition("shielded",Role.Neutral,0,10,Array.Empty<CombatAbility>(),startsShielded:true);
        var dmg=A("poke",1,Kind.Damage,2);
        var heal=A("heal",8,Kind.Heal,100,TargetMode.Friendly);
        var buff = new CombatAbility("buff",0,0,TargetMode.Friendly,new[] { E(Kind.Buff,Recipient.Selected,4,5) });
        var c2=B(new[] { U("a",Role.Neutral,0,10,dmg,heal,buff) },new[]{ shielded });
        c2.ConfirmNomination();
        p=Id(c2,"a");e=Id(c2,"shielded",Side.Opponent);
        c2.TryChooseAction(Side.Player,p,0,e); c2.ResolveTurn();
        Check(V(c2,"shielded",Side.Opponent).Health==10 && !V(c2,"shielded",Side.Opponent).Shield,"shield absorbs first hit");
        c2.TryChooseAction(Side.Player,p,0,e); c2.ResolveTurn();
        Check(V(c2,"shielded",Side.Opponent).Health==8,"second hit lands");
        c2.TryChooseAction(Side.Player,p,2,p); c2.ResolveTurn();
        Check(V(c2,"a").Attack==4 && V(c2,"a").MaximumHealth==15 && V(c2,"a").Health==15,"buff increases max and current health");
        c2.TryChooseAction(Side.Player,p,1,p); c2.ResolveTurn();
        Check(V(c2,"a").Health==15,"heal bounded by health cap");
        var root = A("root",1,Kind.Root,1);
        var c3 = B(new[]{U("p",Role.Neutral,0,20,root)},new[]{U("e",Role.Neutral,4,20,strike,dmg)});
        c3.ConfirmNomination(); p=Id(c3,"p");e=Id(c3,"e",Side.Opponent);
        c3.TryChooseAction(Side.Player,p,0,e);c3.TryChooseAction(Side.Opponent,e,0,p);c3.ResolveTurn();
        Check(V(c3,"p").Health==20,"root cancels strikes");
        c3.TryChooseAction(Side.Player,p,0,e);c3.TryChooseAction(Side.Opponent,e,1,p);c3.ResolveTurn();
        Check(V(c3,"p").Health==18,"root does not prevent spell");
        var cloak=A("cloak",0,Kind.Stealth,2,TargetMode.None);
        var c4=B(new[]{U("p",Role.Neutral,0,20,cloak)},new[]{U("e",Role.Neutral,4,20,strike)});
        c4.ConfirmNomination();p=Id(c4,"p");e=Id(c4,"e",Side.Opponent);
        c4.TryChooseAction(Side.Player,p,0);c4.TryChooseAction(Side.Opponent,e,0,p);c4.ResolveTurn();
        Check(V(c4,"p").Health==20 && c4.LegalTargets(e,0).Count==0,"stealth invalidates targeted attack across turns");
        Check(!c4.TryChooseAction(Side.Opponent,e,0,p),"stealthed opponent cannot be selected");
        c4.ResolveTurn();
        Check(c4.LegalTargets(e,0).SequenceEqual(new[]{p}),"stealth expiry restores targeting");
        var eotFreeze=new CombatPassive(PassiveTrigger.EndTurn,new[]{E(Kind.Freeze,Recipient.AllEnemies,1)});
        var freezer=new CombatantDefinition("freezer",Role.Neutral,0,20,Array.Empty<CombatAbility>(),passives:new[]{eotFreeze});
        var c5=B(new[]{freezer},new[]{U("e",Role.Neutral,4,20,strike)});
        c5.ConfirmNomination();p=Id(c5,"freezer");e=Id(c5,"e",Side.Opponent);
        c5.ResolveTurn();
        Check(!c5.TryChooseAction(Side.Opponent,e,0,p),"end-turn freeze carries into next preparation");
    }
    private static void CooldownAndAi()
    {
        var slow = A("limited",2,Kind.Damage,5,cooldown:1);
        var locked = A("locked",0,Kind.Damage,50,unlocked:false);
        var hit=A("basic",2,Kind.Damage,1);
        var c=B(new[]{U("p",Role.Fighter,0,20,slow,locked,hit)},new[]{U("e",Role.Neutral,0,20)});
        c.ConfirmNomination();
        int p=Id(c,"p"),e=Id(c,"e",Side.Opponent);
        Check(!c.TryChooseAction(Side.Player,p,0,e),"starts on cooldown");
        Check(!c.TryChooseAction(Side.Player,p,1,e),"locked ability is rejected");
        c.ResolveTurn();
        Check(V(c,"e",Side.Opponent).Health==20,"no action autofilled for player");
        Check(c.TryChooseAction(Side.Player,p,0,e),"cooldown ready next turn");
        c.ResolveTurn();
        Check(V(c,"e",Side.Opponent).Health==15,"cooldown ability resolved");
        Check(!c.TryChooseAction(Side.Player,p,0,e),"one following turn of cooldown");
        Check(c.ChooseAiActions(Side.Player)==1 && c.ChooseAiActions(Side.Player)==0,"local AI chooses once, no overrides");
        c.ResolveTurn();
        Check(V(c,"e",Side.Opponent).Health==14,"AI uses available basic; no locked skill");
        Check(c.TryChooseAction(Side.Player,p,0,e),"cooldown ready again");
        var role=B(new[]{U("attacker",Role.Fighter,0,10,hit)},new[]{U("tank",Role.Neutral,0,30),U("caster",Role.Caster,0,30)});
        role.ConfirmNomination(); role.ChooseAiActions(Side.Player); role.ResolveTurn();
        Check(V(role,"caster",Side.Opponent).Health==28 && V(role,"tank",Side.Opponent).Health==30,"AI prefers role advantage");
        // Shielded opponent used to make the estimated hit = zero, so the AI passed indefinitely.
        var boss = new CombatantDefinition("barrier",Role.Neutral,0,2,Array.Empty<CombatAbility>(),startsShielded:true);
        var slowPoke=A("slow-poke",100,Kind.Damage,1);
        var noOpHeal=A("full-health-heal",0,Kind.Heal,10,TargetMode.Friendly);
        var aiBreak=B(new[]{U("a",Role.Neutral,0,10,noOpHeal,slowPoke)},new[]{boss});
        aiBreak.ConfirmNomination();
        Check(aiBreak.ChooseAiActions(Side.Player)==1,"AI selects actual shield-breaking action rather than no-op heal");
        aiBreak.ResolveTurn();
        Check(!V(aiBreak,"barrier",Side.Opponent).Shield && V(aiBreak,"barrier",Side.Opponent).Health==2,"AI removes shield with positive damage");
        for(int i=0;i<2;i++){Check(aiBreak.ChooseAiActions(Side.Player)==1,"AI attacks even when speed exceeds damage score");aiBreak.ResolveTurn();}
        Check(aiBreak.Result==CombatResult.PlayerWin,"AI finishes shielded boss rather than hitting turn cap");

        var guarded=new CombatantDefinition("guarded",Role.Neutral,8,8,Array.Empty<CombatAbility>(),startsShielded:true);
        var strike=A("strike",5,Kind.Strike);
        var risky=B(new[]{U("a",Role.Neutral,1,10,strike)},new[]{guarded});
        risky.ConfirmNomination();
        Check(risky.ChooseAiActions(Side.Player)==1,"hostile progress stays eligible despite retaliation estimate");
        risky.ResolveTurn();
        Check(!V(risky,"guarded",Side.Opponent).Shield && V(risky,"a").Health==2,"risky attack removes shield and receives retaliation");

        var idle=B(new[]{U("a",Role.Neutral,0,10,noOpHeal,A("nothing",0,Kind.Damage,0))},new[]{boss});
        idle.ConfirmNomination();
        Check(idle.ChooseAiActions(Side.Player)==0,"zero damage and maximum-health heal are both no-ops");
        idle.ResolveTurn();
        Check(V(idle,"barrier",Side.Opponent).Shield,"zero damage does not strip shield");
    }
    private static void PassiveAndSummon()
    {
        var token=new CombatantDefinition("token",Role.Neutral,0,4,Array.Empty<CombatAbility>(),isSummon:true);
        var summon=new CombatAbility("spawn",0,0,TargetMode.None,new[]{new CombatEffect(Kind.Summon,Recipient.Self,summon:token)});
        var death=new CombatPassive(PassiveTrigger.Death,new[]{ E(Kind.Damage,Recipient.AllEnemies,3) });
        var enemy=new CombatantDefinition("enemy",Role.Neutral,0,2,Array.Empty<CombatAbility>(),passives:new[]{death});
        var c=B(new[]{U("p",Role.Neutral,0,10,summon,A("kill",1,Kind.Damage,2))},new[]{enemy});
        c.ConfirmNomination(); int p=Id(c,"p"),e=Id(c,"enemy",Side.Opponent);
        c.TryChooseAction(Side.Player,p,0);
        c.ResolveTurn();
        Check(c.Units.Count(x=>x.Definition.IsSummon && x.Zone==CombatZone.Active)==1,"summon created");
        c.TryChooseAction(Side.Player,p,1,e); c.ResolveTurn();
        Check(c.Result==CombatResult.PlayerWin && V(c,"p").Health==7,"death passive resolves before winner");
        Check(c.Units.Single(x=>x.Definition.IsSummon).Health==1,"AoE includes summons");
        var summonOnly=B(new[]{U("p",Role.Neutral,0,2,summon)},new[]{U("e",Role.Neutral,0,10,A("kill",1,Kind.Damage,3))});
        summonOnly.ConfirmNomination(); p=Id(summonOnly,"p");e=Id(summonOnly,"e",Side.Opponent);
        summonOnly.TryChooseAction(Side.Player,p,0);
        summonOnly.TryChooseAction(Side.Opponent,e,0,p);
        summonOnly.ResolveTurn();
        Check(summonOnly.Result==CombatResult.OpponentWin,"summons alone don't keep party alive");
        var opening = new CombatPassive(PassiveTrigger.Deployment,new[]{E(Kind.Damage,Recipient.AllEnemies,2)});
        var opener = new CombatantDefinition("opening",Role.Neutral,0,10,Array.Empty<CombatAbility>(),passives:new[]{opening});
        var openingBattle=B(new[]{opener},new[]{U("enemy",Role.Neutral,0,10)});
        openingBattle.TryDeploy(Side.Player,Id(openingBattle,"opening"));
        openingBattle.ConfirmNomination();
        Check(V(openingBattle,"enemy",Side.Opponent).Health==8,"deployment passive sees both nominated boards");
        Check(openingBattle.Events.Count(x=>x.Kind==CombatEventKind.Passive)==1,"deployment passive resolves once");
        openingBattle.ResolveTurn();
        Check(V(openingBattle,"enemy",Side.Opponent).Health==8,"deployment passive is not repeated every turn");
    }
    private static void ComboAndSchool()
    {
        var fire = new CombatAbility("ember", 1, 0, TargetMode.Enemy,
            new[] { E(Kind.Damage, Recipient.Selected, 1) }, school: CombatSchool.Fire);
        var combo = new CombatAbility("combo", 4, 0, TargetMode.Enemy, new[]
        {
            E(Kind.Damage, Recipient.Selected, 1),
            new CombatEffect(Kind.Damage, Recipient.Selected, 5, school: CombatSchool.Fire,
                condition: CombatEffectCondition.PriorAllySchool),
            new CombatEffect(Kind.Damage, Recipient.Selected, 3, tribe: CombatTribe.Dragon,
                condition: CombatEffectCondition.PriorAllyTribe),
            new CombatEffect(Kind.Damage, Recipient.Selected, 2, tribe: CombatTribe.Dragon,
                condition: CombatEffectCondition.AllyOfTribe)
        }, school: CombatSchool.Fire);
        var dragon = new CombatantDefinition("source", Role.Neutral, 0, 20, new[] { fire }, tribe: CombatTribe.Dragon);
        var comboUnit = U("combo", Role.Neutral, 0, 20, combo);
        var target = U("target", Role.Neutral, 0, 40);
        var c = B(new[] { dragon, comboUnit }, new[] { target });
        c.ConfirmNomination();
        int foe = Id(c, "target", Side.Opponent);
        Check(c.TryChooseAction(Side.Player, Id(c, "combo"), 0, foe), "late combo queued first");
        Check(c.TryChooseAction(Side.Player, Id(c, "source"), 0, foe), "earlier allied school action queued second");
        c.ResolveTurn();
        Check(V(c, "target", Side.Opponent).Health == 28,
            "combo uses resolved allied school/tribe and active tribe, not queue order");
        c.TryChooseAction(Side.Player, Id(c, "combo"), 0, foe);
        c.ResolveTurn();
        Check(V(c, "target", Side.Opponent).Health == 25,
            "combo history resets between turns; own cast cannot trigger own combo");
        var enemyFire = B(new[] { comboUnit }, new[] { U("opponent", Role.Neutral, 0, 30, fire) });
        enemyFire.ConfirmNomination();
        enemyFire.TryChooseAction(Side.Opponent, Id(enemyFire, "opponent", Side.Opponent), 0, Id(enemyFire, "combo"));
        enemyFire.TryChooseAction(Side.Player, Id(enemyFire, "combo"), 0, Id(enemyFire, "opponent", Side.Opponent));
        enemyFire.ResolveTurn();
        Check(V(enemyFire, "opponent", Side.Opponent).Health == 29, "enemy school cast is not allied combo");
        var aiCombo = new CombatAbility("only-combo", 5, 0, TargetMode.Enemy, new[]
        {
            new CombatEffect(Kind.Damage, Recipient.Selected, 9, school: CombatSchool.Frost,
                condition: CombatEffectCondition.PriorAllySchool, conditionSchool: CombatSchool.Fire)
        });
        var ai = B(new[] { dragon, U("combo", Role.Neutral, 0, 20, aiCombo) }, new[] { target });
        ai.ConfirmNomination();
        Check(ai.ChooseAiActions(Side.Player) == 2, "AI plans combo from its own earlier queued school");
        ai.ResolveTurn();
        Check(V(ai, "target", Side.Opponent).Health == 30, "AI successfully resolves Frost damage conditioned on a prior Fire combo");
        Check(aiCombo.Effects[0].School == CombatSchool.Frost && aiCombo.Effects[0].ConditionSchool == CombatSchool.Fire, "condition and effect schools are independent");

        var power = new CombatPassive(PassiveTrigger.Deployment, new[]
        {
            new CombatEffect(Kind.SchoolPower, Recipient.Self, 2, school: CombatSchool.Fire),
            new CombatEffect(Kind.SchoolWeakness, Recipient.AllEnemies, 3, school: CombatSchool.Fire)
        });
        var ward = new CombatPassive(PassiveTrigger.Deployment, new[]
        {
            E(Kind.DamageReduction, Recipient.Self, 2),
            new CombatEffect(Kind.DamageReduction, Recipient.Self, 1, school: CombatSchool.Fire)
        });
        var blast = new CombatAbility("blast", 1, 0, TargetMode.Enemy, new[] { E(Kind.Damage, Recipient.Selected, 5) },
            school: CombatSchool.Fire);
        var magic = new CombatantDefinition("mage", Role.Protector, 0, 30, new[] { blast }, passives: new[] { power });
        var victim = new CombatantDefinition("victim", Role.Fighter, 0, 40, Array.Empty<CombatAbility>(), passives: new[] { ward });
        var schools = B(new[] { magic }, new[] { victim });
        schools.ConfirmNomination();
        var snapshot = V(schools, "mage");
        Check(snapshot.SchoolPower[CombatSchool.Fire] == 2 &&
            V(schools,"victim",Side.Opponent).SchoolWeakness[CombatSchool.Fire] == 3, "school state in immutable snapshot");
        schools.TryChooseAction(Side.Player, Id(schools, "mage"), 0, Id(schools, "victim", Side.Opponent));
        schools.ResolveTurn();
        Check(V(schools, "victim", Side.Opponent).Health == 23, "school power + weakness, critical, resistance and flat reduction order");
        Reject(() => new CombatEffect(Kind.SchoolPower, Recipient.Self, 1), "school power needs explicit school");
        Reject(() => new CombatEffect(Kind.Damage, Recipient.Selected, 1, condition: CombatEffectCondition.PriorAllySchool),
            "school combo needs explicit school");
        Reject(() => new CombatEffect(Kind.Damage, Recipient.Selected, 1, conditionSchool: CombatSchool.Fire), "unused condition-school metadata rejected");
        Reject(() => new CombatEffect(Kind.Damage, Recipient.Selected, 1, condition: CombatEffectCondition.PriorAllyTribe),
            "tribe combo needs explicit tribe");
    }

    private static void AdjacentAndRepeatedEffects()
    {
        var adjacent = new CombatAbility("flanks", 1, 0, TargetMode.Enemy,
            new[] { E(Kind.Damage, Recipient.AdjacentToSelected, 2) });
        var cleave = new CombatAbility("cleave", 1, 0, TargetMode.Enemy,
            new[] { E(Kind.Damage, Recipient.SelectedAndAdjacent, 3) });
        var multi = new CombatAbility("volley", 1, 0, TargetMode.Enemy,
            new[] { new CombatEffect(Kind.MultiHit, Recipient.Selected, 2, hits: 3) });
        var c = B(new[] { U("a", Role.Neutral, 0, 20, adjacent, cleave, multi) },
            new[] { U("left", Role.Neutral, 0, 20), U("middle", Role.Neutral, 0, 20), U("right", Role.Neutral, 0, 20) });
        c.ConfirmNomination();
        c.TryChooseAction(Side.Player, Id(c,"a"), 0, Id(c,"middle",Side.Opponent)); c.ResolveTurn();
        Check(V(c,"left",Side.Opponent).Health == 18 && V(c,"middle",Side.Opponent).Health == 20 &&
            V(c,"right",Side.Opponent).Health == 18, "adjacent effect excludes center and orders actual live neighbors");
        c.TryChooseAction(Side.Player, Id(c,"a"), 1, Id(c,"left",Side.Opponent)); c.ResolveTurn();
        Check(V(c,"left",Side.Opponent).Health == 15 && V(c,"middle",Side.Opponent).Health == 17 &&
            V(c,"right",Side.Opponent).Health == 18, "edge cleave hits one neighbor plus selected unit");
        var shielded = new CombatantDefinition("shield", Role.Neutral, 0, 10, Array.Empty<CombatAbility>(), startsShielded: true);
        var repeat = B(new[] { U("a", Role.Neutral, 0, 20, multi) }, new[] { shielded });
        repeat.ConfirmNomination();
        repeat.TryChooseAction(Side.Player, Id(repeat,"a"), 0, Id(repeat,"shield",Side.Opponent)); repeat.ResolveTurn();
        Check(V(repeat,"shield",Side.Opponent).Health == 6 && !V(repeat,"shield",Side.Opponent).Shield,
            "ordered multiple hits strip shield once then deal positive damage");
        Check(repeat.Events.Where(e => e.Kind == CombatEventKind.Damage).Select(e => e.Amount).SequenceEqual(new[] {0,2,2}),
            "multiple hit snapshots are independent damage events");
        var random = new CombatAbility("random", 1, 0, TargetMode.None,
            new[] { new CombatEffect(Kind.MultiHit, Recipient.RandomEnemy, 4, hits: 3) });
        string Trace(int seed)
        {
            var r = B(new[] { U("a", Role.Neutral, 0, 20, random) },
                new[] { U("one", Role.Neutral, 0, 3), U("two", Role.Neutral, 0, 3), U("three", Role.Neutral, 0, 3) }, seed);
            r.ConfirmNomination();
            Check(r.ChooseAiActions(Side.Player) == 1, "AI scores multi-random attack without drawing");
            r.ResolveTurn();
            var hits = r.Events.Where(e => e.Kind == CombatEventKind.Damage).Select(e => e.Target).ToArray();
            Check(hits.Length == 3 && hits.Distinct().Count() == 3 && r.Result == CombatResult.PlayerWin,
                "random repeated hit redraws only from surviving units");
            return string.Join(",", hits);
        }
        for (int seed = 0; seed < 10; seed++) Check(Trace(seed) == Trace(seed), "random hits deterministic " + seed);
        Reject(() => new CombatEffect(Kind.MultiHit, Recipient.Selected, 1, hits: 17), "bounded multi-hit count");
        Reject(() => new CombatEffect(Kind.Damage, Recipient.Selected, 1, hits: 2), "ordinary damage rejects unused repeated-hit parameter");
    }

    private static void DebuffsAndReactions()
    {
        var bleed = new CombatAbility("bleed",1,0,TargetMode.Enemy,
            new[] { E(Kind.Bleed, Recipient.Selected, 3), E(Kind.AttackDebuff, Recipient.Selected, 5) });
        var heal = A("heal",2,Kind.Heal,1,TargetMode.Friendly);
        var p = U("p",Role.Neutral,0,20,bleed);
        var e = U("e",Role.Neutral,3,20,heal);
        var c = B(new[] { p },new[] { e });
        c.ConfirmNomination();
        int enemy = Id(c,"e",Side.Opponent);
        c.TryChooseAction(Side.Player,Id(c,"p"),0,enemy); c.ResolveTurn();
        Check(V(c,"e",Side.Opponent).Health == 17 && V(c,"e",Side.Opponent).Bleed == 3 &&
            V(c,"e",Side.Opponent).Attack == 0, "bleed ticks without role crit and attack debuff floors zero");
        c.TryChooseAction(Side.Opponent,enemy,0,enemy); c.ResolveTurn();
        Check(V(c,"e",Side.Opponent).Health == 18 && V(c,"e",Side.Opponent).Bleed == 0,
            "healing clears accumulated bleed");
        var full = B(new[] { p },new[] { e });
        full.ConfirmNomination();
        enemy = Id(full,"e",Side.Opponent);
        full.TryChooseAction(Side.Player,Id(full,"p"),0,enemy);
        full.TryChooseAction(Side.Opponent,enemy,0,enemy); full.ResolveTurn();
        Check(V(full,"e",Side.Opponent).Health == 20 && V(full,"e",Side.Opponent).Bleed == 0,
            "positive heal clears bleed even when already full health");

        var poison = new CombatAbility("venom",1,0,TargetMode.Enemy,new[]
        {
            E(Kind.Poison,Recipient.Self,2), E(Kind.Damage,Recipient.Selected,1)
        });
        var shielded = new CombatantDefinition("shield",Role.Neutral,0,30,Array.Empty<CombatAbility>(),startsShielded:true);
        var venom = B(new[] { U("p",Role.Neutral,0,20,poison) },new[] { shielded });
        venom.ConfirmNomination();
        venom.TryChooseAction(Side.Player,Id(venom,"p"),0,Id(venom,"shield",Side.Opponent)); venom.ResolveTurn();
        Check(V(venom,"shield",Side.Opponent).Health == 30 && V(venom,"p").Poisonous && venom.Result == CombatResult.Ongoing,
            "shielded zero damage cannot trigger poison");
        venom.TryChooseAction(Side.Player,Id(venom,"p"),0,Id(venom,"shield",Side.Opponent)); venom.ResolveTurn();
        Check(venom.Result == CombatResult.PlayerWin, "positive hostile poisoned damage is lethal");

        var dealt = new CombatPassive(PassiveTrigger.DamageDealt,new[]{ E(Kind.Buff,Recipient.Self,1) });
        var taken = new CombatPassive(PassiveTrigger.DamageTaken,new[]{ E(Kind.Buff,Recipient.Self,2) });
        var witness = new CombatPassive(PassiveTrigger.AllyResolved,new[]{ E(Kind.Buff,Recipient.Self,3) });
        var hitter = new CombatantDefinition("hitter",Role.Neutral,0,20,new[]{A("hit",1,Kind.Damage,2)},passives:new[]{dealt});
        var ally = new CombatantDefinition("ally",Role.Neutral,0,20,Array.Empty<CombatAbility>(),passives:new[]{witness});
        var reactive = new CombatantDefinition("reactive",Role.Neutral,0,20,Array.Empty<CombatAbility>(),passives:new[]{taken});
        var battle = B(new[]{hitter,ally},new[]{reactive});
        battle.ConfirmNomination();
        battle.TryChooseAction(Side.Player,Id(battle,"hitter"),0,Id(battle,"reactive",Side.Opponent)); battle.ResolveTurn();
        Check(V(battle,"hitter").Attack == 1 && V(battle,"ally").Attack == 3 &&
            V(battle,"reactive",Side.Opponent).Attack == 2, "positive damage and completed ally action trigger respective passives");
        Check(battle.Events.Count(ev=>ev.Kind==CombatEventKind.Passive)==3, "exactly one notification per matching passive");

        var loopPassive = new CombatPassive(PassiveTrigger.DamageTaken,new[]{E(Kind.Damage,Recipient.AllEnemies,1)});
        var loopPlayer = new CombatantDefinition("p",Role.Neutral,0,100000,new[]{A("start",1,Kind.Damage,1)},passives:new[]{loopPassive});
        var loopEnemy = new CombatantDefinition("e",Role.Neutral,0,100000,Array.Empty<CombatAbility>(),passives:new[]{loopPassive});
        var loop = B(new[]{loopPlayer},new[]{loopEnemy});
        loop.ConfirmNomination();
        loop.TryChooseAction(Side.Player,Id(loop,"p"),0,Id(loop,"e",Side.Opponent)); loop.ResolveTurn();
        Check(loop.Result == CombatResult.Draw && loop.Events.Count(ev=>ev.Kind==CombatEventKind.Passive)==4096,
            "recursive damage reactions terminate at explicit budget");
    }

    private static void ValidationAndDeterminism()
    {
        var unit=U("one",Role.Neutral,0,10);
        Reject(()=>B(new[]{unit,unit},new[]{unit}),"duplicate party identity");
        Reject(()=>B(Array.Empty<CombatantDefinition>(),new[]{unit}),"empty party");
        Reject(()=>new CombatAbility("bad",1,0,TargetMode.None,new[]{E(Kind.Damage)}),"bad target/effect agreement");
        Reject(()=>new CombatPassive(PassiveTrigger.Death,new[]{E(Kind.Damage)}),"passive cannot select target");
        Reject(()=>new CombatEffect(Kind.Freeze,Recipient.Selected,0),"invalid duration");
        var cap=B(new[]{unit},new[]{unit},limit:2);
        cap.ConfirmNomination(); cap.ResolveTurn(); cap.ResolveTurn();
        Check(cap.Result==CombatResult.Draw,"finite idle battle");
        var concede=B(new[]{unit},new[]{unit});
        Check(concede.ConcededBy==null,"ongoing combat has no concession");
        concede.Concede(Side.Player); concede.Concede(Side.Opponent);
        Check(concede.Result==CombatResult.OpponentWin,"concession terminal and immutable");
        Check(concede.ConcededBy==Side.Player,"first conceding side remains recorded");
        Check(cap.ConcededBy==null,"ordinary terminal result has no conceding side");
        var opponentConcede=B(new[]{unit},new[]{unit});
        opponentConcede.Concede(Side.Opponent);
        Check(opponentConcede.ConcededBy==Side.Opponent && opponentConcede.Result==CombatResult.PlayerWin,"opponent concession side and result");
        var events=concede.Events;
        Check(events.Count==1 && events[0].Kind==CombatEventKind.Finished,"one terminal event");

        string Run(int seed)
        {
            var a=A("hit",3,Kind.Damage,2);
            var p=Enumerable.Range(1,4).Select(i=>U("p"+i,Role.Fighter,0,8,a)).ToArray();
            var e=Enumerable.Range(1,4).Select(i=>U("e"+i,Role.Caster,0,8,a)).ToArray();
            var c=B(p,e,seed);
            for(int guard=0;guard<50 && c.Result==CombatResult.Ongoing;guard++)
            {
                if(c.Phase==CombatPhase.Nomination)c.ConfirmNomination();
                if(c.Phase==CombatPhase.Preparation){c.ChooseAiActions(Side.Player);c.ChooseAiActions(Side.Opponent);c.ResolveTurn();}
            }
            Check(c.Result!=CombatResult.Ongoing,"seeded AI battle completes");
            return string.Join(";",c.Events.Select(x=>$"{x.Turn},{x.Kind},{x.Actor},{x.Target},{x.Ability},{x.Amount},{x.Critical}"));
        }
        for(int seed=0;seed<30;seed++)
            Check(Run(seed)==Run(seed),"deterministic event traces for seed "+seed);
    }
}
