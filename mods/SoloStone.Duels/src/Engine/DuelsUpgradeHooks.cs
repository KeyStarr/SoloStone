using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SoloStoneMods.Duels.Core;

namespace SoloStoneMods.Duels.Engine
{
    using Game = SabberStoneCore.Model.Game;
    using Card = SabberStoneCore.Model.Card;

    /// <summary>
    /// "(Improves during run)" inside one match (0.8). The match registers each player's run values (from the run's wins,
    /// DuelsTreasureUpgradeService) on THAT game only; every entity of an improving card then carries its value in
    /// TAG_SCRIPT_DATA_NUM_1 - the tag the card scripts read and the client's ScriptDataNum1 text builder shows as @:
    ///  - cards already in the deck or hand when the match starts get it at MainBegin (Apply);
    ///  - cards created later (drawn copies, generated copies, cards shuffled in, AI copies) get it as they are created,
    ///    through a prefix of the engine's entity factory Entity.FromCard (tags preset there reach the client's FULL_ENTITY).
    /// A copy that already carries a value (Copy keeps the source's tags) keeps it. Card definitions are never changed, so
    /// ordinary SoloStone games and other matches are unaffected. Bot search clones are separate Game objects without a
    /// registration: a copy generated INSIDE a search keeps the card's base value (documented AI limitation).
    /// </summary>
    public static class DuelsUpgradeHooks
    {
        private sealed class State { public readonly Dictionary<int, Dictionary<string, int>> ByPlayer = new Dictionary<int, Dictionary<string, int>>(); }

        private static readonly ConditionalWeakTable<Game, State> games = new ConditionalWeakTable<Game, State>();
        private static bool installed;
        public static string InstallError;
        public static int Stamped;
        private const GameTag SpellburstTag = (GameTag)1427;

        public static bool Install(Harmony harmony)
        {
            if (installed) return true;
            try
            {
                var fromCard = typeof(SabberStoneCore.Model.Entities.Entity).GetMethods(   // 0.18: NOT typeof(Entity): the client's Entity shadows it in the plugin build
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                    .FirstOrDefault(m => m.Name == "FromCard" && m.GetParameters().Length == 8 &&
                        m.GetParameters()[2].ParameterType == typeof(IDictionary<GameTag, int>) &&
                        m.GetParameters()[7].ParameterType == typeof(int));
                if (fromCard == null) throw new MissingMethodException("Entity.FromCard(controller, card, tags, zone, id, zonePos, creator, rebornFrom)");
                harmony.Patch(fromCard, prefix: new HarmonyMethod(typeof(DuelsUpgradeHooks), "BeforeFromCard"));
                installed = true;
                return true;
            }
            catch (Exception error) { InstallError = error.GetBaseException().Message; return false; }
        }

        public static bool Installed { get { return installed; } }

        /// <summary>0.33: copies of a match share its (fixed) improvement values.</summary>
        internal static void CopyState(Game from, Game to)
        {
            State s, t;
            if (from != null && to != null && games.TryGetValue(from, out s) && !games.TryGetValue(to, out t)) games.Add(to, s);
        }

        private static void BeforeFromCard(ref Controller controller, ref Card card, ref IDictionary<GameTag, int> tags)
        {
            try
            {
                if (controller == null || card == null) return;
                // Client keyword tags the engine does not model (SPELLBURST 1427, kept on Duels cards by EngineCards.Build)
                // live only on the card; FULL_ENTITY carries entity tags, so they are preset on the entity, in every game.
                int keyword;
                if (card.Tags.TryGetValue(SpellburstTag, out keyword) && keyword != 0)
                {
                    if (tags == null) tags = NewEntityTags();
                    if (!tags.ContainsKey(SpellburstTag)) tags[SpellburstTag] = keyword;
                }
                int value;
                if (!TryValue(controller, card.Id, out value)) return;
                if (tags == null) tags = NewEntityTags();
                if (!tags.ContainsKey(GameTag.TAG_SCRIPT_DATA_NUM_1)) { tags[GameTag.TAG_SCRIPT_DATA_NUM_1] = value; Stamped++; }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 0.30 ROOT CAUSE of "Signature Treasures invisible in hand" (Embercaster, every "(Improves during run)" card): the
        /// preset dictionary must be the engine's own EntityData, never a plain Dictionary. Entity's constructor keeps an
        /// EntityData it is given as the entity's tag store but COPIES any other dictionary; with Power History on, Playable's
        /// constructor then writes CONTROLLER (and Entity's ENTITY_ID) into the dictionary it was given - the copy's source,
        /// not the entity. Such an entity had CONTROLLER 0 in its own tags, its SHOW_ENTITY said CONTROLLER=0, and the client
        /// never placed the card in any zone (Gameplay.log "Failed to find controller for entity: Embercaster ... player=0"):
        /// missing from the mulligan (and silently mulliganed away), missing from the hand after a draw. The engine itself
        /// passes `tags ?? new EntityData()` (Entity.FromCard). EntityData is internal: created through its public constructor.
        /// </summary>
        private static System.Type entityDataType;
        internal static IDictionary<GameTag, int> NewEntityTags()
        {
            if (entityDataType == null)
                entityDataType = typeof(SabberStoneCore.Model.Entities.Entity).Assembly.GetType("SabberStoneCore.Model.Entities.EntityData", true);
            return (IDictionary<GameTag, int>)Activator.CreateInstance(entityDataType);
        }

        private static bool TryValue(Controller controller, string cardId, out int value)
        {
            value = 0;
            State state; Dictionary<string, int> values;
            return controller.Game != null && games.TryGetValue(controller.Game, out state)
                && state.ByPlayer.TryGetValue(controller.PlayerId, out values) && values.TryGetValue(cardId, out value);
        }

        /// <summary>Registers both players' run values on this game and sets them on the improving cards that already
        /// exist (deck, hand, board, set-aside). Returns how many entities were set.</summary>
        public static int Apply(Game game, DuelsTreasureUpgradeService service, int player1Wins, int player2Wins)
        {
            if (game == null || service == null) return 0;
            var state = games.GetOrCreateValue(game);
            state.ByPlayer[1] = service.ValuesFor(player1Wins);
            state.ByPlayer[2] = service.ValuesFor(player2Wins);
            int set = 0;
            foreach (var p in new[] { game.Player1, game.Player2 })
            {
                var values = state.ByPlayer[p.PlayerId];
                foreach (var e in p.DeckZone.Cast<IPlayable>().Concat(p.HandZone).Concat(p.BoardZone).Concat(p.SetasideZone).ToList())
                {
                    int v;
                    if (!values.TryGetValue(e.Card.Id, out v)) continue;
                    if (e[GameTag.TAG_SCRIPT_DATA_NUM_1] != v) e[GameTag.TAG_SCRIPT_DATA_NUM_1] = v;
                    set++;
                }
            }
            return set;
        }

        /// <summary>The value this controller's run gives the card in this game (null: no registration).</summary>
        public static int? ValueFor(Controller controller, string cardId)
        {
            int v;
            return controller != null && TryValue(controller, cardId, out v) ? (int?)v : null;
        }
    }
}
