using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Model;

namespace SoloStone.MarchLichKing
{
    internal static class CollectionBridge
    {
        internal static void Install(Expansion expansion)
        {
            var plugin = Assembly.Load("SoloStone.Plugin");
            var ready = expansion.Collectibles.Select(r => expansion.Definition(r.Id)).Where(c => c.Implemented).ToArray();
            var decks = plugin.GetType("LocalDecks", true);
            var profile = plugin.GetType("LocalProfile", true);
            var crafting = plugin.GetType("LocalCrafting", true);
            var native = plugin.GetType("NativeUIProjection", true);

            ExtendList(expansion, decks, "knownDeckbuildingCards", ready);
            ExtendList(expansion, decks, "legalDeckbuildingCards", ready);
            ExtendList(expansion, decks, "customCards", ready);
            foreach (string name in new[] { "customCardIds", "legalCardIds", "storedCardIds" })
                ExtendSet(expansion, Field(decks, name, false), ready);
            ExtendSet(expansion, Field(profile, "collectionCardIds", true), ready);

            var oldLedger = (Lazy<Card[]>)Field(profile, "ledgerCards", false).GetValue(null);
            var ledger = Join(oldLedger.Value, ready);
            Replace(expansion, Field(profile, "ledgerCards", false), new Lazy<Card[]>(() => ledger));
            Replace(expansion, Field(profile, "ledgerCardIndex", false), new Lazy<Dictionary<string, Card>>(
                () => ledger.ToDictionary(c => c.Id, StringComparer.Ordinal)));

            var definitions = Field(crafting, "Definitions", false);
            var previous = (IReadOnlyDictionary<string, Card>)definitions.GetValue(null);
            var index = previous.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            foreach (var card in ready) index[card.Id] = card;
            Replace(expansion, definitions, index);
            ExtendSet(expansion, Field(crafting, "CraftableIds", false), ready);

            var craftability = crafting.GetMethod("GetIneligibility", Expansion.Any);
            var after = (Lazy<string[]>)Field(crafting, "craftableCardIds", false).GetValue(null);
            Replace(expansion, Field(crafting, "craftableCardIds", false), new Lazy<string[]>(() =>
                after.Value.Concat(ready.Select(c => c.Id).Where(id =>
                    Convert.ToInt32(craftability.Invoke(null, new object[] { id })) == 0))
                .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray()));

            // SoloStone can cache its preview definitions before this plugin loads.
            var previewCards = Field(native, "PreviewCards", false);
            var previews = new Dictionary<string, Card>((Dictionary<string, Card>)previewCards.GetValue(null), StringComparer.Ordinal);
            foreach (var card in ready) previews[card.Id] = card;
            Replace(expansion, previewCards, previews);
            ExtendSet(expansion, Field(native, "Supported", false), ready);
        }

        private static FieldInfo Field(Type type, string name, bool optional)
        {
            var field = type.GetField(name, Expansion.Any);
            if (field == null && !optional) throw new MissingFieldException(type.FullName, name);
            return field;
        }

        private static Card[] Join(IEnumerable<Card> existing, IEnumerable<Card> added)
        {
            return existing.Concat(added).GroupBy(c => c.Id, StringComparer.Ordinal)
                .Select(g => g.First()).OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();
        }

        private static void ExtendList(Expansion expansion, Type owner, string name, Card[] cards)
        {
            var field = Field(owner, name, false);
            var old = (Lazy<IReadOnlyList<Card>>)field.GetValue(null);
            var current = Array.AsReadOnly(Join(old.Value, cards));
            Replace(expansion, field, new Lazy<IReadOnlyList<Card>>(() => current));
        }

        private static void ExtendSet(Expansion expansion, FieldInfo field, Card[] cards)
        {
            if (field == null) return;
            var old = field.GetValue(null);
            var lazy = old as Lazy<HashSet<string>>;
            var ids = lazy == null ? (HashSet<string>)old : lazy.Value;
            var current = new HashSet<string>(ids.Concat(cards.Select(c => c.Id)), StringComparer.Ordinal);
            Replace(expansion, field, lazy == null ? (object)current : new Lazy<HashSet<string>>(() => current));
        }

        private static void Replace(Expansion expansion, FieldInfo field, object value)
        {
            var old = field.GetValue(null);
            field.SetValue(null, value);
            expansion.Undo(() =>
            {
                if (ReferenceEquals(field.GetValue(null), value)) field.SetValue(null, old);
            });
        }
    }
}
