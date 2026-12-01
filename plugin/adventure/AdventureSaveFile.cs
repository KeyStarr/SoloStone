using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

// One profile's adventure save: "<profile file>.dungeon.json" next to the profile. It keeps two things:
//   - the adventure service's state, one opaque string (the service's IRunStore);
//   - the client's own adventure save keys (56 ADVENTURE_DATA_CLIENT_DALARAN, 532 GAME_MODE_SCENE, …): every subkey the client
//     wrote, answered back as written. The server keys (55, 344) are the service's and never stored here.
// Writes are atomic (a temp file, then a replace). An unreadable file is kept aside as "<file>.bad-<time>" and the save starts
// empty, so a broken file never stops the client. Client-free: the plugin and the client-free tests share this file.
internal sealed class AdventureSaveFile
{
    internal const int Version = 1;
    private readonly string path;
    private readonly Action<string> warn;
    private SortedDictionary<long, SortedDictionary<long, long[]>> client = new SortedDictionary<long, SortedDictionary<long, long[]>>();
    private string service = "";

    internal AdventureSaveFile(string path, Action<string> warn = null)
    {
        this.path = path ?? throw new ArgumentNullException(nameof(path));
        this.warn = warn ?? (_ => { });
        Load();
    }

    internal static string PathFor(string profileFile) => profileFile + ".dungeon.json";

    internal string ServiceState => service;

    internal void SaveServiceState(string state)
    {
        string next = state ?? "";
        Write(next, client);
        service = next;
    }

    /// <summary>Every stored subkey of one client key (empty when the client never wrote it).</summary>
    internal IReadOnlyDictionary<long, long[]> ClientSubkeys(long key) =>
        client.TryGetValue(key, out var subkeys) ? subkeys.ToDictionary(p => p.Key, p => p.Value.ToArray()) : new SortedDictionary<long, long[]>();

    /// <summary>Keeps a client write. Returns false when the value is already stored (nothing written).</summary>
    internal bool ClientWrote(long key, long subkey, long[] values)
    {
        values = values ?? new long[0];
        client.TryGetValue(key, out var subkeys);
        if (subkeys != null && subkeys.TryGetValue(subkey, out var old) && old.SequenceEqual(values)) return false;
        var next = new SortedDictionary<long, SortedDictionary<long, long[]>>(client);
        var updated = subkeys == null ? new SortedDictionary<long, long[]>() : new SortedDictionary<long, long[]>(subkeys);
        updated[subkey] = values.ToArray();
        next[key] = updated;
        Write(service, next);
        client = next;
        return true;
    }

    private void Load()
    {
        if (!File.Exists(path)) return;
        string text;
        try { text = File.ReadAllText(path, Encoding.UTF8); }
        catch (Exception error) { warn("adventure save unreadable: " + error.Message); return; }
        try { Parse(text); }
        catch (Exception error)
        {
            client.Clear();
            service = "";
            string aside = path + ".bad-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            try { File.Move(path, aside); } catch (Exception) { }
            warn("adventure save broken, kept as " + aside + ", starting empty: " + error.Message);
        }
    }

