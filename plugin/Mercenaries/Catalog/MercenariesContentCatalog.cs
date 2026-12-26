using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace SoloStone.Mercenaries.Content
{
    // These IDs are scoped to Mercenaries. They are not ordinary deck-card IDs.
    internal enum MercenariesContentKind { Unit, Ability, Equipment, Treasure, Passive, Encounter, Bounty, Task, Team }
    internal enum MercenariesContentOrigin { Original, ReviewedPublicFacts, Synthetic }
    internal enum MercenariesFidelity { Implemented, Approximation, Unsupported }
    internal enum MercenariesContentRole { Protector, Fighter, Caster, Neutral }

    internal sealed class MercenariesCatalogRank
    {
        internal int Level { get; }
        internal int Cost { get; }
        internal int Speed { get; }
        internal int Cooldown { get; }
        internal int Amount { get; }
        internal int Secondary { get; }
        internal MercenariesCatalogRank(int level, int cost, int speed, int cooldown, int amount, int secondary)
        { Level = level; Cost = cost; Speed = speed; Cooldown = cooldown; Amount = amount; Secondary = secondary; }
    }

    internal sealed class MercenariesCatalogMember
    {
        internal int Unit { get; }
        internal int Equipment { get; }
        internal MercenariesCatalogMember(int unit, int equipment) { Unit = unit; Equipment = equipment; }
    }

    internal sealed class MercenariesCatalogRow
    {
        internal MercenariesContentKind Kind { get; }
        internal int Id { get; }
        internal MercenariesContentOrigin Origin { get; }
        internal MercenariesFidelity Fidelity { get; }
        internal string ReviewKey { get; }
        internal string Effect { get; }
        internal int Owner { get; }
        internal int UnlockLevel { get; }
        internal MercenariesContentRole Role { get; }
        internal bool Collectible { get; }
        internal bool Starter { get; }
        internal bool Boss { get; }
        internal bool Heroic { get; }
        internal int CraftCost { get; }
        internal int Attack { get; }
        internal int Health { get; }
        internal IReadOnlyList<int> Abilities { get; }
        internal IReadOnlyList<int> Equipment { get; }
        internal IReadOnlyList<int> Units { get; }
        internal IReadOnlyList<int> Passives { get; }
        internal IReadOnlyList<int> Encounters { get; }
        internal IReadOnlyList<int> Treasures { get; }
        internal IReadOnlyList<MercenariesCatalogRank> Ranks { get; }
        internal IReadOnlyList<MercenariesCatalogMember> Members { get; }

        internal MercenariesCatalogRow(MercenariesContentKind kind, int id, MercenariesContentOrigin origin,
            MercenariesFidelity fidelity, string reviewKey, string effect = null, int owner = 0,
            int unlockLevel = 0, MercenariesContentRole role = MercenariesContentRole.Neutral,
            bool collectible = false, bool starter = false, bool boss = false, bool heroic = false,
            int attack = 0, int health = 0, int craftCost = 0, IEnumerable<int> abilities = null, IEnumerable<int> equipment = null,
            IEnumerable<int> units = null, IEnumerable<int> passives = null, IEnumerable<int> encounters = null,
            IEnumerable<int> treasures = null, IEnumerable<MercenariesCatalogRank> ranks = null,
            IEnumerable<MercenariesCatalogMember> members = null)
        {
            Kind = kind; Id = id; Origin = origin; Fidelity = fidelity; ReviewKey = reviewKey;
            Effect = effect; Owner = owner; UnlockLevel = unlockLevel; Role = role;
            Collectible = collectible; Starter = starter; Boss = boss; Heroic = heroic;
            Attack = attack; Health = health; CraftCost = craftCost;
            Abilities = Freeze(abilities); Equipment = Freeze(equipment);
            Units = Freeze(units); Passives = Freeze(passives); Encounters = Freeze(encounters);
            Treasures = Freeze(treasures); Ranks = Freeze(ranks); Members = Freeze(members);
        }

        private static IReadOnlyList<T> Freeze<T>(IEnumerable<T> items) =>
            new ReadOnlyCollection<T>((items ?? Enumerable.Empty<T>()).ToArray());
    }

    // Strict, bounded, data-only reader. No path resolution, embedded assets, or
    // client import. A declaration of origin is not proof of origin: admission
    // also requires the host's independent review of the immutable parsed row.
    internal sealed class MercenariesContentCatalog
    {
        private const int MaximumRows = 10000;
        private readonly Dictionary<MercenariesContentKind, Dictionary<int, MercenariesCatalogRow>> rows;
        internal IReadOnlyList<MercenariesCatalogRow> Rows { get; }
        internal MercenariesCatalogRow Find(MercenariesContentKind kind, int id) =>
            rows.TryGetValue(kind, out var entries) && entries.TryGetValue(id, out var entry) ? entry : null;

        private MercenariesContentCatalog(List<MercenariesCatalogRow> source)
        {
            Rows = new ReadOnlyCollection<MercenariesCatalogRow>(source.ToArray());
            rows = new Dictionary<MercenariesContentKind, Dictionary<int, MercenariesCatalogRow>>();
            foreach (var row in Rows)
            {
                if (!rows.TryGetValue(row.Kind, out var entries)) rows[row.Kind] = entries = new Dictionary<int, MercenariesCatalogRow>();
                if (entries.ContainsKey(row.Id)) throw new FormatException("Duplicate " + row.Kind + " id " + row.Id + ".");
                entries.Add(row.Id, row);
            }
            ValidateReferences();
        }

        internal static MercenariesContentCatalog Read(Stream manifest)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            using (var reader = XmlReader.Create(manifest, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = 4000000, IgnoreComments = true, IgnoreProcessingInstructions = false,
                CloseInput = false }))
            {
                var document = XDocument.Load(reader);
                var root = document.Root;
                if (root == null || root.Name != "mercenaries" || document.Nodes().Any(n => n != root))
                    throw new FormatException("Invalid Mercenaries manifest root.");
                Attributes(root, "schema");
                ChildrenOnly(root);
                if (Required(root, "schema") != "1") throw new FormatException("Unsupported Mercenaries manifest schema.");
                var elements = root.Elements().ToArray();
                if (elements.Length > MaximumRows) throw new FormatException("Too many Mercenaries manifest rows.");
                return new MercenariesContentCatalog(elements.Select(Parse).ToList());
            }
        }

        private static MercenariesCatalogRow Parse(XElement element)
        {
            ChildrenOnly(element);
            var name = element.Name.LocalName;
            if (element.Name.Namespace != XNamespace.None)
                throw new FormatException("Namespaces are not supported in Mercenaries manifests.");
            var kind = EnumValue<MercenariesContentKind>(name);
            int id = Int(element, "id", 1);
            var origin = EnumValue<MercenariesContentOrigin>(Required(element, "origin"));
            var fidelity = EnumValue<MercenariesFidelity>(Required(element, "fidelity"));
            var review = Token(element, "review");
            switch (kind)
            {
                case MercenariesContentKind.Unit:
                    RowAttributes(element, "role", "collectible", "starter", "attack", "health", "craftCost");
                    ChildNames(element, "ability", "equipment");
                    return new MercenariesCatalogRow(kind, id, origin, fidelity, review,
                        role: EnumValue<MercenariesContentRole>(Required(element, "role")),
                        collectible: Bool(element, "collectible"), starter: Bool(element, "starter"),
                        attack: Int(element, "attack", 0, 100000), health: Int(element, "health", 1, 100000), craftCost: Int(element, "craftCost", 0, 100000),
                        abilities: Refs(element, "ability", 1, 3), equipment: Refs(element, "equipment", 0, 3));
                case MercenariesContentKind.Ability:
                    RowAttributes(element, "owner", "effect", "unlockLevel");
                    ChildNames(element, "rank");
                    return new MercenariesCatalogRow(kind, id, origin, fidelity, review, effect: Token(element, "effect"),
                        owner: Int(element, "owner", 1), unlockLevel: Int(element, "unlockLevel", 1, 30),
                        ranks: Ranks(element, 5, true));
                case MercenariesContentKind.Equipment:
                    RowAttributes(element, "owner", "effect", "unlockLevel");
                    ChildNames(element, "rank");
                    return new MercenariesCatalogRow(kind, id, origin, fidelity, review, effect: Token(element, "effect"),
                        owner: Int(element, "owner", 1), unlockLevel: Int(element, "unlockLevel", 1, 30),
                        ranks: Ranks(element, 4, false));
                case MercenariesContentKind.Passive:
                case MercenariesContentKind.Treasure:
                    RowAttributes(element, "effect");
                    ChildNames(element);
                    return new MercenariesCatalogRow(kind, id, origin, fidelity, review, effect: Token(element, "effect"));
                case MercenariesContentKind.Encounter:
                    RowAttributes(element, "boss");
                    ChildNames(element, "unit", "passive");
                    return new MercenariesCatalogRow(kind, id, origin, fidelity, review, boss: Bool(element, "boss"),
                        units: Refs(element, "unit", 1, 6, allowDuplicates: true),
                        passives: Refs(element, "passive", 0, 10));
                case MercenariesContentKind.Bounty:
                    RowAttributes(element, "heroic");
                    ChildNames(element, "encounter", "treasure");
                    return new MercenariesCatalogRow(kind, id, origin, fidelity, review, heroic: Bool(element, "heroic"),
                        encounters: Refs(element, "encounter", 1, 100), treasures: Refs(element, "treasure", 0, 300));
                case MercenariesContentKind.Task:
                    RowAttributes(element, "owner", "effect");
                    ChildNames(element);
                    return new MercenariesCatalogRow(kind, id, origin, fidelity, review,
                        owner: Int(element, "owner", 1), effect: Token(element, "effect"));
                case MercenariesContentKind.Team:
                    RowAttributes(element);
                    ChildNames(element, "member");
                    var members = element.Elements("member").Select(ParseMember).ToArray();
                    if (members.Length != 6 || members.Select(member => member.Unit).Distinct().Count() != 6)
                        throw new FormatException("A Fighting Pit team requires three distinct starters followed by three distinct reserves.");
                    return new MercenariesCatalogRow(kind, id, origin, fidelity, review, members: members);
                default:
                    throw new FormatException("Unknown Mercenaries row.");
            }
        }

        private static MercenariesCatalogMember ParseMember(XElement element)
        {
            Attributes(element, "unit", "equipment"); ChildNames(element);
            return new MercenariesCatalogMember(Int(element, "unit", 1), Int(element, "equipment", 0));
        }

        private static MercenariesCatalogRank[] Ranks(XElement element, int maximum, bool ability)
        {
            var ranks = element.Elements("rank").Select(rank => {
                Attributes(rank, ability ? new[] { "level", "cost", "speed", "cooldown", "amount", "secondary" }
                    : new[] { "level", "cost", "amount", "secondary" });
                ChildNames(rank);
                return new MercenariesCatalogRank(Int(rank, "level", 1, maximum), Int(rank, "cost", 0, 100000),
                    ability ? Int(rank, "speed", 0, 100) : 0,
                    ability ? Int(rank, "cooldown", 0, 100) : 0,
                    Int(rank, "amount", -100000, 100000), Int(rank, "secondary", -100000, 100000));
            }).ToArray();
            if (ranks.Length == 0 || ranks.Length > maximum || ranks[0].Cost != 0
                || ranks.Where((rank, index) => rank.Level != index + 1).Any())
                throw new FormatException("Ranks must be contiguous, ordered, and begin with a free first rank.");
            return ranks;
        }

        private void ValidateReferences()
        {
            MercenariesCatalogRow Require(MercenariesContentKind kind, int id) =>
                Find(kind, id) ?? throw new FormatException("Missing reference to " + kind + " " + id + ".");
            foreach (var row in Rows)
            {
                switch (row.Kind)
                {
                    case MercenariesContentKind.Unit:
                        if ((!row.Collectible && (row.Starter || row.Equipment.Count != 0 || row.CraftCost != 0))
                            || (row.Collectible && row.Role == MercenariesContentRole.Neutral))
                            throw new FormatException("Invalid collectible or starter unit " + row.Id + ".");
                        foreach (int id in row.Abilities)
                            if (Require(MercenariesContentKind.Ability, id).Owner != row.Id)
                                throw new FormatException("Ability ownership mismatch for unit " + row.Id + ".");
                        foreach (int id in row.Equipment)
                            if (Require(MercenariesContentKind.Equipment, id).Owner != row.Id)
                                throw new FormatException("Equipment ownership mismatch for unit " + row.Id + ".");
                        break;
                    case MercenariesContentKind.Ability:
                        if (!Require(MercenariesContentKind.Unit, row.Owner).Abilities.Contains(row.Id))
                            throw new FormatException("Unlisted owned ability " + row.Id + ".");
                        break;
                    case MercenariesContentKind.Equipment:
                        if (!Require(MercenariesContentKind.Unit, row.Owner).Equipment.Contains(row.Id))
                            throw new FormatException("Unlisted owned equipment " + row.Id + ".");
                        break;
                    case MercenariesContentKind.Encounter:
                        foreach (int id in row.Units) Require(MercenariesContentKind.Unit, id);
                        foreach (int id in row.Passives) Require(MercenariesContentKind.Passive, id);
                        break;
                    case MercenariesContentKind.Bounty:
                        if (!row.Encounters.Select(id => Require(MercenariesContentKind.Encounter, id)).ToArray().Any(e => e.Boss))
                            throw new FormatException("Bounty " + row.Id + " has no boss.");
                        foreach (int id in row.Treasures) Require(MercenariesContentKind.Treasure, id);
                        break;
                    case MercenariesContentKind.Task:
                        if (!Require(MercenariesContentKind.Unit, row.Owner).Collectible)
                            throw new FormatException("Personal tasks require a collectible owner.");
                        break;
                    case MercenariesContentKind.Team:
                        foreach (var member in row.Members)
                        {
                            if (!Require(MercenariesContentKind.Unit, member.Unit).Collectible)
                                throw new FormatException("A Fighting Pit team contains a non-collectible unit.");
                            if (member.Equipment != 0 && Require(MercenariesContentKind.Equipment, member.Equipment).Owner != member.Unit)
                                throw new FormatException("Fighting Pit equipment owner mismatch.");
                        }
                        break;
                }
            }
        }

        private static void RowAttributes(XElement element, params string[] extra) =>
            Attributes(element, new[] { "id", "origin", "fidelity", "review" }.Concat(extra).ToArray());

        private static void Attributes(XElement element, params string[] allowed)
        {
            if (element.Attributes().Any(attribute => attribute.IsNamespaceDeclaration || attribute.Name.Namespace != XNamespace.None
                || !allowed.Contains(attribute.Name.LocalName, StringComparer.Ordinal)))
                throw new FormatException("Unexpected attribute on " + element.Name + ".");
        }

        private static void ChildrenOnly(XElement element)
        {
            if (element.Nodes().Any(node => !(node is XElement) && (!(node is XText text) || node is XCData
                || !string.IsNullOrWhiteSpace(text.Value))))
                throw new FormatException("Unexpected content in " + element.Name + ".");
        }

        private static void ChildNames(XElement element, params string[] allowed)
        {
            ChildrenOnly(element);
            if (element.Elements().Any(child => child.Name.Namespace != XNamespace.None
                || !allowed.Contains(child.Name.LocalName, StringComparer.Ordinal)))
                throw new FormatException("Unexpected child in " + element.Name + ".");
        }

        private static int[] Refs(XElement element, string childName, int min, int max, bool allowDuplicates = false)
        {
            var ids = element.Elements(childName).Select(child => {
                Attributes(child, "ref"); ChildNames(child);
                return Int(child, "ref", 1);
            }).ToArray();
            if (ids.Length < min || ids.Length > max || (!allowDuplicates && ids.Distinct().Count() != ids.Length))
                throw new FormatException("Invalid reference list " + childName + " on " + element.Name + ".");
            return ids;
        }

        private static string Required(XElement element, string name)
        {
            string value = (string)element.Attribute(name);
            if (string.IsNullOrEmpty(value)) throw new FormatException("Missing " + name + " on " + element.Name + ".");
            return value;
        }

        private static string Token(XElement element, string name)
        {
            string value = Required(element, name);
            if (value.Length > 80 || value.Any(c => !(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z')
                && !(c >= '0' && c <= '9') && c != '-' && c != '_'))
                throw new FormatException("Invalid identifier " + name + ".");
            return value;
        }

        private static int Int(XElement element, string name, int min, int max = int.MaxValue)
        {
            if (!int.TryParse(Required(element, name), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)
                || value < min || value > max)
                throw new FormatException("Invalid integer " + name + ".");
            return value;
        }

        private static bool Bool(XElement element, string name)
        {
            string value = Required(element, name);
            if (value == "true") return true;
            if (value == "false") return false;
            throw new FormatException("Invalid boolean " + name + ".");
        }

        private static T EnumValue<T>(string value) where T : struct
        {
            foreach (string name in Enum.GetNames(typeof(T)))
                if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
                    return (T)Enum.Parse(typeof(T), name);
            throw new FormatException("Unknown " + typeof(T).Name + ": " + value + ".");
        }
    }
}
