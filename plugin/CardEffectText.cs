using System;
using System.Collections.Generic;
using System.Globalization;

// The card description is generated from the localized shipped text and the player's actual effect values. There is no
// separate editable description: a Damage edit of 2 -> 3 replaces the matching number in every language's template.
// Which number belongs to a slot is explicit in CardEffectCatalog: slots with the same shipped value carry a text rank;
// one slot can own every equal value (e.g. two separate damage clauses).
internal static class CardEffectText
{
    // Locales that write JAIL_386's shipped count of five as a word; deDE and jaJP write the digit 5.
    private static readonly Dictionary<string, string> Five = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
        ["enUS"] = "five", ["esES"] = "cinco", ["esMX"] = "cinco", ["frFR"] = "cinq",
        ["itIT"] = "cinque", ["koKR"] = "다섯", ["plPL"] = "pięć", ["ptBR"] = "cinco",
        ["ruRU"] = "пять", ["thTH"] = "ห้า", ["zhCN"] = "五", ["zhTW"] = "五"
    };

    internal static string Apply(string nativeCardId, string locale, string text)
    {
        if (string.IsNullOrEmpty(nativeCardId) || string.IsNullOrEmpty(text)) return text;
        string engineId = nativeCardId;
        var slots = CardEffectCatalog.For(engineId);
        if (slots.Length == 0) return text;

        var numbers = CardEditorModel.Numbers(text);
        if (numbers.Count == 0) return text;
        var replacements = new Dictionary<int, int>();
        var spelled = new List<CardEffectCatalog.Slot>();
        foreach (var slot in slots)
        {
            int edited = CardOverrides.Effect(engineId, slot.Key, slot.Shipped);
            if (edited == slot.Shipped) continue;
            if (slot.SpelledText) { spelled.Add(slot); continue; }
            if (slot.AllTextMatches)
            {
                for (int i = 0; i < numbers.Count; i++)
                    if (numbers[i].Value == slot.Shipped) replacements[i] = edited;
                continue;
            }
            int rank = slot.TextRank;
            // In French and Russian the Armor clause of EDR_471 comes after the Attack clause; its 1 is the second one.
            if (engineId == "EDR_471" && slot.Key == "armor:1" && (locale == "frFR" || locale == "ruRU")) rank = 1;
            int seen = 0, chosen = -1;
            for (int i = 0; i < numbers.Count; i++)
            {
                if (numbers[i].Value != slot.Shipped) continue;
                if (seen++ == rank) { chosen = i; break; }
            }
            if (chosen >= 0) replacements[chosen] = edited;
        }
        if (replacements.Count != 0)
        {
            var indexes = new List<int>(replacements.Keys);
            indexes.Sort();
            for (int i = indexes.Count - 1; i >= 0; i--)
            {
                int index = indexes[i];
                text = CardEditorModel.Replace(text, index, replacements[index]);
            }
        }
        foreach (var slot in spelled)
            text = ReplaceSpelled(text, locale, slot.Shipped, CardOverrides.Effect(engineId, slot.Key, slot.Shipped), numbers);
        return text;
    }

    private static string ReplaceSpelled(string text, string locale, int shipped, int value, List<CardEditorModel.TextNumber> original)
    {
        string key = string.IsNullOrEmpty(locale) ? "enUS" : locale;
        if (shipped == 5 && Five.TryGetValue(key, out string word))
        {
            int at = text.IndexOf(word, StringComparison.Ordinal);
            if (at < 0) return text;
            return text.Substring(0, at) + value.ToString(CultureInfo.InvariantCulture) + text.Substring(at + word.Length);
        }
        // deDE and jaJP already use an Arabic digit for this count; replace the token with that shipped value.
        for (int i = 0; i < original.Count; i++)
            if (original[i].Value == shipped) return CardEditorModel.Replace(text, i, value);
        return text;
    }
}
