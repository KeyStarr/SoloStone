using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// Starter archetypes and virtual duelist personas for offline Duels matchmaking (data/runs/duels/duels-s1-opponents-v1.json).
// Pure data model and strict parser, no client or engine types, so the `runs` suite builds and validates it directly.
public sealed class DuelsOpponentArchetype
{
    public string Id, Class, Name, Style, HeroPower, SignatureTreasure;
    public IReadOnlyList<string> Deck;
    public IReadOnlyList<string> PreferredBuckets = Array.Empty<string>();
    public IReadOnlyList<string> AvoidBuckets = Array.Empty<string>();
    public IReadOnlyList<string> PreferredPassives = Array.Empty<string>();
    public IReadOnlyList<string> AvoidPassives = Array.Empty<string>();
}

public sealed class DuelsVirtualPersona
{
    public string Id, Name, PersonalityId;
    public IReadOnlyList<string> PreferredStyles;
}

public sealed class DuelsOpponentCatalog
{
    public const string Schema = "solostone.duels-opponents/1";
    private static readonly HashSet<string> KnownStyles = new HashSet<string>(StringComparer.Ordinal) {
        "AGGRO", "TEMPO", "MIDRANGE", "CONTROL", "COMBO"
    };

    public string RunId;
    public int Version;
    public IReadOnlyList<DuelsOpponentArchetype> Archetypes;
    public IReadOnlyList<DuelsVirtualPersona> Personas;
    public IReadOnlyDictionary<string, IReadOnlyList<string>> PassiveBuckets =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    public static DuelsOpponentCatalog Parse(string text)
    {
        var root = NpcWorldJson.Object(NpcWorldJson.Parse(text));
        if (NpcWorldJson.Text(root, "schema") != Schema)
            throw new InvalidDataException("Duels opponent catalog schema must be " + Schema);
        string runId = Slug(NpcWorldJson.Text(root, "runId"), "runId");
        int version = NpcWorldJson.Integer(root, "version");
        if (version < 1) throw new InvalidDataException("version must be positive.");

        var archetypes = new List<DuelsOpponentArchetype>();
        foreach (object item in NpcWorldJson.List(root, "archetypes"))
        {
            var row = NpcWorldJson.Object(item);
            string id = Slug(NpcWorldJson.Text(row, "id"), "archetypes.id");
            if (archetypes.Any(a => a.Id == id)) throw new InvalidDataException("Duplicate archetype id: " + id);
            string cls = NpcWorldJson.Text(row, "class");
            if (!RunDefinition.KnownClasses.Contains(cls)) throw new InvalidDataException(id + ": unknown class " + cls);
            string name = NonEmpty(NpcWorldJson.Text(row, "name"), id + ".name");
            string style = NpcWorldJson.Text(row, "style");
            if (!KnownStyles.Contains(style)) throw new InvalidDataException(id + ": unknown style " + style);
            string heroPower = CardId(NpcWorldJson.Text(row, "heroPower"), id + ".heroPower");
            string signature = CardId(NpcWorldJson.Text(row, "signatureTreasure"), id + ".signatureTreasure");
            var deck = NpcWorldJson.Strings(row, "deck").Select(c => CardId(c, id + ".deck")).ToList();
            if (deck.Count == 0) throw new InvalidDataException(id + ": deck is empty.");
            if (deck.Distinct(StringComparer.Ordinal).Count() != deck.Count)
                throw new InvalidDataException(id + ": deck has duplicate cards.");
            var preferredBuckets = OptionalSlugs(row, "preferredBuckets", id + ".preferredBuckets");
            var avoidBuckets = OptionalSlugs(row, "avoidBuckets", id + ".avoidBuckets");
            RejectOverlap(preferredBuckets, avoidBuckets, id + " buckets");
            var preferredPassives = OptionalCardIds(row, "preferredPassives", id + ".preferredPassives");
            var avoidPassives = OptionalCardIds(row, "avoidPassives", id + ".avoidPassives");
            RejectOverlap(preferredPassives, avoidPassives, id + " passives");
            archetypes.Add(new DuelsOpponentArchetype {
                Id = id, Class = cls, Name = name, Style = style,
                HeroPower = heroPower, SignatureTreasure = signature, Deck = deck,
                PreferredBuckets = preferredBuckets, AvoidBuckets = avoidBuckets,
                PreferredPassives = preferredPassives, AvoidPassives = avoidPassives,
            });
        }
        if (archetypes.Count == 0) throw new InvalidDataException("Duels opponent catalog needs at least one archetype.");

        var personas = new List<DuelsVirtualPersona>();
        foreach (object item in NpcWorldJson.List(root, "personas"))
        {
            var row = NpcWorldJson.Object(item);
            string id = Slug(NpcWorldJson.Text(row, "id"), "personas.id");
            if (personas.Any(p => p.Id == id)) throw new InvalidDataException("Duplicate persona id: " + id);
            string name = NonEmpty(NpcWorldJson.Text(row, "name"), id + ".name");
            // The shared personality archetype (data/npc/personalities-v1.json) this duelist plays like; the runs
            // suite checks every value against that catalog, and RunBossPilot falls back to the boss personality
            // for an id it cannot resolve.
            string personality = Slug(NpcWorldJson.Text(row, "personality"), "personas.personality");
            var styles = NpcWorldJson.Strings(row, "preferredStyles", false).ToList();
            foreach (string s in styles)
                if (!KnownStyles.Contains(s)) throw new InvalidDataException(id + ": unknown preferred style " + s);
            personas.Add(new DuelsVirtualPersona { Id = id, Name = name, PersonalityId = personality, PreferredStyles = styles });
        }
        if (personas.Count == 0) throw new InvalidDataException("Duels opponent catalog needs at least one persona.");

        var passiveBuckets = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (root.TryGetValue("passiveBuckets", out object pbObj) && pbObj != null)
        {
            var pbMap = NpcWorldJson.Object(pbObj);
            foreach (var entry in pbMap)
            {
                string passiveId = CardId(entry.Key, "passiveBuckets.key");
                if (!(entry.Value is IList<object> rawList))
                    throw new InvalidDataException("passiveBuckets." + passiveId + " must be a string list.");
                var buckets = new List<string>(rawList.Count);
                foreach (object b in rawList)
                {
                    if (!(b is string bs))
                        throw new InvalidDataException("passiveBuckets." + passiveId + " must contain strings.");
                    buckets.Add(Slug(bs, "passiveBuckets." + passiveId));
                }
                if (buckets.Distinct(StringComparer.Ordinal).Count() != buckets.Count)
                    throw new InvalidDataException("passiveBuckets." + passiveId + " has duplicate buckets.");
                passiveBuckets[passiveId] = buckets;
            }
        }

        return new DuelsOpponentCatalog {
            RunId = runId, Version = version, Archetypes = archetypes, Personas = personas,
            PassiveBuckets = passiveBuckets,
        };
    }

