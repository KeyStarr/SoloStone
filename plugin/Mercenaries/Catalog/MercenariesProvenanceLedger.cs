using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace SoloStone.Mercenaries.Content
{
    // The expected digest must come from an independently trusted review decision,
    // not from the manifest or ledger itself. This pins reviewed values, not merely IDs
    // or author-declared provenance. It is not an anti-tampering check on local saves.
    internal sealed class MercenariesProvenanceLedger
    {
        private const int MaximumLedgerBytes = 4_000_000;
        private readonly Dictionary<string, string> fingerprints;

        private MercenariesProvenanceLedger(Dictionary<string, string> rows) { fingerprints = rows; }

        internal int Count => fingerprints.Count;
        internal bool IsApproved(MercenariesCatalogRow row)
        {
            if (row == null || row.Origin == MercenariesContentOrigin.Synthetic
                || row.Fidelity == MercenariesFidelity.Unsupported) return false;
            return fingerprints.TryGetValue(Key(row.Kind, row.Id), out string approved)
                && string.Equals(approved, Fingerprint(row), StringComparison.Ordinal);
        }

        internal static MercenariesProvenanceLedger Read(Stream ledger, string externallyTrustedSha256)
        {
            if (ledger == null) throw new ArgumentNullException(nameof(ledger));
            string pin = NormalizeHash(externallyTrustedSha256);
            // Read from the current position, never close or retain the caller's stream.
            using (var buffer = new MemoryStream())
            {
                byte[] chunk = new byte[8192];
                int read;
                while ((read = ledger.Read(chunk, 0, chunk.Length)) != 0)
                {
                    if (buffer.Length + read > MaximumLedgerBytes)
                        throw new FormatException("Mercenaries review ledger is too large.");
                    buffer.Write(chunk, 0, read);
                }
                if (!string.Equals(Hash(buffer.ToArray()), pin, StringComparison.Ordinal))
                    throw new FormatException("Mercenaries review ledger does not match the independently trusted digest.");
                buffer.Position = 0;
                using (var reader = XmlReader.Create(buffer, new XmlReaderSettings {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                    MaxCharactersInDocument = MaximumLedgerBytes,
                    IgnoreComments = true, IgnoreProcessingInstructions = false, CloseInput = false }))
                {
                    var document = XDocument.Load(reader);
                    var root = document.Root;
                    if (root == null || root.Name != "mercenariesReview" || document.Nodes().Any(n => n != root && (!(n is XText outside) || n is XCData || !string.IsNullOrWhiteSpace(outside.Value))))
                        throw new FormatException("Invalid Mercenaries review ledger root.");
                    ValidateAttributes(root, "schema");
                    if ((string)root.Attribute("schema") != "1")
                        throw new FormatException("Unsupported Mercenaries review ledger schema.");
                    if (root.Nodes().Any(n => !(n is XElement) && (!(n is XText text) || n is XCData
                        || !string.IsNullOrWhiteSpace(text.Value))))
                        throw new FormatException("Unexpected Mercenaries review ledger content.");
                    var elements = root.Elements().ToArray();
                    if (elements.Length > 10000) throw new FormatException("Too many Mercenaries review decisions.");
                    var rows = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var element in elements)
                    {
                        if (element.Name != "row" || element.Nodes().Any())
                            throw new FormatException("Unexpected Mercenaries review entry.");
                        ValidateAttributes(element, "kind", "id", "digest", "evidence");
                        string kindText = (string)element.Attribute("kind");
                        if (!Enum.GetNames(typeof(MercenariesContentKind)).Contains(kindText, StringComparer.Ordinal)
                            || !int.TryParse((string)element.Attribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                            || id <= 0)
                            throw new FormatException("Invalid reviewed Mercenaries row identity.");
                        var kind = (MercenariesContentKind)Enum.Parse(typeof(MercenariesContentKind), kindText);
                        string evidence = (string)element.Attribute("evidence");
                        if (!IsEvidenceToken(evidence))
                            throw new FormatException("Missing or invalid Mercenaries review evidence key.");
                        string key = Key(kind, id);
                        if (rows.ContainsKey(key))
                            throw new FormatException("Duplicate Mercenaries review decision.");
                        rows.Add(key, NormalizeHash((string)element.Attribute("digest")));
                    }
                    return new MercenariesProvenanceLedger(rows);
                }
            }
        }

        private static string Key(MercenariesContentKind kind, int id) =>
            kind + ":" + id.ToString(CultureInfo.InvariantCulture);

        private static void ValidateAttributes(XElement element, params string[] expected)
        {
            var attrs = element.Attributes().ToArray();
            if (attrs.Length != expected.Length || attrs.Any(a => a.IsNamespaceDeclaration
                || a.Name.Namespace != XNamespace.None || !expected.Contains(a.Name.LocalName, StringComparer.Ordinal)))
                throw new FormatException("Unexpected or missing Mercenaries review attribute.");
        }

        private static bool IsEvidenceToken(string token) => !string.IsNullOrEmpty(token) && token.Length <= 80
            && token.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_');

        private static string NormalizeHash(string value)
        {
            if (value == null || value.Length != 64 || !value.All(c =>
                c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F'))
                throw new FormatException("Expected a SHA-256 review digest.");
            return value.ToLowerInvariant();
        }

        internal static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        // Versioned binary serialization of immutable row semantics. Preserve all
        // ordered references/ranks/loadouts, distinguishing null effects from strings.
        // New catalog fields must be incorporated and the fingerprint version bumped.
        internal static string Fingerprint(MercenariesCatalogRow row)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));
            using (var bytes = new MemoryStream())
            {
                using (var writer = new BinaryWriter(bytes, new UTF8Encoding(false, true), true))
                {
                    writer.Write("mercenaries-row-v1");
                    writer.Write(row.Kind.ToString()); writer.Write(row.Id);
                    writer.Write(row.Origin.ToString()); writer.Write(row.Fidelity.ToString());
                    writer.Write(row.ReviewKey);
                    WriteOptional(writer, row.Name);
                    writer.Write(row.Effect != null);
                    if (row.Effect != null) writer.Write(row.Effect);
                    writer.Write(row.Owner); writer.Write(row.UnlockLevel);
                    writer.Write(row.Role.ToString()); writer.Write(row.Collectible);
                    writer.Write(row.Starter); writer.Write(row.Boss); writer.Write(row.Heroic); writer.Write(row.Elite);
                    writer.Write(row.PrerequisiteBounty); writer.Write(row.Level); writer.Write(row.CombatRows);
                    writer.Write(row.AbilityRank); writer.Write(row.SummonUnit);
                    writer.Write(row.CraftCost); writer.Write(row.Attack); writer.Write(row.Health);
                    WriteOptional(writer, row.Tribe); WriteOptional(writer, row.School); WriteOptional(writer, row.Condition);
                    WriteOptional(writer, row.ConditionTribe); WriteOptional(writer, row.ConditionSchool);
                    writer.Write(row.Hits); writer.Write(row.Tier); writer.Write(row.PreferredLevel); writer.Write(row.Rating);
                    WriteOptional(writer, row.Archetype); writer.Write(row.Quota); writer.Write(row.CoinReward);
                    writer.Write(row.PrerequisiteTask); writer.Write(row.Bounty); writer.Write(row.Actor); writer.Write(row.Ability);
                    writer.Write(row.Amount); writer.Write(row.Secondary);
                    WriteIds(writer, row.Abilities); WriteIds(writer, row.Equipment);
                    WriteIds(writer, row.Units); WriteIds(writer, row.Passives);
                    WriteIds(writer, row.Encounters); WriteIds(writer, row.Treasures);
                    writer.Write(row.LevelStats.Count);
                    foreach (var stat in row.LevelStats)
                    { writer.Write(stat.Level); writer.Write(stat.Attack); writer.Write(stat.Health); }
                    writer.Write(row.Ranks.Count);
                    foreach (var rank in row.Ranks)
                    {
                        writer.Write(rank.Level); writer.Write(rank.Cost); writer.Write(rank.Speed);
                        writer.Write(rank.Cooldown); writer.Write(rank.Amount); writer.Write(rank.Secondary);
                    }
                    writer.Write(row.Members.Count);
                    foreach (var member in row.Members)
                    { writer.Write(member.Unit); writer.Write(member.Equipment); }
                }
                return Hash(bytes.ToArray());
            }
        }

        private static void WriteOptional(BinaryWriter writer, string value)
        {
            writer.Write(value != null);
            if (value != null) writer.Write(value);
        }

        private static void WriteIds(BinaryWriter writer, IReadOnlyList<int> ids)
        {
            writer.Write(ids.Count);
            foreach (int id in ids) writer.Write(id);
        }
    }
}
