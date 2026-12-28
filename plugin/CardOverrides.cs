using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineCard = SabberStoneCore.Model.Card;

// The player's own card edits (the card editor): cost, attack, health and the numbers in a card's description.
//
// Every match copies a card's printed values into its entities when it builds them, so one edit on the shared definition
// ([Card.ApplyUserOverride]) reaches the player's decks, the NPC's decks, Arena drafts, shop recipes and the random pools
// alike. A selected script can also read a named rule number through Card.EffectValue; those slots are stored here too
// (LocalCardEffect), while the description's own digits remain display-only.
//
// This file is client-free (the engine and the .NET base library only) so the public suites can compile it: the client
// side of the feature (the EntityDef numbers in the Collection) is hooked in through ClientChanged, which the plugin sets.
internal static class CardOverrides
{
    private static readonly List<LocalCardOverride> rows = new List<LocalCardOverride>();
    private static readonly Dictionary<string, LocalCardOverride> byId = new Dictionary<string, LocalCardOverride>(StringComparer.Ordinal);

    /// <summary>Called (string cardId) once a card's edit reached the engine, so the client's own numbers can follow.</summary>
    internal static Action<string> ClientChanged;

    /// <summary>The edits of the loaded save, in insertion order. Do not mutate: use Set, SetEffect and Reset.</summary>
    internal static IReadOnlyList<LocalCardOverride> Rows => rows;

    internal static bool Any => rows.Count != 0;

    /// <summary>Replaces every edit with the save's (an empty or null list clears them) and applies them to the engine.</summary>
    internal static void Load(IEnumerable<LocalCardOverride> saved)
    {
        // The client side is reset for every card the previous save edited, then written again below: a card dropped from
        // the save must not keep showing the old numbers.
        ResetAll();
        foreach (var row in saved ?? Enumerable.Empty<LocalCardOverride>())
        {
            var clean = Clean(row);
            if (clean == null) continue;
            // A hand-edited save can name the same card twice: the last row wins and the file stays one row per card.
            if (byId.TryGetValue(clean.Id, out var duplicate)) rows.Remove(duplicate);
            byId[clean.Id] = clean;
            rows.Add(clean);
        }
        ApplyAll();
        foreach (var row in rows) ClientChanged?.Invoke(row.Id);
    }

    /// <summary>The edits as the profile stores them: fresh copies, so a later edit cannot mutate a saved value.</summary>
    internal static List<LocalCardOverride> Snapshot() => rows.Select(Copy).ToList();

    internal static bool TryGet(string cardId, out LocalCardOverride row)
    {
        row = null;
        return cardId != null && byId.TryGetValue(cardId, out row) && row != null;
    }

    /// <summary>The rule number a script reads for a slot, or its shipped value when the player has not edited it.</summary>
    internal static int Effect(string cardId, string key, int shipped)
    {
        var card = Card(cardId);
        return card == null || string.IsNullOrEmpty(key) ? shipped : card.EffectValue(key, shipped);
    }

    /// <summary>
    /// Sets one rule number a card script exposes through Card.EffectValue(key, ...). Passing its shipped value removes the
    /// override, so a save only keeps real differences. The script decides which values it offers; the editor knows the catalog.
    /// </summary>
    internal static bool SetEffect(string cardId, string key, int value, int shipped)
    {
        var card = Card(cardId);
        if (card == null || string.IsNullOrEmpty(key)) return false;
        value = Math.Max(0, Math.Min(999, value));
        if (value == shipped) return ClearEffect(cardId, key);
        var row = byId.TryGetValue(cardId, out var found) ? found : null;
        if (row == null)
        {
            row = new LocalCardOverride { Id = cardId };
            byId[cardId] = row;
            rows.Add(row);
        }
        if (row.Effects == null) row.Effects = new List<LocalCardEffect>();
        var entry = row.Effects.Find(item => item != null && item.Key == key);
        if (entry == null) row.Effects.Add(new LocalCardEffect { Key = key, Value = value });
        else entry.Value = value;
        card.ApplyEffectOverride(key, value);
        var slot = CardEffectCatalog.SlotFor(cardId, key);
        if (slot?.TargetCardId != null)
            Card(slot.TargetCardId)?.ApplyEffectOverride(slot.EngineKey ?? key, value);
        ClientChanged?.Invoke(cardId);
        return true;
    }

