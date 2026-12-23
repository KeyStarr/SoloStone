using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SabberStoneCore.Actions
{
    /// <summary>The durable controller actor references the physical held Mirage. A played copy leaves a placeholder,
    /// then the next own turn transforms that same placeholder into a minion still present in the deck.</summary>
    internal static class BadlandsMirageRules
    {
        private static IPlayable Placeholder(Controller owner,IPlayable source)
        {
            if(owner.HandZone.IsFull)return null;
            var entry=Entity.FromCard(owner,Cards.FromId("WW_337t"),new EntityData{[GameTag.DISPLAYED_CREATOR]=source.Id,[GameTag.CANT_PLAY]=1});
            return Generic.AddHandPhase(owner,entry)?entry:null;
        }
        internal static void Create(Controller owner,IPlayable source)
        {
            var held=Placeholder(owner,source);if(held==null)return;
            Generic.AddEnchantmentBlock(owner.Game,Cards.FromId("WW_337e"),source,owner,held.Id);
        }
        internal static void Tick(Enchantment actor)
        {
            var owner=actor.Controller;
            if(actor.ScriptTag1==0){
                var replacement=Placeholder(owner,actor);if(replacement==null)return;
                actor[GameTag.TAG_SCRIPT_DATA_NUM_1]=replacement.Id;
            }
            if(!owner.Game.IdEntityDic.TryGetValue(actor.ScriptTag1,out var entry)||entry.Zone!=owner.HandZone){actor.Remove();return;}
            var minions=owner.DeckZone.OfType<Minion>().ToArray();
            var card=minions.Length==0?Cards.FromId("WW_337t"):minions[minions.Length==1?0:owner.Game.Random.Next(minions.Length)].Card;
            if(minions.Length>1)owner.Game.OnRandomHappened(true);
            var next=Generic.ChangeEntityBlock(owner,entry,card,true);
            if(next==null)return;
            next[GameTag.CANT_PLAY]=card.Id=="WW_337t"?1:0;
            actor[GameTag.TAG_SCRIPT_DATA_NUM_1]=next.Id;
        }
        internal static void AfterPlay(Enchantment actor,IPlayable played)
        {
            if(played?.Id!=actor.ScriptTag1)return;
            var next=Placeholder(actor.Controller,actor);
            actor[GameTag.TAG_SCRIPT_DATA_NUM_1]=next?.Id??0;
        }
    }
}
