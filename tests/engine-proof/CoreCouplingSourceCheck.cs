using System.Text.RegularExpressions;

internal static class CoreCouplingSourceCheck
{
    // Track 3 baseline. Count occurrences so repeating an existing ID still increases coupling.
    private const int CardIdLimit = 1364;
    private const int ClientSetReferenceLimit = 34;
    private static readonly Regex CardId = new(@"^@?""(?:[A-Z0-9]+_)+[0-9]{3}[A-Za-z0-9_]*""$");
    private static readonly Regex ClientSetReference = new(@"\bCardSets\s*\.\s*Client\s*\.\s*Sets\s*\.");

    [GroupProof("core-coupling")]
    internal static void Run()
    {
        string src = UntouchableBoardSourceCheck.EngineSrc();
        string cardSets = Path.Combine(src, "CardSets") + Path.DirectorySeparatorChar;
        int ids = 0, references = 0;
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            if (file.StartsWith(cardSets, StringComparison.Ordinal)) continue;
            string code = UntouchableBoardSourceCheck.Strip(File.ReadAllText(file), literal =>
            {
                if (CardId.IsMatch(literal)) ids++;
            });
            references += ClientSetReference.Matches(code).Count;
        }
        Core2026Proof.Check(ids <= CardIdLimit, $"Core card-ID literals grew to {ids} (limit {CardIdLimit})");
        Core2026Proof.Check(references <= ClientSetReferenceLimit,
            $"Core references to CardSets.Client.Sets grew to {references} (limit {ClientSetReferenceLimit})");
        Console.WriteLine($"PASS core coupling: {ids}/{CardIdLimit} card-ID literals, {references}/{ClientSetReferenceLimit} client set references");
    }
}
