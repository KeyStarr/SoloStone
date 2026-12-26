using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using SoloStone.Mercenaries.Content;

namespace SoloStone.Mercenaries.Village
{
    // Private, independently reviewed local rules only. Do not infer missing
    // prices, reward amounts, portrait IDs or costs from the game or manifest.
    // The host must receive the exact approved file digest independently of the
    // file itself. This pins every value, including explicitly local portrait IDs.
    internal static class MercenariesVillageRulesReader
    {
        private const int MaximumBytes = 1000000, MaximumRows = 10000;

        internal static MercenariesVillageCatalog Read(Stream source, string independentlyTrustedSha256,
            MercenariesContentAdmission admission, MercenariesProgressionCatalog progression)
        {
            if (source == null || admission == null || progression == null) throw new ArgumentNullException();
            if (independentlyTrustedSha256 == null || independentlyTrustedSha256.Length != 64
                || independentlyTrustedSha256.Any(c => !Uri.IsHexDigit(c)))
                throw new FormatException("An independent Village rules digest is required.");
            using (var bytes = new MemoryStream())
            {
                byte[] chunk = new byte[8192]; int count;
                while ((count = source.Read(chunk, 0, chunk.Length)) > 0)
                {
                    if (bytes.Length + count > MaximumBytes) throw new FormatException("Village rules are too large.");
                    bytes.Write(chunk, 0, count);
                }
                using (var hash = SHA256.Create())
                {
                    var digest = BitConverter.ToString(hash.ComputeHash(bytes.ToArray())).Replace("-", "");
                    if (!string.Equals(digest, independentlyTrustedSha256, StringComparison.OrdinalIgnoreCase))
                        throw new FormatException("Village rules do not match the independently approved digest.");
                }
                bytes.Position = 0;
                using (var reader = XmlReader.Create(bytes, new XmlReaderSettings {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaximumBytes,
                    IgnoreComments = true, IgnoreProcessingInstructions = false, CloseInput = false }))
                {
                    var document = XDocument.Load(reader);
                    var root = document.Root;
                    if (root == null || root.Name != "mercenariesVillage" || document.Nodes().Any(n => n != root))
                        throw new FormatException("Invalid Village rules document.");
                    Attributes(root, "schema", "starterSupplies", "starterPacks", "packSlots", "bonusCardWeight",
                        "bonusPortraitWeight", "mythicBuilding", "mythicBuildingRank");
                    if (Value(root, "schema") != "1") throw new FormatException("Unsupported Village rules schema.");
                    TextOnlyWhitespace(root);
                    var elements = root.Elements().ToArray();
                    if (elements.Length > MaximumRows) throw new FormatException("Too many Village rules.");
                    var units = new List<MercenariesVillageUnit>();
                    var offers = new List<MercenariesVillageOffer>();
                    var buildings = new List<MercenariesVillageBuilding>();
                    var mythic = new List<MercenariesMythicDefinition>();
                    var rewards = new List<MercenariesVillageBountyReward>();
                    foreach (var row in elements)
                    {
                        if (row.Name.Namespace != XNamespace.None) throw new FormatException("Unknown Village rule namespace.");
                        TextOnlyWhitespace(row);
                        switch (row.Name.LocalName)
                        {
                            case "unit":
                            {
                                Attributes(row, "id", "weight", "coins", "duplicateCoins", "coinsPerRenown");
                                int id = Int(row, "id"); RequireUnit(admission, id);
                                var portraits = Children(row, "portrait", "id").Select(x => Int(x, "id")).ToArray();
                                units.Add(new MercenariesVillageUnit(id, Int(row, "weight"), Num(row, "coins"),
                                    Num(row, "duplicateCoins"), Int(row, "coinsPerRenown"), portraits));
                                break;
                            }
                            case "offer":
                            {
                                Attributes(row, "id", "kind", "currency", "cost", "amount", "mercenary", "portrait");
                                Empty(row);
                                int mercenary = Int(row, "mercenary");
                                if (mercenary != 0) RequireUnit(admission, mercenary);
                                offers.Add(new MercenariesVillageOffer(Int(row, "id"), ValueEnum<MercenariesVillageOfferKind>(row, "kind"),
                                    ValueEnum<MercenariesVillageCurrency>(row, "currency"), Num(row, "cost"), Num(row, "amount"),
                                    mercenary, Int(row, "portrait")));
                                break;
                            }
                            case "building":
                            {
                                Attributes(row, "id", "requiredBounty");
                                int bounty = Int(row, "requiredBounty");
                                if (bounty != 0) Require(admission, MercenariesContentKind.Bounty, bounty);
                                buildings.Add(new MercenariesVillageBuilding(Int(row, "id"), bounty,
                                    Children(row, "rank", "cost").Select(x => Num(x, "cost")).ToArray()));
                                break;
                            }
                            case "mythic":
                            {
                                Attributes(row, "mercenary", "kind", "item");
                                int mercenary = Int(row, "mercenary"), item = Int(row, "item");
                                RequireUnit(admission, mercenary);
                                var kind = ValueEnum<MercenariesMythicKind>(row, "kind");
                                var dataKind = kind == MercenariesMythicKind.Ability ? MercenariesContentKind.Ability
                                    : MercenariesContentKind.Equipment;
                                Require(admission, dataKind, item);
                                if (admission.Catalog.Find(dataKind, item).Owner != mercenary)
                                    throw new FormatException("Mythic item does not belong to the admitted unit.");
                                mythic.Add(new MercenariesMythicDefinition(mercenary, kind, item,
                                    Children(row, "rank", "cost").Select(x => Num(x, "cost")).ToArray()));
                                break;
                            }
                            case "bounty":
                            {
                                Attributes(row, "id", "supplies", "packs", "renown"); Empty(row);
                                int id = Int(row, "id"); Require(admission, MercenariesContentKind.Bounty, id);
                                rewards.Add(new MercenariesVillageBountyReward(id, Num(row, "supplies"), Num(row, "packs"), Num(row, "renown")));
                                break;
                            }
                            default: throw new FormatException("Unknown Village rule.");
                        }
                    }
                    if (admission.StarterIds.Any(id => !units.Any(x => x.Id == id)))
                        throw new FormatException("Village rules must cover all admitted starters.");
                    return new MercenariesVillageCatalog(progression, units, offers, buildings, mythic, rewards,
                        Num(root, "starterSupplies"), Num(root, "starterPacks"), Int(root, "packSlots"), Int(root, "bonusCardWeight"),
                        Int(root, "bonusPortraitWeight"), Int(root, "mythicBuilding"), Int(root, "mythicBuildingRank"));
                }
            }
        }
        private static void Require(MercenariesContentAdmission admission, MercenariesContentKind kind, int id)
        {
            if (!admission.IsAdmitted(kind, id)) throw new FormatException("Village references unavailable Mercenaries content.");
        }
        private static void RequireUnit(MercenariesContentAdmission admission, int id)
        {
            Require(admission, MercenariesContentKind.Unit, id);
            if (!admission.Catalog.Find(MercenariesContentKind.Unit, id).Collectible)
                throw new FormatException("Village reward unit is not collectible.");
        }
        private static void Attributes(XElement element, params string[] expected)
        {
            var attrs = element.Attributes().ToArray();
            if (attrs.Length != expected.Length || attrs.Any(a => a.IsNamespaceDeclaration || a.Name.Namespace != XNamespace.None
                || !expected.Contains(a.Name.LocalName, StringComparer.Ordinal)))
                throw new FormatException("Unexpected or missing Village rule attribute.");
        }
        private static void TextOnlyWhitespace(XElement element)
        {
            if (element.Nodes().Any(n => !(n is XElement) && (!(n is XText text) || n is XCData || !string.IsNullOrWhiteSpace(text.Value))))
                throw new FormatException("Unexpected Village rule content.");
        }
        private static void Empty(XElement element)
        {
            if (element.Nodes().Any()) throw new FormatException("Unexpected Village rule children.");
        }
        private static IEnumerable<XElement> Children(XElement parent, string name, string attribute)
        {
            foreach (var child in parent.Elements())
            {
                if (child.Name != name) throw new FormatException("Unexpected Village rule child.");
                Attributes(child, attribute); Empty(child); yield return child;
            }
        }
        private static string Value(XElement e, string name) => (string)e.Attribute(name);
        private static long Num(XElement e, string name)
        {
            if (!long.TryParse(Value(e, name), NumberStyles.None, CultureInfo.InvariantCulture, out long n))
                throw new FormatException("Invalid Village numeric attribute.");
            return n;
        }
        private static int Int(XElement e, string name)
        {
            if (!int.TryParse(Value(e, name), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                throw new FormatException("Invalid Village integer attribute.");
            return n;
        }
        private static T ValueEnum<T>(XElement e, string name) where T : struct
        {
            var v = Value(e, name);
            if (!Enum.GetNames(typeof(T)).Contains(v, StringComparer.Ordinal)) throw new FormatException("Invalid Village rule option.");
            return (T)Enum.Parse(typeof(T), v);
        }
    }
}
