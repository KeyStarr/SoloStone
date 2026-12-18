using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

namespace SoloStone.MarchLichKing
{
    /// <summary>
    /// The rule each "if" card checks, shared by its effect, its target prompt and its yellow hand highlight. SoloStone's PoweredUp
    /// registry evaluates these before every packet, so the highlight follows the condition both ways. Manathirst needs no list:
    /// every card that prints a threshold registers the threshold itself.
    /// </summary>
    internal static class Conditions
    {
        internal static bool UndeadDied(IPlayable card) { return Effects.UndeadDied(card.Controller); }
        internal static bool Manathirst(IPlayable card) { return Effects.Manathirst(card); }
        internal static bool ThreeSpellsHeld(IPlayable card) { return Mechanics.SpellsWhileHeld(card) >= 3; }
        internal static bool SpellLastTurn(IPlayable card) { return Mechanics.PlayedLastTurn(card.Controller, f => f.CardType == CardType.SPELL); }

        internal static bool ElementalLastTurn(IPlayable card)
        {
            return Mechanics.PlayedLastTurn(card.Controller, f => f.Races.Contains(Race.ELEMENTAL) || f.Races.Contains(Race.ALL));
        }

        internal static bool OtherClassThisTurn(IPlayable card)
        {
            var history = card.Game.HistoryFacts.Query;
            var owner = card.Controller;
            return history.CompletedPlays(history.ThisTurn).Any(f => f.ControllerId == owner.Id && f.DefinitionKnown &&
                Mechanics.IsOtherClass(f.Definition.Materialize(), owner));
        }

        internal static bool HasDiscarded(IPlayable card)
        {
            int owner = card.Controller.Id;
            return card.Game.HistoryFacts.Query.Discards().Any(d => d.ControllerId == owner);
        }

        internal static bool NoDeckMinions(IPlayable card) { return !card.Controller.DeckZone.Any(m => Effects.Minion(m.Card)); }
        internal static bool NoNeutralInDeck(IPlayable card) { return !card.Controller.DeckZone.Any(p => p.Card.Class == CardClass.NEUTRAL); }
        internal static bool FiveArmor(IPlayable card) { return card.Controller.Hero.Armor >= 5; }
        internal static bool ThreeCorpses(IPlayable card) { return card.Game.EnableCorpses && CorpseRules.Available(card.Controller) >= 3; }
        internal static bool HoldsShadow(IPlayable card) { return card.Controller.HandZone.Any(p => p.Id != card.Id && Effects.School(p.Card, Effects.Shadow)); }
        internal static bool HoldsDragon(IPlayable card) { return card.Controller.HandZone.Any(p => p.Id != card.Id && Effects.Is(p.Card, Race.DRAGON)); }

        /// <summary>For a target prompt, where only the definition is known: some held copy meets the rule.</summary>
        internal static bool AnyHeld(Controller owner, Card definition, Func<IPlayable, bool> condition)
        {
            return owner.HandZone.Any(held => held.Card.Id == definition.Id && condition(held));
        }

        internal static void Install(Expansion owner)
        {
            foreach (string id in new[] { "RLK_116", "RLK_123", "RLK_529", "RLK_552", "RLK_815", "RLK_829", "RLK_834", "RLK_956" })
                owner.PoweredUp(id, UndeadDied);
            foreach (string id in new[] { "NX2_026", "NX2_035" }) owner.PoweredUp(id, ThreeSpellsHeld);
            foreach (string id in new[] { "RLK_208", "RLK_211" }) owner.PoweredUp(id, NoDeckMinions);
            foreach (string id in new[] { "RLK_915", "RLK_916" }) owner.PoweredUp(id, HoldsDragon);
            owner.PoweredUp("NX2_003", SpellLastTurn);
            owner.PoweredUp("NX2_007", ElementalLastTurn);
            owner.PoweredUp("NX2_004", OtherClassThisTurn);
            owner.PoweredUp("NX2_017", HasDiscarded);
            owner.PoweredUp("NX2_023", NoNeutralInDeck);
            owner.PoweredUp("NX2_027", FiveArmor);
            owner.PoweredUp("RLK_814", HoldsShadow);
            owner.PoweredUp("RLK_051", ThreeCorpses);
            foreach (var record in owner.Records)
            {
                var card = owner.Definition(record.Id);
                if (owner.OwnsDefinition(record.Id) && card[Effects.ManathirstThreshold] > 0) owner.PoweredUp(record.Id, Manathirst);
            }
        }
    }

