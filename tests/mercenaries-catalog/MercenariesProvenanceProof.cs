using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using SoloStone.Mercenaries.Content;

internal static class MercenariesProvenanceProof
{
    internal static int ExtendedFields(string extendedFixture)
    {
        MercenariesContentCatalog Read(string xml)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            return MercenariesContentCatalog.Read(stream);
        }
        var baseline = Read(extendedFixture);
        int checks = 0;
        void Check(string original, string changed, MercenariesContentKind kind)
        {
            var mutated = Read(extendedFixture.Replace(original, changed));
            string first = MercenariesProvenanceLedger.Fingerprint(baseline.Find(kind, 1));
            string second = MercenariesProvenanceLedger.Fingerprint(mutated.Find(kind, 1));
            if (first == second) throw new Exception("Extended catalog field missing from provenance fingerprint: " + kind);
            checks++;
        }
        Check("tribe=\"Beast\"", "tribe=\"Demon\"", MercenariesContentKind.Unit);
        Check("school=\"Fire\"", "school=\"Frost\"", MercenariesContentKind.Ability);
        Check("condition=\"PriorAllyAction\"", "condition=\"Always\"", MercenariesContentKind.Ability);
        Check("hits=\"3\"", "hits=\"4\"", MercenariesContentKind.Ability);
        Check("tier=\"5\"", "tier=\"4\"", MercenariesContentKind.Team);
        Check("preferredLevel=\"30\"", "preferredLevel=\"29\"", MercenariesContentKind.Team);
        Check("rating=\"9000\"", "rating=\"9001\"", MercenariesContentKind.Team);
        Check("archetype=\"Mixed-role\"", "archetype=\"Hybrid\"", MercenariesContentKind.Team);
        Check("quota=\"6\"", "quota=\"7\"", MercenariesContentKind.Task);
        Check("coinReward=\"100\"", "coinReward=\"101\"", MercenariesContentKind.Task);
        return checks;
    }

    internal static int MoreFields(string extendedFixture)
    {
        MercenariesContentCatalog Read(string xml)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            return MercenariesContentCatalog.Read(stream);
        }
        var baseline = Read(extendedFixture);
        int checks = 0;
        void Check(string original, string changed, MercenariesContentKind kind)
        {
            var mutated = Read(extendedFixture.Replace(original, changed));
            if (MercenariesProvenanceLedger.Fingerprint(baseline.Find(kind, 1)) ==
                MercenariesProvenanceLedger.Fingerprint(mutated.Find(kind, 1)))
                throw new Exception("Extended catalog filter missing from provenance fingerprint: " + kind);
            checks++;
        }
        Check("conditionTribe=\"Beast\"", "conditionTribe=\"Demon\"", MercenariesContentKind.Ability);
        Check("conditionSchool=\"Fire\"", "conditionSchool=\"Holy\"", MercenariesContentKind.Ability);
        Check("prerequisiteTask=\"2\" ", "", MercenariesContentKind.Task);
        Check("bounty=\"1\" ", "", MercenariesContentKind.Task);
        Check("actor=\"1\" ", "", MercenariesContentKind.Task);
        Check("ability=\"1\" ", "", MercenariesContentKind.Task);
        Check("owner=\"7\" school=\"Shadow\"", "owner=\"0\" school=\"Shadow\"", MercenariesContentKind.Passive);
        Check("school=\"Shadow\"", "school=\"Nature\"", MercenariesContentKind.Passive);
        Check("amount=\"4\" secondary=\"3\"", "amount=\"8\" secondary=\"3\"", MercenariesContentKind.Passive);
        Check("amount=\"4\" secondary=\"3\"", "amount=\"4\" secondary=\"2\"", MercenariesContentKind.Passive);
        Check("school=\"Nature\" amount=\"7\"", "school=\"Fel\" amount=\"7\"", MercenariesContentKind.Treasure);
        Check("amount=\"7\" secondary=\"5\"", "amount=\"8\" secondary=\"5\"", MercenariesContentKind.Treasure);
        Check("amount=\"7\" secondary=\"5\"", "amount=\"7\" secondary=\"6\"", MercenariesContentKind.Treasure);
        return checks;
    }

    internal static int RouteFields(string routeFixture)
    {
        MercenariesContentCatalog Read(string xml)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            return MercenariesContentCatalog.Read(stream);
        }
        var baseline = Read(routeFixture);
        int checks = 0;
        void Check(string original, string changed, MercenariesContentKind kind, int id)
        {
            var mutated = Read(routeFixture.Replace(original, changed));
            if (MercenariesProvenanceLedger.Fingerprint(baseline.Find(kind, id)) ==
                MercenariesProvenanceLedger.Fingerprint(mutated.Find(kind, id)))
                throw new Exception("Route field missing from provenance fingerprint: " + kind);
            checks++;
        }
        Check("prerequisiteBounty=\"2\" ", "", MercenariesContentKind.Bounty, 1);
        Check("level=\"30\" combatRows", "level=\"29\" combatRows", MercenariesContentKind.Bounty, 1);
        Check("combatRows=\"4\"", "combatRows=\"5\"", MercenariesContentKind.Bounty, 1);
        Check("elite=\"true\"", "elite=\"false\"", MercenariesContentKind.Encounter, 2);
        return checks;
    }

    internal static int ScalingFields(string fixture)
    {
        MercenariesContentCatalog Read(string xml)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            return MercenariesContentCatalog.Read(stream);
        }
        var baseline = Read(fixture);
        int checks = 0;
        void Check(string original, string changed, MercenariesContentKind kind)
        {
            var mutated = Read(fixture.Replace(original, changed));
            if (MercenariesProvenanceLedger.Fingerprint(baseline.Find(kind, 1)) ==
                MercenariesProvenanceLedger.Fingerprint(mutated.Find(kind, 1)))
                throw new Exception("Scaling field missing from provenance fingerprint: " + kind);
            checks++;
        }
        Check("<stats level=\"30\" attack=\"33\" health=\"49\"/>", "<stats level=\"30\" attack=\"34\" health=\"49\"/>", MercenariesContentKind.Unit);
        Check("<stats level=\"30\" attack=\"33\" health=\"49\"/>", "<stats level=\"30\" attack=\"33\" health=\"50\"/>", MercenariesContentKind.Unit);
        Check("level=\"16\" abilityRank", "level=\"17\" abilityRank", MercenariesContentKind.Encounter);
        Check("abilityRank=\"3\"", "abilityRank=\"4\"", MercenariesContentKind.Encounter);
        Check("summonUnit=\"7\"", "summonUnit=\"8\"", MercenariesContentKind.Ability);
        return checks;
    }

    internal static int Run(string fixture)
    {
        int checks = 0;
        void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("Mercenaries provenance: " + what);
            checks++;
        }
        void Reject(Action action, string what)
        {
            try { action(); }
            catch (FormatException) { checks++; return; }
            catch (XmlException) { checks++; return; }
            throw new Exception("Mercenaries provenance unexpectedly accepted " + what);
        }
        MercenariesContentCatalog Read(string xml)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            return MercenariesContentCatalog.Read(stream);
        }
        XElement Review(MercenariesContentCatalog catalog) => new XElement("mercenariesReview",
            new XAttribute("schema", "1"), catalog.Rows.Select(r => new XElement("row",
                new XAttribute("kind", r.Kind), new XAttribute("id", r.Id),
                new XAttribute("digest", MercenariesProvenanceLedger.Fingerprint(r)),
                new XAttribute("evidence", "synthetic-review-only"))));
        MercenariesProvenanceLedger Ledger(string text, string pin = null)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            using var stream = new MemoryStream(bytes);
            var result = MercenariesProvenanceLedger.Read(stream, pin ?? MercenariesProvenanceLedger.Hash(bytes));
            if (!stream.CanRead) throw new Exception("Review stream unexpectedly closed.");
            return result;
        }

        // No actual authored or historical rows; labels deliberately impersonate
        // origins to exercise the verifier's independent review boundary.
        var originalFixture = fixture.Replace("Synthetic", "Original");
        var catalog = Read(originalFixture);
        var review = Review(catalog);
        var ledger = Ledger(review.ToString());
        Check(ledger.Count == catalog.Rows.Count && catalog.Rows.All(ledger.IsApproved), "pinned exact reviewed values");
        Check(Ledger("\n" + review + "\n").Count == ledger.Count, "reviewed ledger with pinned surrounding whitespace");
        Check(MercenariesContentAdmission.Evaluate(catalog, ledger.IsApproved, (_, _) => true).Decisions.All(d => d.Admitted),
            "pinned reviews plug into dependency admission");

        var changed = Read(originalFixture.Replace("health=\"20\"", "health=\"21\""));
        Check(!ledger.IsApproved(changed.Find(MercenariesContentKind.Unit, 1)), "changed health denied");
        changed = Read(originalFixture.Replace("amount=\"3\"", "amount=\"4\""));
        Check(!ledger.IsApproved(changed.Find(MercenariesContentKind.Ability, 1)), "changed rank amount denied");
        Check(MercenariesContentAdmission.Evaluate(changed, ledger.IsApproved, (_, _) => true).StarterIds.Count == 0,
            "changed abilities block containing units");
        changed = Read(originalFixture.Replace("fixture-review", "forged-review"));
        Check(changed.Rows.All(r => !ledger.IsApproved(r)), "review key change denied");
        changed = Read(originalFixture.Replace("Original", "ReviewedPublicFacts"));
        Check(changed.Rows.All(r => !ledger.IsApproved(r)), "origin change denied");
        changed = Read(originalFixture.Replace("Approximation", "Unsupported"));
        Check(!ledger.IsApproved(changed.Find(MercenariesContentKind.Passive, 1)), "unsupported denied");
        changed = Read(originalFixture.Replace("<member unit=\"1\" equipment=\"1\"/><member unit=\"2\" equipment=\"0\"/>",
                                               "<member unit=\"2\" equipment=\"0\"/><member unit=\"1\" equipment=\"1\"/>"));
        Check(!ledger.IsApproved(changed.Find(MercenariesContentKind.Team, 1)), "ordered teams pinned");
        changed = Read(originalFixture.Replace("attack=\"4\" health=\"20\"", " health=\"20\" attack=\"4\" "));
        Check(changed.Rows.All(ledger.IsApproved), "format-only manifest change does not change reviewed semantics");

        var empty = Ledger("<mercenariesReview schema=\"1\"/>");
        Check(!catalog.Rows.Any(empty.IsApproved), "empty review allowlist denies all");
        Check(!Ledger(Review(Read(fixture)).ToString()).IsApproved(Read(fixture).Rows[0]),
            "synthetic never live-approved even with matching digest");
        Check(!ledger.IsApproved(null), "null denied");
        Reject(() => Ledger(review.ToString(), new string('0', 64)), "mismatched trusted digest");
        Reject(() => Ledger(review.ToString(), "not-a-hash"), "invalid trusted digest");
        string trusted = MercenariesProvenanceLedger.Hash(Encoding.UTF8.GetBytes(review.ToString()));
        Reject(() => Ledger(review.ToString() + "\n", trusted), "edited ledger bytes");
        Reject(() => Ledger(review.ToString().Replace("mercenariesReview", "mercenariesReviewCandidates")), "inventory is not approval");
        Reject(() => Ledger(review.ToString().Replace("schema=\"1\"", "schema=\"2\"")), "unknown schema");
        Reject(() => Ledger(review.ToString().Replace("evidence=\"synthetic-review-only\"", "evidence=\"../private\"")), "path in review evidence");
        Reject(() => Ledger(review.ToString().Replace("kind=\"Unit\"", "kind=\"0\"")), "numeric enum");
        Reject(() => Ledger(review.ToString().Replace("kind=\"Unit\"", "kind=\"Unknown\"")), "unknown kind");
        Reject(() => Ledger(review.ToString().Replace("id=\"1\"", "id=\"0\"")), "non-positive ID");
        Reject(() => Ledger(review.ToString().Replace("digest=\"", "digest=\"x")), "malformed digest");
        Reject(() => Ledger(review.ToString().Replace("evidence=", "unexpected=")), "missing or unknown attribute");
        Reject(() => Ledger(new XElement("mercenariesReview", new XAttribute("schema", "1"),
            review.Elements().First(), review.Elements().First()).ToString()), "duplicate reviewed identity");
        Reject(() => Ledger(review.ToString().Replace("</mercenariesReview>", "<?unsafe path?></mercenariesReview>")), "processing instruction");
        Reject(() => Ledger("<!DOCTYPE mercenariesReview [<!ENTITY test 'ignored'>]>" + review), "external entity/DTD");
        Reject(() => Ledger(review.ToString().Replace("</mercenariesReview>", "<![CDATA[payload]]></mercenariesReview>")), "CDATA");
        Reject(() => Ledger("<mercenariesReview xmlns=\"urn:fixture\" schema=\"1\"/>"), "namespace");
        Reject(() => Ledger("<mercenariesReview schema=\"1\">" + new string(' ', 4_000_001) + "</mercenariesReview>"), "oversized input");
        return checks;
    }
}
