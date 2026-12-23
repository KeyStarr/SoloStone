using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;

namespace SabberStoneCore.Actions
{
    /// <summary>Engine-owned Titan ability lifecycle: public spent pips are saved, internal actor links are per-entity.</summary>
    public static class TitanRules
    {
        private const int FirstActorTag = 33760;
        private const GameTag AbilityLocked = (GameTag)1020, FourthUnavailable = (GameTag)4790;
        private static readonly Dictionary<string,string[]> Abilities = new(StringComparer.Ordinal)
        {
            ["TTN_075"]=new[]{"TTN_075t","TTN_075t2","TTN_075t3"},
            ["TTN_092"]=new[]{"TTN_092t1","TTN_092t2","TTN_092t3"},
            ["TTN_415"]=new[]{"TTN_415t","TTN_415t2","TTN_415t3"},
            ["TTN_429"]=new[]{"TTN_429t","TTN_429t2","TTN_429t3"},
            ["TTN_721"]=new[]{"TTN_721t","TTN_721t1","TTN_721t2"},
            ["TTN_737"]=new[]{"TTN_737t","TTN_737t1","TTN_737t3"},
            ["TTN_800"]=new[]{"TTN_800t","TTN_800t2","TTN_800t3"},
            ["TTN_858"]=new[]{"TTN_858t1","TTN_858t2","TTN_858t3"},
            ["TTN_862"]=new[]{"TTN_862t1","TTN_862t2","TTN_862t3"},
            ["TTN_903"]=new[]{"TTN_903t","TTN_903t2","TTN_903t3"},
            ["TTN_960"]=new[]{"TTN_960t2","TTN_960t3","TTN_960t4"},
            ["YOG_516"]=new[]{"YOG_516t","YOG_516t2","YOG_516t3"}
        };
        public static string[] Catalog(string id)=>id!=null && Abilities.TryGetValue(id,out var result)?result.ToArray():Array.Empty<string>();
        public static bool IsTitan(Card card)=>card!=null && card.Implemented && card[GameTag.TITAN]>0
            && Abilities.TryGetValue(card.Id,out var ids) && ids.All(id=>Cards.FromId(id)?.Power?.PowerTask!=null);
        public static bool IsInternalTag(GameTag tag)=>(int)tag>=FirstActorTag && (int)tag<FirstActorTag+6;
        private static GameTag SpentTag(int n)=>(GameTag)((int)GameTag.TITAN_ABILITY_USED_1+n-1);
        private static GameTag ActorTag(int n)=>(GameTag)(FirstActorTag+n-1);
        public static int UsedAbilities(Minion body)=>Enumerable.Range(1,3).Count(i=>body[SpentTag(i)]!=0);
        private static bool Active(Minion body)=>body!=null && IsTitan(body.Card) && !body.IsSilenced && body[GameTag.TITAN]>0;
        public static bool BlocksAttack(Minion body)=>Active(body) && UsedAbilities(body)<3;
        public static IPlayable Actor(Minion body,int ability)
        {
            if(body==null || ability<1 || ability>3 || !Abilities.TryGetValue(body.Card.Id,out var ids)) return null;
            return body.Game.IdEntityDic.TryGetValue(body[ActorTag(ability)],out var actor)
                && actor.Card.Id==ids[ability-1] && actor.Controller==body.Controller
                && actor.Zone==actor.Controller.SetasideZone && actor[GameTag.PARENT_CARD]==body.Id ? actor:null;
        }
        internal static void RetireActors(Minion body)
        {
            if(body==null || !Abilities.ContainsKey(body.Card.Id)) return;
            for(int n=1;n<=3;n++)
            {
                if(body.Game.IdEntityDic.TryGetValue(body[ActorTag(n)],out var actor)
                    && actor[GameTag.PARENT_CARD]==body.Id && actor.Zone==actor.Controller.SetasideZone)
                {
                    actor[GameTag.PARENT_CARD]=0; actor.Controller.SetasideZone.Remove(actor);
                    actor[GameTag.ZONE]=(int)Zone.REMOVEDFROMGAME;
                }
                body.NativeTags.Remove(ActorTag(n));
            }
        }
        internal static void Reset(Minion body)
        {
            if(body==null || !Abilities.ContainsKey(body.Card.Id)) return;
            RetireActors(body);
            for(int n=1;n<=3;n++) if(body[SpentTag(n)]!=0) body[SpentTag(n)]=0;
            body.NativeTags.Remove(FourthUnavailable); body.NativeTags.Remove(GameTag.TITAN);
        }
        internal static void Silence(Minion body)
        {
            if(!Abilities.ContainsKey(body.Card.Id)) return;
            RetireActors(body); body[GameTag.TITAN]=0; body.UpdateAttackReadinessAfterKeywordLoss();
        }
        internal static void CopyState(Minion source,Minion copy)
        {
            if(source==null || copy==null || !Abilities.ContainsKey(source.Card.Id)) return;
            for(int n=1;n<=3;n++)
            { copy.NativeTags.Remove(ActorTag(n)); copy[SpentTag(n)]=source[SpentTag(n)]; }
        }
        internal static void EnteredBoard(Minion body)
        {
            if(!Active(body)) return;
            EnsureActors(body);
            if(body.Controller==body.Game.CurrentPlayer && UsedAbilities(body)<3
                && body.NumAttacksThisTurn<CombatRules.AttackLimit(body)) body.IsExhausted=false;
        }
        internal static void Refresh(Game g)
        {
            foreach(var body in g.Player1.BoardZone.Concat(g.Player2.BoardZone).Where(Active).ToArray()) EnsureActors(body);
        }
        private static void EnsureActors(Minion body)
        {
            if(!Active(body)) return;
            if(body[FourthUnavailable]==0) body[FourthUnavailable]=1;
            var ids=Abilities[body.Card.Id];var owner=body.Controller;
            for(int n=1;n<=3;n++)
            {
                var actor=Actor(body,n);if(actor!=null)continue;
                if(body.Game.IdEntityDic.TryGetValue(body[ActorTag(n)],out var old)
                    && old[GameTag.PARENT_CARD]==body.Id && old.Zone==old.Controller.SetasideZone)
                { old[GameTag.PARENT_CARD]=0;old.Controller.SetasideZone.Remove(old);old[GameTag.ZONE]=(int)Zone.REMOVEDFROMGAME; }
                actor=Entity.FromCard(owner,Cards.FromId(ids[n-1]),new EntityData
                { [GameTag.CREATOR]=body.Id,[GameTag.PARENT_CARD]=body.Id,[AbilityLocked]=body[SpentTag(n)] },zone:owner.SetasideZone);
                body[ActorTag(n)]=actor.Id;
                if(body.Game.History) body.Game.PowerHistory.Add(PowerHistoryBuilder.ShowEntity(actor));
            }
        }
        private static bool MayAct(Controller owner,Minion body)=>owner!=null && Active(body)
            && body.Game==owner.Game && body.Controller==owner && body.Zone==owner.BoardZone
            && owner.Game.IdEntityDic.TryGetValue(body.Id,out var actual) && ReferenceEquals(actual,body)
            && owner.Game.State==State.RUNNING && owner.Game.Step==Step.MAIN_ACTION && owner.Game.CurrentPlayer==owner
            && owner.Choice==null && owner.Opponent.Choice==null && !owner.Game.Resolution.HasSuspendedEffect
            && !body.IsDead && !body.ToBeDestroyed && !body.Untouchable && !body.IsDormant && !body.IsFrozen
            && (body.Card.Id!="TTN_960" || CardSets.Client.Sets.Wild.TitansAbilitiesWave4.HasPortal(body))
            && !body.CantAttack && body.NumAttacksThisTurn<CombatRules.AttackLimit(body) && UsedAbilities(body)<3;
        public static bool ValidCharacter(Controller owner,ICharacter target)=>target is Character character
            && !character.IsDead && !character.ToBeDestroyed
            && (target is not Minion m || m.Zone==m.Controller.BoardZone && !m.Untouchable)
            && (target.Controller==owner || !character.HasStealth && !character.IsImmune && !character.CantBeTargetedByOpponents);
        private static IEnumerable<Minion> Minions(Controller c)=>c.BoardZone.Interactable.Where(m=>!m.IsDead&&!m.ToBeDestroyed);
        private static IEnumerable<IPlayable> Targets(Controller owner,Minion body,string id)
        {
            var friendly=Minions(owner);var enemy=Minions(owner.Opponent);
            return id switch
            {
                "TTN_075t"=>friendly.Cast<ICharacter>().Concat(enemy).Concat(new ICharacter[]{owner.Hero,owner.Opponent.Hero})
                    .Where(t=>t.Id!=body.Id&&ValidCharacter(owner,t)).Cast<IPlayable>(),
                "TTN_429t"=>friendly.Concat(enemy).Where(m=>m[GameTag.TITAN]==0&&ValidCharacter(owner,m)),
                "TTN_429t2" or "TTN_737t"=>enemy.Where(m=>ValidCharacter(owner,m)),
                "TTN_800t2"=>friendly.Concat(enemy).Where(m=>m.Id!=body.Id&&ValidCharacter(owner,m)),
                "YOG_516t"=>owner.BoardZone.IsFull?Array.Empty<IPlayable>():enemy.Where(m=>ValidCharacter(owner,m)),
                _=>new IPlayable[]{null}
            };
        }
        public static IEnumerable<ActivateTitanTask> Options(Controller owner,Minion body)
        {
            if(!MayAct(owner,body))yield break;
            var ids=Abilities[body.Card.Id];
            for(int n=1;n<=3;n++)if(body[SpentTag(n)]==0)
                foreach(var target in Targets(owner,body,ids[n-1]))yield return new ActivateTitanTask(owner,body,n,target);
        }
        public static bool CanUse(Controller owner,Minion body,int ability,IPlayable target)
            =>MayAct(owner,body)&&ability>=1&&ability<=3&&body[SpentTag(ability)]==0
            &&Targets(owner,body,Abilities[body.Card.Id][ability-1]).Any(t=>ReferenceEquals(t,target));
        public static bool Use(Controller owner,Minion body,int ability,IPlayable target)
        {
            if(!CanUse(owner,body,ability,target))return false;
            var game=owner.Game;int scale=1<<UsedAbilities(body);
            EnsureActors(body);var actor=Actor(body,ability);if(actor==null)return false;
            game.Facts.AcceptPlayerAction(body);owner.NumOptionsPlayedThisTurn++;
            body[SpentTag(ability)]=1;actor[AbilityLocked]=1;
            body.NumAttacksThisTurn++;body.IsExhausted=body.NumAttacksThisTurn>=CombatRules.AttackLimit(body);
            if(game.History)game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.POWER,actor.Id,"",-1,target?.Id??0));
            try { actor.Card.Power.PowerTask.Process(game,owner,body,target,new TaskStack{Number=scale});game.DeathProcessingAndAuraUpdate(); }
            finally { if(game.History)game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd()); }
            return true;
        }
    }
}
