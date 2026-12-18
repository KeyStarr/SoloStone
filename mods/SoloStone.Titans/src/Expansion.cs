using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;

namespace SoloStone.Titans
{
    public sealed class Expansion : IDisposable
    {
        internal const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal static readonly GameTag Titan = (GameTag)2772;
        internal static readonly GameTag Forge = (GameTag)2785;
        internal static readonly GameTag ForgesInto = (GameTag)3074;
        private readonly Dictionary<string, Card> originals = new Dictionary<string, Card>(StringComparer.Ordinal);
        private readonly Dictionary<string, Card> current = new Dictionary<string, Card>(StringComparer.Ordinal);
        private readonly List<Action> cleanup = new List<Action>();
        private readonly Harmony harmony = new Harmony(Plugin.Id);
        private IDictionary<string, Card> cards;

        public IEnumerable<Card> CollectibleCards { get { return current.Values.Where(card => card.Collectible && card.Implemented); } }
        public int PlayableCount { get { return CollectibleCards.Count(); } }

        public void Enable()
        {
            if (cards != null) return;
            object data = typeof(Cards).GetField("Data", Any).GetValue(null);
            cards = (IDictionary<string, Card>)data.GetType().GetProperty("Cards", Any).GetValue(data, null);
            try
            {
                ImportDefinitions();
                CardEffects.Install(this);
                Conditions.Install(this);
                Displays.Install(this);
                ExpansionActions.Install(harmony);
                InvalidateAssetIndex();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void ImportDefinitions()
        {
            var ctor = typeof(Card).GetConstructor(Any, null, new[]
            {
                typeof(string), typeof(int), typeof(Tag[]), typeof(Dictionary<PlayReq, int>),
                typeof(string[]), typeof(Tag[]), typeof(bool)
            }, null);
            var excluded = typeof(Card).GetProperty("ExcludeFromLegacyRandomPools", Any);
            using (var reader = new StreamReader(typeof(Expansion).Assembly.GetManifestResourceStream("SoloStone.Titans.client-cards.tsv")))
            {
                reader.ReadLine();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var cells = line.Split('\t');
                    string id = cells[0];
                    if (cards.ContainsKey(id)) continue;
                    var tags = new List<Tag> { new Tag(GameTag.CARDNAME, cells[2]) };
                    foreach (string raw in cells[3].Split(','))
                    {
                        var parts = raw.Split('=');
                        tags.Add(new Tag((GameTag)Parse(parts[0]), Parse(parts[1])));
                    }
                    var card = (Card)ctor.Invoke(new object[] { id, Parse(cells[1]), tags.ToArray(),
                        new Dictionary<PlayReq, int>(), new string[0], new Tag[0], true });
                    excluded.SetValue(card, true, null);
                    cards.Add(id, card);
                    current.Add(id, card);
                    originals.Add(id, null);
                    // A token whose entire effect is a printed keyword needs no custom power.
                    if (!card.Collectible && cells[4] == "keyword-only") card.Implemented = true;
                }
            }
        }

        private static int Parse(string value) { return int.Parse(value, CultureInfo.InvariantCulture); }

        internal Card Script(string id, Power power, params PlayReq[] requirements)
        {
            Card card;
            if (!current.TryGetValue(id, out card))
            {
                var original = cards[id];
                card = original.Clone();
                originals.Add(id, original);
                current.Add(id, card);
                cards[id] = card;
            }
            if (requirements.Length != 0) SetRequirements(card, requirements);
            card.Power = power;
            card.Implemented = true;
            return card;
        }

        internal void OnDispose(Action undo) { cleanup.Add(undo); }

        /// <summary>Yellow hand highlight through SoloStone's own registry.</summary>
        internal void PoweredUp(string id, Func<SabberStoneCore.Model.Entities.IPlayable, bool> condition)
        {
            var conditions = (System.Collections.IDictionary)typeof(SabberStoneCore.Model.PoweredUp).GetField("Conditions", Any).GetValue(null);
            if (conditions.Contains(id)) return;
            cards[id].PoweredUpWhen(condition);
            cleanup.Add(() => conditions.Remove(id));
        }

        /// <summary>The card asks for a target only while its condition holds.</summary>
        internal static void TargetWhile(Card card, Func<SabberStoneCore.Model.Entities.IPlayable, bool> condition)
        {
            AvailabilityPredicate available = (owner, definition) =>
                owner.HandZone.Any(held => held.Card.Id == definition.Id && condition(held));
            typeof(Card).GetProperty("TargetingAvailabilityPredicate", Any).SetValue(card, available, null);
            Func<SabberStoneCore.Model.Entities.IPlayable, SabberStoneCore.Model.Entities.ICharacter, bool> legal =
                (source, target) => condition(source);
            typeof(Card).GetProperty("SourceTargetingPredicate", Any).SetValue(card, legal, null);
        }

        internal void Keyword(string id)
        {
            Script(id, new Power());
        }

        private static void SetRequirements(Card card, PlayReq[] requirements)
        {
            typeof(Card).GetMethod("SetPlayRequirements", Any).Invoke(card,
                new object[] { requirements.ToDictionary(requirement => requirement, requirement => 0) });
        }

        internal static Card WithRequirements(Card original, params PlayReq[] requirements)
        {
            var variant = original.Clone();
            SetRequirements(variant, requirements);
            return variant;
        }

        internal static void Entourage(Card card, string[] related)
        {
            typeof(Card).GetProperty("Entourage", Any).SetValue(card, related, null);
        }

        internal static void Targeting(Card card, TargetingPredicate predicate)
        {
            typeof(Card).GetMethod("AddTargetingPredicate", Any).Invoke(card, new object[] { predicate });
        }

        internal void DeclareAura(string id, int turns)
        {
            var aura = Script(id, new Power());
            SabberStoneCore.Actions.AuraSpellRules.Declare(aura, turns);
            var list = (System.Collections.IDictionary)typeof(SabberStoneCore.Actions.AuraSpellRules)
                .GetField("Definitions", Any).GetValue(null);
            cleanup.Add(() => list.Remove(aura.AssetId));
        }

        private static void InvalidateAssetIndex()
        {
            typeof(Cards).GetField("_assetIndex", Any).SetValue(null, null);
        }

        public void Dispose()
        {
            harmony.UnpatchSelf();
            foreach (var undo in cleanup) undo();
            cleanup.Clear();
            if (cards == null) return;
            foreach (var pair in originals)
            {
                Card present;
                if (!cards.TryGetValue(pair.Key, out present) || !ReferenceEquals(present, current[pair.Key])) continue;
                if (pair.Value == null) cards.Remove(pair.Key);
                else cards[pair.Key] = pair.Value;
            }
            InvalidateAssetIndex();
            originals.Clear();
            current.Clear();
            cards = null;
        }
    }
}
