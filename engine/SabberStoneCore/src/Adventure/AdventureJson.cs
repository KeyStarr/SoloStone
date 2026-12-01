// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;

namespace SabberStoneCore.Adventure
{
    // The adventure data files and the run save, read and written without DataContractJsonSerializer: inside the game's
    // Unity Mono its ReadObject needs System.ServiceModel.Internals, which the client does not ship, so the adventure
    // service never started in game (live 2026-11-24). Plain JSON: objects become Dictionary<string, object>, arrays
    // List<object>, numbers long (or double when fractional), plus string, bool and null. Errors are SerializationException.
    internal static class AdventureJson
    {
        internal const int MaxDepth = 32;

        internal static object Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            var parser = new Parser(text);
            object value = parser.Value(0);
            parser.End();
            return value;
        }

        internal static Dictionary<string, object> Object(object value) =>
            value as Dictionary<string, object> ?? throw new SerializationException("Expected a JSON object.");
        internal static List<object> Array(object value) =>
            value as List<object> ?? throw new SerializationException("Expected a JSON array.");
        internal static object Member(Dictionary<string, object> obj, string name) =>
            obj.TryGetValue(name, out object value) ? value : null;
        internal static long Long(object value) =>
            value is long number ? number : throw new SerializationException("Expected a JSON integer.");
        internal static int Int(object value)
        {
            long number = Long(value);
            if (number < int.MinValue || number > int.MaxValue) throw new SerializationException("JSON integer out of range.");
            return (int)number;
        }
        internal static bool Bool(object value) =>
            value is bool flag ? flag : throw new SerializationException("Expected a JSON boolean.");
        internal static string String(object value) =>
            value == null ? null : value as string ?? throw new SerializationException("Expected a JSON string.");
        // Optional members: a missing or null member reads as the type's default, as the data contract reader did.
        internal static int IntOr(Dictionary<string, object> obj, string name, int fallback = 0) =>
            Member(obj, name) is object value ? Int(value) : fallback;
        internal static bool BoolOr(Dictionary<string, object> obj, string name, bool fallback = false) =>
            Member(obj, name) is object value ? Bool(value) : fallback;
        internal static List<object> ArrayOr(Dictionary<string, object> obj, string name) =>
            Member(obj, name) is object value ? Array(value) : new List<object>();

        internal static string Quote(string value)
        {
            if (value == null) return "null";
            var text = new StringBuilder(value.Length + 2).Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (c < 0x20) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else text.Append(c);
                        break;
                }
            }
            return text.Append('"').ToString();
        }
        internal static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
        internal static string Bool(bool value) => value ? "true" : "false";
        internal static string ArrayOf(IEnumerable<string> items) => "[" + string.Join(",", items) + "]";
        internal static string ObjectOf(params (string Name, string Json)[] members) =>
            "{" + string.Join(",", members.Select(m => Quote(m.Name) + ":" + m.Json)) + "}";

        private sealed class Parser
        {
            private readonly string text;
            private int at;
            internal Parser(string text) { this.text = text; }

            private void Space() { while (at < text.Length && char.IsWhiteSpace(text[at])) at++; }
            private char Peek() { Space(); return at < text.Length ? text[at] : '\0'; }
            private void Expect(char c)
            {
                if (Peek() != c) throw new SerializationException("Expected '" + c + "' at " + at + ".");
                at++;
            }
            private bool Word(string word)
            {
                if (string.CompareOrdinal(text, at, word, 0, word.Length) != 0) return false;
                at += word.Length; return true;
            }

            internal object Value(int depth)
            {
                if (depth > MaxDepth) throw new SerializationException("JSON nesting limit.");
                char c = Peek();
                if (c == '{')
                {
                    at++;
                    var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                    if (Peek() == '}') { at++; return obj; }
                    while (true)
                    {
                        if (Peek() != '"') throw new SerializationException("Expected a member name at " + at + ".");
                        string name = Str();
                        Expect(':');
                        obj[name] = Value(depth + 1);
                        if (Peek() == ',') { at++; continue; }
                        Expect('}'); return obj;
                    }
                }
                if (c == '[')
                {
                    at++;
                    var list = new List<object>();
                    if (Peek() == ']') { at++; return list; }
                    while (true)
                    {
                        list.Add(Value(depth + 1));
                        if (Peek() == ',') { at++; continue; }
                        Expect(']'); return list;
                    }
                }
                if (c == '"') return Str();
                if (Word("true")) return true;
                if (Word("false")) return false;
                if (Word("null")) return null;
                return Num();
            }

            private string Str()
            {
                Expect('"');
                var value = new StringBuilder();
                while (true)
                {
                    if (at >= text.Length) throw new SerializationException("Unterminated JSON string.");
                    char c = text[at++];
                    if (c == '"') return value.ToString();
                    if (c != '\\') { value.Append(c); continue; }
                    if (at >= text.Length) throw new SerializationException("Unterminated JSON escape.");
                    char e = text[at++];
                    switch (e)
                    {
                        case '"': case '\\': case '/': value.Append(e); break;
                        case 'b': value.Append('\b'); break;
                        case 'f': value.Append('\f'); break;
                        case 'n': value.Append('\n'); break;
                        case 'r': value.Append('\r'); break;
                        case 't': value.Append('\t'); break;
                        case 'u':
                            if (at + 4 > text.Length || !int.TryParse(text.Substring(at, 4), NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture, out int code)) throw new SerializationException("Invalid JSON unicode escape.");
                            value.Append((char)code); at += 4; break;
                        default: throw new SerializationException("Invalid JSON escape.");
                    }
                }
            }

            private object Num()
            {
                int start = at;
                if (at < text.Length && text[at] == '-') at++;
                while (at < text.Length && (char.IsDigit(text[at]) || text[at] == '.' || text[at] == 'e' || text[at] == 'E'
                    || (text[at] == '+' || text[at] == '-') && (text[at - 1] == 'e' || text[at - 1] == 'E'))) at++;
                string token = text.Substring(start, at - start);
                if (token.Length == 0) throw new SerializationException("Unexpected JSON character at " + start + ".");
                if (long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)) return number;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double real)) return real;
                throw new SerializationException("Invalid JSON number '" + token + "'.");
            }

            internal void End()
            {
                Space();
                if (at != text.Length) throw new SerializationException("Trailing JSON data at " + at + ".");
            }
        }
    }
}
