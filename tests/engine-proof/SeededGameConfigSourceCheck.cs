using System.Text.RegularExpressions;

// Source check ensuring every `new GameConfig { ... }` in tests/engine-proof/ sets `RandomSeed` so CI proofs stay
// deterministic when card pools shift. Policy-mismatch checks (`Game.LoadSnapshot(..., new GameConfig { ... })`) and
// parameterless default checks (`new GameConfig()`) are skipped.
internal static class SeededGameConfigSourceCheck
{
    internal sealed record Finding(string File, int Line, string Snippet);

    private static readonly Regex GameConfigInit = new(
        @"\bnew\s+(?:global::)?(?:[A-Za-z_]\w*\s*\.\s*)*GameConfig\s*(?:\(\s*\))?\s*\{",
        RegexOptions.Compiled);
    private static readonly Regex RandomSeedAssign = new(@"\bRandomSeed\s*=", RegexOptions.Compiled);

    [GroupProof("seeded-game-config")]
    internal static void Run()
    {
        SelfTest();
        string root = ProofRoot();
        var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f =>
            {
                string rel = Path.GetRelativePath(root, f).Replace('\\', '/');
                return !rel.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
                    && !rel.StartsWith("obj/", StringComparison.OrdinalIgnoreCase)
                    && !rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
                    && !rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
                    && rel != "SeededGameConfigSourceCheck.cs";
            })
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();
        if (files.Length == 0) throw new Exception("SeededGameConfigSourceCheck: no .cs file under " + root);

        var found = new List<Finding>();
        foreach (string file in files)
        {
            string rel = "tests/engine-proof/" + Path.GetRelativePath(root, file).Replace('\\', '/');
            found.AddRange(Scan(File.ReadAllText(file), rel));
        }

        if (found.Count > 0)
            throw new Exception("SeededGameConfigSourceCheck: " + found.Count
                + " unseeded GameConfig initializer(s). Always set RandomSeed in tests/engine-proof/:\n"
                + string.Join("\n", found.Select(f => $"  {f.File}:{f.Line}: {f.Snippet}")));