    private void Write(string nextService, SortedDictionary<long, SortedDictionary<long, long[]>> nextClient)
    {
        var json = new StringBuilder();
        json.Append("{\"version\":").Append(Version).Append(",\"service\":");
        AppendString(json, nextService);
        json.Append(",\"client\":{");
        bool firstKey = true;
        foreach (var key in nextClient)
        {
            if (!firstKey) json.Append(',');
            firstKey = false;
            json.Append('"').Append(key.Key.ToString(CultureInfo.InvariantCulture)).Append("\":{");
            bool firstSub = true;
            foreach (var sub in key.Value)
            {
                if (!firstSub) json.Append(',');
                firstSub = false;
                json.Append('"').Append(sub.Key.ToString(CultureInfo.InvariantCulture)).Append("\":[")
                    .Append(string.Join(",", sub.Value.Select(v => v.ToString(CultureInfo.InvariantCulture)))).Append(']');
            }
            json.Append('}');
        }
        json.Append("}}");
        string temp = path + ".tmp";
        File.WriteAllText(temp, json.ToString(), new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }

    private static void AppendString(StringBuilder json, string value)
    {
        json.Append('"');
        foreach (char ch in value)
        {
            switch (ch)
            {
                case '"': json.Append("\\\""); break;
                case '\\': json.Append("\\\\"); break;
                case '\n': json.Append("\\n"); break;
                case '\r': json.Append("\\r"); break;
                case '\t': json.Append("\\t"); break;
                default:
                    if (ch < 0x20) json.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                    else json.Append(ch);
                    break;
            }
        }
        json.Append('"');
    }

    // ---------------------------------------------------------------- a reader for exactly the shape Write makes

    private void Parse(string text)
    {
        var reader = new Reader(text);
        reader.Expect('{');
        int version = 0;
        bool more = !reader.Peek('}');
        while (more)
        {
            string name = reader.String();
            reader.Expect(':');
            switch (name)
            {
                case "version": version = (int)reader.Number(); break;
                case "service": service = reader.String(); break;
                case "client": ParseClient(reader); break;
                default: throw new FormatException("unknown field " + name);
            }
            more = reader.Comma('}');
        }
        reader.Expect('}');
        reader.End();
        if (version != Version) throw new FormatException("version " + version);
    }

    private void ParseClient(Reader reader)
    {
        reader.Expect('{');
        bool more = !reader.Peek('}');
        while (more)
        {
            long key = long.Parse(reader.String(), NumberStyles.Integer, CultureInfo.InvariantCulture);
            reader.Expect(':');
            reader.Expect('{');
            var subkeys = client[key] = new SortedDictionary<long, long[]>();
            bool moreSub = !reader.Peek('}');
            while (moreSub)
            {
                long sub = long.Parse(reader.String(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                reader.Expect(':');
                reader.Expect('[');
                var values = new List<long>();
                bool moreValues = !reader.Peek(']');
                while (moreValues)
                {
                    values.Add(reader.Number());
                    moreValues = reader.Comma(']');
                }
                reader.Expect(']');
                subkeys[sub] = values.ToArray();
                moreSub = reader.Comma('}');
            }
            reader.Expect('}');
            more = reader.Comma('}');
        }
        reader.Expect('}');
    }

    private sealed class Reader
    {
        private readonly string text;
        private int at;
        internal Reader(string text) { this.text = text; }

        private void Skip() { while (at < text.Length && char.IsWhiteSpace(text[at])) at++; }
        internal bool Peek(char ch) { Skip(); return at < text.Length && text[at] == ch; }
        internal void Expect(char ch)
        {
            Skip();
            if (at >= text.Length || text[at] != ch) throw new FormatException("expected '" + ch + "' at " + at);
            at++;
        }
        /// <summary>A comma (true: another item) or the closing <paramref name="close"/> next (false; not consumed).</summary>
        internal bool Comma(char close)
        {
            Skip();
            if (at < text.Length && text[at] == ',') { at++; return true; }
            if (at < text.Length && text[at] == close) return false;
            throw new FormatException("expected ',' or '" + close + "' at " + at);
        }
        internal void End() { Skip(); if (at != text.Length) throw new FormatException("trailing text at " + at); }
        internal long Number()
        {
            Skip();
            int start = at;
            if (at < text.Length && text[at] == '-') at++;
            while (at < text.Length && char.IsDigit(text[at])) at++;
            return long.Parse(text.Substring(start, at - start), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }
        internal string String()
        {
            Expect('"');
            var value = new StringBuilder();
            while (true)
            {
                if (at >= text.Length) throw new FormatException("unterminated string");
                char ch = text[at++];
                if (ch == '"') return value.ToString();
                if (ch != '\\') { value.Append(ch); continue; }
                if (at >= text.Length) throw new FormatException("unterminated escape");
                char esc = text[at++];
                switch (esc)
                {
                    case '"': value.Append('"'); break;
                    case '\\': value.Append('\\'); break;
                    case '/': value.Append('/'); break;
                    case 'n': value.Append('\n'); break;
                    case 'r': value.Append('\r'); break;
                    case 't': value.Append('\t'); break;
                    case 'u':
                        value.Append((char)int.Parse(text.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        at += 4;
                        break;
                    default: throw new FormatException("bad escape \\" + esc);
                }
            }
        }
    }
}