    private static IReadOnlyList<string> OptionalSlugs(IDictionary<string, object> row, string key, string owner)
    {
        if (!row.ContainsKey(key) || row[key] == null) return Array.Empty<string>();
        var list = NpcWorldJson.Strings(row, key, false).Select(s => Slug(s, owner)).ToList();
        if (list.Distinct(StringComparer.Ordinal).Count() != list.Count)
            throw new InvalidDataException(owner + " has duplicate entries.");
        return list;
    }

    private static IReadOnlyList<string> OptionalCardIds(IDictionary<string, object> row, string key, string owner)
    {
        if (!row.ContainsKey(key) || row[key] == null) return Array.Empty<string>();
        var list = NpcWorldJson.Strings(row, key, false).Select(s => CardId(s, owner)).ToList();
        if (list.Distinct(StringComparer.Ordinal).Count() != list.Count)
            throw new InvalidDataException(owner + " has duplicate entries.");
        return list;
    }

    private static void RejectOverlap(IReadOnlyList<string> preferred, IReadOnlyList<string> avoided, string owner)
    {
        if (preferred.Count == 0 || avoided.Count == 0) return;
        var overlap = preferred.Intersect(avoided, StringComparer.Ordinal).ToList();
        if (overlap.Count > 0)
            throw new InvalidDataException(owner + " has overlapping preferred/avoid entries: " + string.Join(", ", overlap));
    }

    private static string Slug(string id, string owner)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64 || id.Any(c => !(char.IsLower(c) || char.IsDigit(c) || c == '-')))
            throw new InvalidDataException(owner + ": ids are lower-case letters, digits and '-': '" + id + "'");
        return id;
    }

    private static string CardId(string id, string owner)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64 || id.Any(c => !(char.IsLetterOrDigit(c) || c == '_')))
            throw new InvalidDataException(owner + ": invalid card id '" + id + "'");
        return id;
    }

    private static string NonEmpty(string text, string owner)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException(owner + " is empty.");
        return text;
    }
}