    /// <summary>
    /// Numbers the client writes into card text. The "{0} left!" / "Ready!" builder counts down from the printed threshold (tag
    /// 2460) and reads the PROGRESS from TAG_SCRIPT_DATA_NUM_1; the "@" builder prints the same tag.
    /// </summary>
    internal static class Displays
    {
        private static readonly HashSet<string> Cards = new HashSet<string>(StringComparer.Ordinal);
        private static readonly MethodInfo Update = typeof(Card).GetMethod("UpdateHistoryDisplays", Expansion.Any);

        internal static int SpellsHeld(IPlayable card) { return Math.Min(3, Mechanics.SpellsWhileHeld(card)); }

        internal static int ShockDamage(IPlayable card)
        {
            int owner = card.Controller.Id;
            return 1 + card.Game.HistoryFacts.Query.AttacksFinished().Count(a => a.ControllerId == owner &&
                a.AttackerType == CardType.HERO && a.ReachedCombat);
        }

        private static void Show(string id, Func<IPlayable, int> value)
        {
            SabberStoneCore.Model.Cards.FromId(id).HistoryDisplay(GameTag.TAG_SCRIPT_DATA_NUM_1, value);
            Cards.Add(id);
        }

        internal static void Install(Expansion owner)
        {
            Show("NX2_026", SpellsHeld);
            Show("NX2_035", SpellsHeld);
            Show("RLK_825", ShockDamage);
            owner.Undo(() => Cards.Clear());
        }

        /// <summary>Entering the hand has no aura update of its own.</summary>
        internal static void Entered(IPlayable card)
        {
            if (Update != null && Cards.Contains(card.Card.Id)) Update.Invoke(card.Card, new object[] { card });
        }
    }

    /// <summary>Client effects named by the cards' own client CardDefs (read from the installed bundles), sent the way the client expects.</summary>
    internal static class Visuals
    {
        internal const string ScytheSpawnToDeck = LocalEffects.ScytheSpawnToDeck;
        internal const string FromGround = LocalEffects.FromGround;
        internal const string HorsemenEnd = LocalEffects.HorsemenEnd;
        internal const string LightningBolt = LocalEffects.LightningBolt;
        internal const string LichMissile = LocalEffects.LichMissile;
        internal const string LichImpact = LocalEffects.LichImpact;
        internal static readonly string[] LichTurnStart =
        {
            null,
            LocalEffects.DeathCounter7,
            LocalEffects.DeathCounter8,
            LocalEffects.DeathCounter9
        };
        internal const string LichThreeLeft = LocalEffects.LichThreeLeft;

        private static readonly PropertyInfo Current = typeof(PowerHistory).GetProperty("CurrentBlock", Expansion.Any);

        /// <summary>
        /// Deathrattles whose CardDef trigger effect 0 is a deck-spawn spell. The client runs it for the Deathrattle's own block and
        /// collects the DECK cards directly inside that block (SpawnToDeckSpell.AddPowerTargets); inside the generic shuffle
        /// sub-spell it finds none, the card's effect is lost and the cards fly with a card back.
        /// </summary>
        private static readonly HashSet<string> DeathrattleDeckSpawns = new HashSet<string>(StringComparer.Ordinal) { "NX2_034" };

        internal static void Install(Expansion owner)
        {
            var own = AccessTools.Method(typeof(PowerHistory), "InOwnDeckSpawnSpell");
            if (own != null && Current != null) Hooks.Patch(owner.Harmony, own, after: "OwnDeckSpawn", container: typeof(Visuals));
        }

        private static void OwnDeckSpawn(PowerHistory __instance, IPlayable __0, ref bool __result)
        {
            if (__result) return;
            var block = Current.GetValue(__instance, null) as PowerHistoryBlockStart;
            if (block == null || block.BlockType != BlockType.TRIGGER || block.EffectIndex.GetValueOrDefault() != 0 ||
                block.TriggerKeyword.GetValueOrDefault() != (int)GameTag.DEATHRATTLE) return;
            IPlayable source;
            __result = __0.Game.IdEntityDic.TryGetValue(block.Source, out source) && DeathrattleDeckSpawns.Contains(source.Card.Id);
        }

