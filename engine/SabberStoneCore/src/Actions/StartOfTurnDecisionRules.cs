using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;

namespace SabberStoneCore.Actions
{
    // Start listeners registered here run once per actor per turn at the resumable start tail,
    // after ordinary start effects and before the natural draw.
    internal static class StartOfTurnDecisionRules
    {
        private const int TickKey=824101;
        private static readonly Dictionary<string,SuspendableTask> Recipes=new(StringComparer.Ordinal);
        internal static void Register(string id,SuspendableTask recipe)=>Recipes.Add(id,recipe);
        internal static bool Run(Controller owner)
        {
            if(Recipes.Count==0)return true;
            var g=owner.Game;
            foreach(var actor in owner.BoardZone.Where(m=>Recipes.ContainsKey(m.Card.Id)&&!m.IsDead&&!m.IsSilenced).OrderBy(m=>m.OrderOfPlay).ToArray()){
                var marker=PayloadRules.Entries(actor,TickKey).FirstOrDefault();
                if(marker!=null&&marker[PayloadRules.Value]==g.Turn)continue;
                if(marker==null)PayloadRules.StoreValue(actor,TickKey,g.Turn,(PayloadPolicy)0);
                else marker[PayloadRules.Value]=g.Turn;
                Recipes[actor.Card.Id].Process(g,owner,actor,null,new TaskStack());
                if(g.Resolution.HasSuspendedEffect)return false;
                g.DeathProcessingAndAuraUpdate();
                if(g.State==State.COMPLETE)return false;
            }
            return true;
        }
    }
}
