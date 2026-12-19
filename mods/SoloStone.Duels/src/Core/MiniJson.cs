using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// Dependency-free JSON for the plugin's own files (the client's Newtonsoft build cannot load outside Unity).
    /// Parse gives Dictionary&lt;string,object&gt; / List&lt;object&gt; / string / long / double / bool / null.
    /// ToObject/FromObject map plain classes with public fields (string, numbers, bool, List&lt;T&gt;, nested classes).
    /// </summary>
    public static class MiniJson
    {
        // ---- parse ---------------------------------------------------------------------------------------------------

        public static object Parse(string text)
        {
            int i = 0;
            object v = Value(text, ref i);
            Ws(text, ref i);
            if (i != text.Length) throw new FormatException("JSON: trailing data at " + i);
            return v;
        }

        private static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        private static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON: unexpected end");
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>(StringComparer.Ordinal);
                i++; Ws(s, ref i);
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i);
                    string key = Str(s, ref i);
                    Ws(s, ref i);
                    if (s[i] != ':') throw new FormatException("JSON: ':' expected at " + i);
                    i++;
                    d[key] = Value(s, ref i);
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw new FormatException("JSON: ',' or '}' expected at " + i);
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                i++; Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i));
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return l; }
                    throw new FormatException("JSON: ',' or ']' expected at " + i);
                }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Substring(i).StartsWith("true")) { i += 4; return true; }
            if (s.Substring(i, Math.Min(5, s.Length - i)) == "false") { i += 5; return false; }
            if (s.Substring(i, Math.Min(4, s.Length - i)) == "null") { i += 4; return null; }
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            string num = s.Substring(start, i - start);
            if (num.Length == 0) throw new FormatException("JSON: unexpected '" + c + "' at " + start);
            long l2;
            if (num.IndexOfAny(new[] { '.', 'e', 'E' }) < 0 && long.TryParse(num, NumberStyles.Integer, CultureInfo.InvariantCulture, out l2)) return l2;
            return double.Parse(num, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private static string Str(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("JSON: string expected at " + i);
            i++;
            var sb = new StringBuilder();
            while (true)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
        }

        // ---- write ---------------------------------------------------------------------------------------------------

        public static string Write(object value, bool indent)
        {
            var sb = new StringBuilder();
            Write(sb, value, indent ? 0 : -1);
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, object v, int depth)
        {
            if (v == null) { sb.Append("null"); return; }
            var str = v as string;
            if (str != null) { Quote(sb, str); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is int || v is long || v is short || v is byte) { sb.Append(System.Convert.ToInt64(v).ToString(CultureInfo.InvariantCulture)); return; }
            if (v is double || v is float) { sb.Append(System.Convert.ToDouble(v).ToString("R", CultureInfo.InvariantCulture)); return; }
            var dict = v as IDictionary<string, object>;
            if (dict != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (var kv in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    if (depth >= 0) NewLine(sb, depth + 1);
                    Quote(sb, kv.Key);
                    sb.Append(depth >= 0 ? ": " : ":");
                    Write(sb, kv.Value, depth < 0 ? -1 : depth + 1);
                }
                if (!first) NewLine(sb, depth);
                sb.Append('}');
                return;
            }
            var list = v as IList;
            if (list != null)
            {
                sb.Append('[');
                for (int k = 0; k < list.Count; k++)
                {
                    if (k > 0) sb.Append(depth >= 0 ? ", " : ",");
                    Write(sb, list[k], depth < 0 ? -1 : depth + 1);
                }
                sb.Append(']');
                return;
            }
            Write(sb, ToTree(v), depth);
        }

        private static void NewLine(StringBuilder sb, int depth)
        {
            if (depth < 0) return;
            sb.Append('\n');
            sb.Append(' ', depth * 2);
        }

        private static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ---- object mapping ------------------------------------------------------------------------------------------

        public static object ToTree(object o)
        {
            if (o == null || o is string || o is bool || o is int || o is long || o is double) return o;
            var list = o as IList;
            if (list != null)
            {
                var l = new List<object>();
                foreach (var item in list) l.Add(ToTree(item));
                return l;
            }
            var d = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                d[f.Name] = ToTree(f.GetValue(o));
            return d;
        }

        public static T ToObject<T>(object tree) where T : new() { return (T)Convert(tree, typeof(T)); }

        private static object Convert(object tree, Type type)
        {
            if (tree == null) return type.IsValueType ? Activator.CreateInstance(type) : null;
            if (type == typeof(string)) return tree as string ?? System.Convert.ToString(tree, CultureInfo.InvariantCulture);
            if (type == typeof(int)) return System.Convert.ToInt32(tree, CultureInfo.InvariantCulture);
            if (type == typeof(long)) return System.Convert.ToInt64(tree, CultureInfo.InvariantCulture);
            if (type == typeof(double)) return System.Convert.ToDouble(tree, CultureInfo.InvariantCulture);
            if (type == typeof(bool)) return (bool)tree;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            {
                var list = (IList)Activator.CreateInstance(type);
                var element = type.GetGenericArguments()[0];
                var source = tree as List<object>;
                if (source == null) throw new FormatException("JSON: array expected for " + type.Name);
                foreach (var item in source) list.Add(Convert(item, element));
                return list;
            }
            var map = tree as Dictionary<string, object>;
            if (map == null) throw new FormatException("JSON: object expected for " + type.Name);
            var result = Activator.CreateInstance(type);
            foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object value;
                if (!map.TryGetValue(f.Name, out value)) continue;   // missing fields keep their defaults
                if (f.IsInitOnly) continue;
                f.SetValue(result, Convert(value, f.FieldType));
            }
            return result;
        }
    }
}