        Console.WriteLine($"PASS seeded-game-config ({files.Length} files scanned)");
    }

    private static string ProofRoot([System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        foreach (string start in new[] { Path.GetDirectoryName(here), Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = string.IsNullOrEmpty(start) ? null : new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "tests", "engine-proof");
                if (Directory.Exists(candidate)) return candidate;
            }
        throw new Exception("SeededGameConfigSourceCheck: cannot find tests/engine-proof from " + here + ", the working directory or " + AppContext.BaseDirectory);
    }

    internal static List<Finding> Scan(string source, string file)
    {
        string normalized = source.Replace("\r\n", "\n");
        var raw = normalized.Split('\n');
        string code = StripForBraceScan(normalized);
        var starts = new List<int> { 0 };
        for (int i = 0; i < code.Length; i++) if (code[i] == '\n') starts.Add(i + 1);
        int LineOf(int pos)
        {
            int lo = 0, hi = starts.Count - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (starts[mid] <= pos) lo = mid; else hi = mid - 1; }
            return lo;
        }

        var findings = new List<Finding>();
        foreach (Match match in GameConfigInit.Matches(code))
        {
            if (IsInsideLoadSnapshotCall(code, match.Index)) continue;
            int openBrace = match.Index + match.Length - 1;
            int depth = 0, closeBrace = -1;
            for (int i = openBrace; i < code.Length; i++)
            {
                if (code[i] == '{') depth++;
                else if (code[i] == '}')
                {
                    depth--;
                    if (depth == 0) { closeBrace = i; break; }
                }
            }
            if (closeBrace < 0) continue;
            string body = code.Substring(openBrace, closeBrace - openBrace + 1);
            if (!RandomSeedAssign.IsMatch(body))
            {
                int line = LineOf(match.Index);
                findings.Add(new Finding(file, line + 1, raw[line].Trim()));
            }
        }
        return findings;
    }

    // Walks backwards in stripped code to check whether the innermost enclosing call is `LoadSnapshot(...)`.
    private static bool IsInsideLoadSnapshotCall(string code, int matchIndex)
    {
        int parenDepth = 0;
        for (int i = matchIndex - 1; i >= 0; i--)
        {
            char c = code[i];
            if (c == ')') parenDepth++;
            else if (c == '(')
            {
                if (parenDepth > 0) { parenDepth--; continue; }
                int end = i - 1;
                while (end >= 0 && char.IsWhiteSpace(code[end])) end--;
                int start = end;
                while (start >= 0 && (char.IsLetterOrDigit(code[start]) || code[start] == '_')) start--;
                return start < end && code.AsSpan(start + 1, end - start).SequenceEqual("LoadSnapshot");
            }
        }
        return false;
    }

    // Strips comments and string/char literal text while preserving newlines, exact offsets, and brace balance inside
    // interpolation holes (including nested `{ ... }`, nested strings, and raw string literals `"""..."""`).
    private static string StripForBraceScan(string s)
    {
        var outChars = new char[s.Length];
        int i = 0;
        StripCode(s, ref i, outChars, stopOnBraceClose: false, closeBraceCount: 0);
        return new string(outChars);
    }

    private static void Blank(string s, char[] outChars, int from, int to)
    {
        for (int k = from; k < to; k++) outChars[k] = s[k] == '\n' ? '\n' : ' ';
    }

    private static int CountChar(string s, int pos, char ch)
    {
        int n = 0;
        while (pos + n < s.Length && s[pos + n] == ch) n++;
        return n;
    }

    private static bool HasRunAt(string s, int pos, char ch, int count)
    {
        if (pos + count > s.Length) return false;
        for (int k = 0; k < count; k++) if (s[pos + k] != ch) return false;
        return true;
    }

    private static void StripCode(string s, ref int i, char[] outChars, bool stopOnBraceClose, int closeBraceCount)
    {
        int braceDepth = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (stopOnBraceClose)
            {
                if (c == '{') { outChars[i++] = '{'; braceDepth++; continue; }
                if (c == '}')
                {
                    if (braceDepth > 0) { outChars[i++] = '}'; braceDepth--; continue; }
                    if (closeBraceCount > 1 && HasRunAt(s, i, '}', closeBraceCount))
                    {
                        Blank(s, outChars, i, i + closeBraceCount);
                        i += closeBraceCount;
                        return;
                    }
                    if (closeBraceCount == 1)
                    {
                        outChars[i++] = ' ';
                        return;
                    }
                }
            }

            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                int start = i;
                while (i < s.Length && s[i] != '\n') i++;
                Blank(s, outChars, start, i);
                continue;
            }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                int start = i;
                i += 2;
                while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/')) i++;
                i = Math.Min(s.Length, i + 2);
                Blank(s, outChars, start, i);
                continue;
            }
            if (c == '\'')
            {
                int start = i++;
                while (i < s.Length)
                {
                    if (s[i] == '\\') { i += 2; continue; }
                    if (s[i] == '\'') { i++; break; }
                    i++;
                }
                Blank(s, outChars, start, Math.Min(i, s.Length));
                continue;
            }
            if (c == '$' || c == '@' || c == '"')
            {
                int start = i;
                int dollars = 0;
                bool verbatim = false;
                while (i < s.Length && (s[i] == '$' || s[i] == '@'))
                {
                    if (s[i] == '$') dollars++;
                    else verbatim = true;
                    i++;
                }
                if (i < s.Length && s[i] == '"')
                {
                    int quotes = CountChar(s, i, '"');
                    if (quotes >= 3)
                    {
                        Blank(s, outChars, start, i + quotes);
                        i += quotes;
                        if (dollars > 0) StripInterpolated(s, ref i, outChars, verbatim: false, dollars: dollars, rawQuotes: quotes);
                        else StripRawString(s, ref i, outChars, quotes);
                        continue;
                    }
                    if (dollars == 1)
                    {
                        Blank(s, outChars, start, i + 1);
                        i++;
                        StripInterpolated(s, ref i, outChars, verbatim: verbatim, dollars: 1, rawQuotes: 0);
                        continue;
                    }
                    if (dollars == 0)
                    {
                        i++;
                        if (verbatim) StripVerbatimString(s, ref i, outChars);
                        else StripRegularString(s, ref i, outChars);
                        Blank(s, outChars, start, i);
                        continue;
                    }
                }
                for (int k = start; k < i; k++) outChars[k] = s[k];
                continue;
            }
            outChars[i++] = c;
        }
    }

    private static void StripRegularString(string s, ref int i, char[] outChars)
    {
        while (i < s.Length)
        {
            if (s[i] == '\\') { i += 2; continue; }
            if (s[i] == '"') { i++; return; }
            i++;
        }
    }

    private static void StripVerbatimString(string s, ref int i, char[] outChars)
    {
        while (i < s.Length)
        {
            if (s[i] == '"')
            {
                if (i + 1 < s.Length && s[i + 1] == '"') { i += 2; continue; }
                i++;
                return;
            }
            i++;
        }
    }

    private static void StripRawString(string s, ref int i, char[] outChars, int quotes)
    {
        int start = i;
        while (i < s.Length)
        {
            if (s[i] == '"' && HasRunAt(s, i, '"', quotes))
            {
                i += quotes;
                break;
            }
            i++;
        }
        Blank(s, outChars, start, i);
    }

    private static void StripInterpolated(string s, ref int i, char[] outChars, bool verbatim, int dollars, int rawQuotes)
    {
        while (i < s.Length)
        {
            if (rawQuotes >= 3)
            {
                if (s[i] == '"' && HasRunAt(s, i, '"', rawQuotes))
                {
                    Blank(s, outChars, i, i + rawQuotes);
                    i += rawQuotes;
                    return;
                }
                if (s[i] == '{')
                {
                    int run = CountChar(s, i, '{');
                    Blank(s, outChars, i, i + run);
                    i += run;
                    if (run >= dollars) StripCode(s, ref i, outChars, stopOnBraceClose: true, closeBraceCount: dollars);
                    continue;
                }
                outChars[i] = s[i] == '\n' ? '\n' : ' ';
                i++;
                continue;
            }

            if (verbatim)
            {
                if (s[i] == '"')
                {
                    if (i + 1 < s.Length && s[i + 1] == '"') { Blank(s, outChars, i, i + 2); i += 2; continue; }
                    outChars[i++] = ' ';
                    return;
                }
            }
            else
            {
                if (s[i] == '\\')
                {
                    int step = Math.Min(2, s.Length - i);
                    Blank(s, outChars, i, i + step);
                    i += step;
                    continue;
                }
                if (s[i] == '"')
                {
                    outChars[i++] = ' ';
                    return;
                }
            }

            if (s[i] == '{')
            {
                if (i + 1 < s.Length && s[i + 1] == '{') { Blank(s, outChars, i, i + 2); i += 2; continue; }
                outChars[i++] = ' ';
                StripCode(s, ref i, outChars, stopOnBraceClose: true, closeBraceCount: 1);
                continue;
            }
            if (s[i] == '}' && i + 1 < s.Length && s[i + 1] == '}') { Blank(s, outChars, i, i + 2); i += 2; continue; }
            outChars[i] = s[i] == '\n' ? '\n' : ' ';
            i++;
        }
    }

    private static void SelfTest()
    {
        void Expect(string code, int expected, string label)
        {
            int got = Scan(code, "selftest.cs").Count;
            if (got != expected)
                throw new Exception($"SeededGameConfigSourceCheck self-test '{label}': expected {expected} finding(s), got {got}");
        }
        Expect("var g = new Game(new GameConfig { StartPlayer = 1 });", 1, "unseeded initializer flagged");
        Expect("var g = new Game(new GameConfig() { StartPlayer = 1 });", 1, "unseeded ctor + initializer flagged");
        Expect("var g = new Game(new GameConfig { StartPlayer = 1, RandomSeed = 42 });", 0, "seeded initializer allowed");
        Expect("var g = new Game(new SabberStoneCore.Config.GameConfig { StartPlayer = 1 });", 1, "qualified unseeded initializer flagged");
        Expect("var g = new Game(new global::SabberStoneCore.Config.GameConfig { RandomSeed = 1 });", 0, "qualified seeded initializer allowed");
        Expect("var g = new Game(new GameConfig { Player1Name = $\"{new[] { 1 }.Length}\", RandomSeed = 42 });", 0, "nested braces in interpolation allowed");
        Expect("var g = new Game(new GameConfig { Player1Name = $\"{(true ? $\"p{1}\" : \"p0\")}\", RandomSeed = 42 });", 0, "nested interpolated strings allowed");
        Expect("var s = \"\"\"new GameConfig { StartPlayer = 1 }\"\"\";", 0, "raw string literal ignored");
        Expect("Game.LoadSnapshot(bytes, new GameConfig { FormatType = FormatType.FT_STANDARD });", 0, "snapshot policy check allowed");
        Expect("Game.LoadSnapshot(\n    bytes,\n    new GameConfig { FormatType = FormatType.FT_STANDARD });", 0, "multi-line snapshot policy check allowed");
        Expect("var g = new Game(new GameConfig { StartPlayer = 1 }); // LoadSnapshot", 1, "trailing LoadSnapshot comment still flagged");
        Expect("var ok = new GameConfig().PoolFormat == GenerationFormat.Standard;", 0, "default property check allowed");
        Expect("var g = new Game(new GameConfig { StartPlayer = 1, /* RandomSeed = 42 */ });", 1, "commented RandomSeed still flagged");
    }
}