        /// <summary>The effect's own TRIGGER block: attribution, and a new client task list after the zone changes before it.</summary>
        internal static void Block(Game game, IEntity source, Action body)
        {
            if (!game.History || source == null) { body(); return; }
            game.PowerHistory.Add(PowerHistoryBuilder.BlockStart(BlockType.TRIGGER, source.Id, "", -1, 0, effectIndex: -1));
            try { body(); }
            finally { game.PowerHistory.Add(PowerHistoryBuilder.BlockEnd()); }
        }

        internal static void SubSpell(Game game, IEntity source, string prefab, IEnumerable<IEntity> targets, Action body)
        {
            if (!game.History || source == null || prefab == null) { if (body != null) body(); return; }
            var ids = targets.Where(target => target != null).Select(target => target.Id).ToList();
            game.PowerHistory.Add(new PowerHistorySubSpellStart { Source = source.Id, SpellPrefabGuid = prefab, Targets = new List<int>(ids) });
            if (ids.Count > 0)
                game.PowerHistory.Add(new PowerHistoryMetaData { Type = MetaDataType.TARGET, Data = 0, Info = new List<int>(ids) });
            try { if (body != null) body(); }
            finally { game.PowerHistory.Add(new PowerHistorySubSpellEnd()); }
        }

        /// <summary>Runs shuffles and gives the generic flight of their cards the effect's own prefab.</summary>
        /// <param name="source">NativeMatch lets a Start of Game card's own sub-spells through only when they name that card.</param>
        internal static void Shuffles(Game game, string prefab, IEntity source, Action body)
        {
            int from = game.History ? game.PowerHistory.Full.Count : 0;
            body();
            if (!game.History) return;
            for (int i = from; i < game.PowerHistory.Full.Count; i++)
            {
                var start = game.PowerHistory.Full[i] as PowerHistorySubSpellStart;
                if (start == null || start.SpellPrefabGuid != PowerHistory.GeneratedShufflePrefab) continue;
                start.SpellPrefabGuid = prefab;
                start.Source = source.Id;
            }
        }

        /// <summary>NativeMatch plays a Start of Game card's CardDef trigger effect only for the cards in its slot table.</summary>
        internal static void StartOfGameSlot(Expansion owner, string id, int reveal, int effect)
        {
            var match = AccessTools.TypeByName("NativeMatch");
            var field = match == null ? null : AccessTools.Field(match, "StartOfGameEffectSlots");
            var known = field == null ? null : field.GetValue(null) as IDictionary;
            if (known == null || known.Contains(id)) return;
            known.Add(id, Activator.CreateInstance(known.GetType().GetGenericArguments()[1], reveal, effect));
            owner.Undo(() => known.Remove(id));
        }

        /// <summary>Enchantments whose client text names an entity ("Copied Deathrattle from {0}", "Discarded {0}").</summary>
        internal static void EntityNames(Expansion owner)
        {
            var references = Field("EntityReferenceCards") as IDictionary;
            var grants = Field("ReferenceTagCards") as HashSet<string>;
            foreach (string id in new[] { "RLK_538e", "RLK_540e" })
            {
                if (references != null && !references.Contains(id))
                {
                    string key = id;
                    references.Add(key, 19);
                    owner.Undo(() => references.Remove(key));
                }
            }
            if (grants == null || !grants.Add("RLK_538e")) return;
            owner.Undo(() => grants.Remove("RLK_538e"));
            Hooks.Patch(owner.Harmony, AccessTools.Method(typeof(PayloadRules), "NamesPublicEntity"), after: "PublicDonor", container: typeof(Visuals));
        }

        private static object Field(string name)
        {
            var field = typeof(PayloadRules).GetField(name, Expansion.Any);
            return field == null ? null : field.GetValue(null);
        }

        private static void PublicDonor(Card __0, ref bool __result)
        {
            if (__0 != null && __0.Id == "RLK_538e") __result = true;
        }
    }
}
