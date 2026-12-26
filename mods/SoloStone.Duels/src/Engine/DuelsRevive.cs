using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;
    using Card = SabberStoneCore.Model.Card;
    using Minion = SabberStoneCore.Model.Entities.Minion;
    using Controller = SabberStoneCore.Model.Entities.Controller;
    using IEntity = SabberStoneCore.Model.Entities.IEntity;

    /// <summary>
    /// 0.16: the Duels/Mercenaries keyword "Revive: (X)" ("When a minion with Revive dies, it goes Dormant and is resummoned in
    /// (X) turns"; "revived at the start of the controlling player's turn"; "as long as these minions are destroyed normally,
    /// they keep reviving endlessly" - hearthstone.wiki.gg Revive). The engine has no Revive, so:
    ///  - a prefix on the engine's death creation step (Game.GraveYard) notes every dying minion of a Revive card that is not
    ///    silenced (Revive is a printed keyword: Silence removes it; a transformed minion is another card) and its board slot;
    ///  - the postfix, once those minions are really in the graveyard, summons a NEW entity of the same card in that slot (the
    ///    old dead entity stays in the graveyard, no health is "restored") and makes it Dormant for X turns with the engine's own
    ///    timed Dormant (DormantRules.Make) and the client's own Revive enchantment "Reviving" (BOM_08_Merc_Reviving_01,
    ///    "Dormant. Awaken in @ turns."), so the client shows its native dormant countdown and awakening;
    ///  - DormantRules ticks at the start of the controller's turns and awakens it (Rush/Charge readiness by the engine).
    /// It is not a Deathrattle and not Reborn: both still work independently (a Reborn Revive minion comes back twice).
    /// The death itself is a normal death (Corpse, death triggers). A full board at that moment: no revive.
    /// Works for every game, including AI search copies (static hook, per-game state).
    /// </summary>
    public static class DuelsRevive
    {
        /// <summary>Card id -> Revive turns (filled by content).</summary>
        public static readonly Dictionary<string, int> Turns = new Dictionary<string, int>(StringComparer.Ordinal);
        public const string RevivingEnchantment = "BOM_08_Merc_Reviving_01";
        public static int Revived, SkippedFullBoard;
        public static string InstallError;
        private static bool installed;

        private sealed class Pending { public int Id; public int Position; public int ControllerId; }

        public static bool Install(Harmony harmony)
        {
            if (installed) return true;
            try
            {
                var graveyard = AccessTools.Method(typeof(Game), "GraveYard");
                if (graveyard == null) throw new MissingMethodException("Game.GraveYard");
                harmony.Patch(graveyard, prefix: new HarmonyMethod(typeof(DuelsRevive), "BeforeGraveYard"), postfix: new HarmonyMethod(typeof(DuelsRevive), "AfterGraveYard"));
                installed = true;
                return true;
            }
            catch (Exception error) { InstallError = error.GetBaseException().Message; return false; }
        }

        public static bool Installed { get { return installed; } }

        private static void BeforeGraveYard(Game __instance, out List<Pending> __state)
        {
            __state = null;
            try
            {
                if (Turns.Count == 0 || __instance == null || __instance.DeadMinions == null || __instance.DeadMinions.Count == 0) return;
                foreach (var m in __instance.DeadMinions)
                {
                    if (m == null || m.Zone != m.Controller.BoardZone || m.IsSilenced || !Turns.ContainsKey(m.Card.Id)) continue;
                    if (__state == null) __state = new List<Pending>();
                    __state.Add(new Pending { Id = m.Id, Position = m.ZonePosition, ControllerId = m.Controller.PlayerId });
                }
            }
            catch (Exception) { __state = null; }
        }

        private static void AfterGraveYard(Game __instance, List<Pending> __state)
        {
            if (__state == null) return;
            foreach (var p in __state.OrderBy(x => x.Position))
            {
                try
                {
                    SabberStoneCore.Model.Entities.IPlayable entity;
                    if (!__instance.IdEntityDic.TryGetValue(p.Id, out entity)) continue;
                    var dead = entity as Minion;
                    if (dead == null || dead.Zone != dead.Controller.GraveyardZone) continue;   // did not really die (consumed, moved)
                    var owner = dead.Controller;
                    if (owner.BoardZone.IsFull) { SkippedFullBoard++; continue; }
                    ReviveNow(__instance, owner, dead.Card, Math.Min(p.Position, owner.BoardZone.Count), dead, Turns[dead.Card.Id]);
                }
                catch (Exception) { }
            }
        }

        /// <summary>Summons a new entity of 'card' at 'position' and makes it Dormant for 'turns' (Revive).</summary>
        public static Minion ReviveNow(Game game, Controller owner, Card card, int position, IEntity source, int turns)
        {
            if (game.History) game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, source.Id, card.Id, 0, 0));
            try
            {
                var c = owner; var k = card; SabberStoneCore.Model.Zones.IZone zone = null; int eid = -1, pos = -1; IEntity creator = source;
                var fresh = (Minion)SabberStoneCore.Model.Entities.Entity.FromCard(ref c, ref k, null, ref zone, ref eid, ref pos, ref creator);
                Generic.SummonBlock(game, fresh, position, source);
                if (fresh.Zone != owner.BoardZone) return null;
                DormantRules.Make(fresh, turns, RevivingEnchantment, fresh);
                Revived++;
                return fresh;
            }
            finally { if (game.History) game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd()); }
        }
    }
}