    internal static bool ClearEffect(string cardId, string key)
    {
        if (string.IsNullOrEmpty(cardId) || string.IsNullOrEmpty(key)) return false;
        var row = byId.TryGetValue(cardId, out var found) ? found : null;
        if (row != null) row.Effects?.RemoveAll(item => item == null || item.Key == key);
        Card(cardId)?.ClearEffectOverride(key);
        var slot = CardEffectCatalog.SlotFor(cardId, key);
        if (slot?.TargetCardId != null)
            Card(slot.TargetCardId)?.ClearEffectOverride(slot.EngineKey ?? key);
        if (row != null && IsEmpty(row)) Remove(cardId);
        ClientChanged?.Invoke(cardId);
        return true;
    }

    internal static bool HasAnyEdit(string cardId) =>
        cardId != null && byId.TryGetValue(cardId, out var row) && !IsEmpty(row);

    /// <summary>Applies every edit to the card definitions. Idempotent; safe to call before each match.</summary>
    internal static void ApplyAll()
    {
        foreach (var row in rows) Apply(row);
    }

    /// <summary>
    /// Sets a card's numbers. A null member keeps what the row already had (so the editor can change one value at a time);
    /// passing all three null on a card with no effect edit deletes the row. Returns false when the card is unknown here.
    /// </summary>
    internal static bool Set(string cardId, int? cost, int? attack, int? health)
    {
        var card = Card(cardId);
        if (card == null) return false;
        bool stats = card.Type == CardType.MINION || card.Type == CardType.WEAPON || card.Type == CardType.LOCATION;
        var row = byId.TryGetValue(cardId, out var found) ? found : null;
        if (row == null)
        {
            if (cost == null && attack == null && health == null) return true;
            row = new LocalCardOverride { Id = cardId };
            byId[cardId] = row;
            rows.Add(row);
        }
        // A value set back to the shipped one is not an edit: the row drops it (and disappears with its last member), so a
        // save only ever holds real differences.
        if (cost.HasValue) row.Cost = cost.Value == card.PrintedCost ? (int?)null : CardEditorModel.Cost(cost.Value);
        if (stats && attack.HasValue) row.Attack = attack.Value == card.PrintedAttack ? (int?)null : CardEditorModel.Attack(attack.Value);
        if (stats && health.HasValue) row.Health = health.Value == card.PrintedHealth ? (int?)null : CardEditorModel.Health(health.Value);
        card.ClearUserOverride();
        if (IsEmpty(row)) Remove(cardId);
        else card.ApplyUserOverride(row.Cost, row.Attack, row.Health);
        ClientChanged?.Invoke(cardId);
        return true;
    }

    /// <summary>Restores one card's shipped values and effect numbers, in the engine and on the client.</summary>
    internal static void Reset(string cardId)
    {
        // A slot can edit a second card's definition (JAIL_386's Gear token, a buff's enchantment card): drop those
        // target edits before the row that describes them is gone.
        if (cardId != null && byId.TryGetValue(cardId, out var row) && row.Effects != null)
            foreach (var effect in row.Effects)
            {
                if (effect == null || string.IsNullOrEmpty(effect.Key)) continue;
                var slot = CardEffectCatalog.SlotFor(cardId, effect.Key);
                if (slot?.TargetCardId != null)
                    Card(slot.TargetCardId)?.ClearEffectOverride(slot.EngineKey ?? effect.Key);
            }
        Remove(cardId);
        var card = Card(cardId);
        card?.ClearUserOverride();
        card?.ClearEffectOverrides();
        ClientChanged?.Invoke(cardId);
    }

    /// <summary>Restores every card, in the engine and on the client.</summary>
    internal static void ResetAll()
    {
        var touched = rows.Select(row => row.Id).ToList();
        rows.Clear();
        byId.Clear();
        foreach (var card in Cards.All)
        {
            if (card == null) continue;
            if (card.HasUserOverride) card.ClearUserOverride();
            if (card.HasEffectOverride) card.ClearEffectOverrides();
        }
        foreach (string id in touched) ClientChanged?.Invoke(id);
    }

    /// <summary>The values a match plays with: the edit where it exists, the shipped value otherwise.</summary>
    internal static void Effective(string cardId, out int cost, out int attack, out int health, out bool edited)
    {
        var card = Card(cardId);
        edited = card != null && card.HasUserOverride;
        if (card == null) { cost = attack = health = 0; return; }
        cost = card.Cost;
        attack = card.ATK;
        health = card.Type == CardType.WEAPON
            ? (card.Tags.TryGetValue(GameTag.DURABILITY, out int durability) ? durability : 0)
            : card.Health;
    }

    private static void Apply(LocalCardOverride row)
    {
        var card = Card(row.Id);
        if (card == null) return;
        card.ApplyUserOverride(row.Cost, row.Attack, row.Health);
        card.ClearEffectOverrides();
        if (row.Effects != null)
            foreach (var effect in row.Effects)
                if (effect != null && !string.IsNullOrEmpty(effect.Key))
                {
                    card.ApplyEffectOverride(effect.Key, effect.Value);
                    var slot = CardEffectCatalog.SlotFor(row.Id, effect.Key);
                    if (slot?.TargetCardId != null)
                        Card(slot.TargetCardId)?.ApplyEffectOverride(slot.EngineKey ?? effect.Key, effect.Value);
                }
    }

    private static void Remove(string cardId)
    {
        if (cardId == null) return;
        if (byId.TryGetValue(cardId, out var row))
        {
            byId.Remove(cardId);
            rows.Remove(row);
        }
    }

    private static EngineCard Card(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return null;
        try { return Cards.FromId(cardId); }
        catch (KeyNotFoundException) { return null; }
    }

    // A saved row that names a card this build does not have is dropped: a card file that changed between versions must
    // never stop a save from loading. Numbers are clamped here too, so an edited save cannot reach a match unvalidated.
    private static LocalCardOverride Clean(LocalCardOverride row)
    {
        if (row == null || string.IsNullOrEmpty(row.Id)) return null;
        var card = Card(row.Id);
        if (card == null) return null;
        bool stats = card.Type == CardType.MINION || card.Type == CardType.WEAPON || card.Type == CardType.LOCATION;
        var clean = new LocalCardOverride { Id = row.Id };
        if (row.Cost.HasValue) clean.Cost = CardEditorModel.Cost(row.Cost.Value);
        if (stats && row.Attack.HasValue) clean.Attack = CardEditorModel.Attack(row.Attack.Value);
        if (stats && row.Health.HasValue) clean.Health = CardEditorModel.Health(row.Health.Value);
        if (row.Effects != null)
            foreach (var effect in row.Effects)
            {
                if (effect == null || string.IsNullOrWhiteSpace(effect.Key) || effect.Key.Length > 64) continue;
                int value = Math.Max(0, Math.Min(999, effect.Value));
                var existing = clean.Effects.Find(item => item.Key == effect.Key);
                if (existing == null) clean.Effects.Add(new LocalCardEffect { Key = effect.Key, Value = value });
                else existing.Value = value;
            }
        if (IsEmpty(clean)) return null;
        return clean;
    }

    private static LocalCardOverride Copy(LocalCardOverride row) => new LocalCardOverride {
        Id = row.Id, Cost = row.Cost, Attack = row.Attack, Health = row.Health,
        Effects = row.Effects == null ? new List<LocalCardEffect>()
            : row.Effects.Select(item => new LocalCardEffect { Key = item.Key, Value = item.Value }).ToList()
    };

    private static bool IsEmpty(LocalCardOverride row) => row.Cost == null && row.Attack == null && row.Health == null
        && (row.Effects == null || row.Effects.Count == 0);

}

// One line of the save's card edits. Nullable members are omitted from the XML (the *Specified pattern), so a save with no
// edits stays byte-identical and an older build reads it without noticing the element.
public sealed class LocalCardOverride
{
    public string Id;
    public int? Cost;
    public bool CostSpecified => Cost.HasValue;
    public int? Attack;
    public bool AttackSpecified => Attack.HasValue;
    public int? Health;
    public bool HealthSpecified => Health.HasValue;
    // Rule numbers an explicitly parameterized card script reads (for example damage:2). Optional, like a stat edit.
    public List<LocalCardEffect> Effects = new List<LocalCardEffect>();
    public bool ShouldSerializeEffects() => Effects != null && Effects.Count != 0;
}

public sealed class LocalCardEffect
{
    public string Key;
    public int Value;
}
