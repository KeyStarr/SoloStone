using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using SoloStone.Mercenaries.Content;

internal static class Program
{
    private static int checks;
    private static string Header(string origin = "Synthetic") => " origin=\"" + origin + "\" fidelity=\"Implemented\" review=\"fixture-review\"";
    // All fixture numbers and effect names are synthetic, not client/card data.
    private static string Fixture()
    {
        string root = "<mercenaries schema=\"1\">";
        for (int id = 1; id <= 7; id++)
        {
            bool collectible = id <= 6;
            string active = collectible ? "true" : "false";
            root += $"<unit id=\"{id}\"{Header()} role=\"Fighter\" collectible=\"{active}\" starter=\"{active}\" attack=\"4\" health=\"20\" craftCost=\"{(collectible ? 100 : 0)}\"><ability ref=\"{id}\"/>"
                + (id == 1 ? "<equipment ref=\"1\"/>" : "") + "</unit>";
            root += $"<ability id=\"{id}\"{Header()} owner=\"{id}\" effect=\"hit\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"4\" cooldown=\"0\" amount=\"3\" secondary=\"0\"/></ability>";
        }
        root += $"<equipment id=\"1\"{Header()} owner=\"1\" effect=\"boost\" unlockLevel=\"5\"><rank level=\"1\" cost=\"0\" amount=\"2\" secondary=\"0\"/></equipment>"
            + $"<treasure id=\"1\"{Header()} effect=\"boost\"/>"
            + "<passive id=\"1\"" + Header().Replace("Implemented", "Approximation") + " effect=\"guard\"/>"
            + $"<encounter id=\"1\"{Header()} boss=\"true\"><unit ref=\"7\"/><unit ref=\"7\"/><passive ref=\"1\"/></encounter>"
            + $"<bounty id=\"1\"{Header()} heroic=\"false\"><encounter ref=\"1\"/><treasure ref=\"1\"/></bounty>"
            + $"<task id=\"1\"{Header()} owner=\"1\" effect=\"count-win\"/>"
            + $"<team id=\"1\"{Header()}>";
        for (int id = 1; id <= 6; id++)
            root += $"<member unit=\"{id}\" equipment=\"{(id == 1 ? 1 : 0)}\"/>";
        return root + "</team></mercenaries>";
    }

    private static MercenariesContentCatalog Read(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var catalog = MercenariesContentCatalog.Read(stream);
        if (!stream.CanRead) throw new Exception("Reader unexpectedly closed the caller's stream.");
        return catalog;
    }
    private static void Assert(bool result, string what)
    {
        if (!result) throw new Exception("FAILED: " + what);
        checks++;
    }
    private static void Reject(string xml, string what)
    {
        try { Read(xml); }
        catch (FormatException) { checks++; return; }
        catch (XmlException) { checks++; return; }
        throw new Exception("Accepted malformed manifest: " + what);
    }
    private static int Main()
    {
        string xml = Fixture();
        var catalog = Read(xml);
        Assert(catalog.Rows.Count == 21, "21 fixture rows");
        Assert(catalog.Find(MercenariesContentKind.Encounter, 1).Units.Count == 2, "repeat enemy slots allowed");
        Assert(catalog.Find(MercenariesContentKind.Unit, 1).CraftCost == 100, "explicit craft price");
        Assert(catalog.Find(MercenariesContentKind.Unit, 1).Equipment.Count == 1, "mode-local ID namespaces");
        var live = MercenariesContentAdmission.Evaluate(catalog, _ => true, (_, _) => true);
        Assert(live.Decisions.All(d => !d.Admitted), "synthetic denied even with positive review/effect callbacks");
        Assert(live.StarterIds.Count == 0 && live.BountyIds.Count == 0 && live.TeamIds.Count == 0, "no synthetic bootstrap or offers");
        var admitted = MercenariesContentAdmission.EvaluateSyntheticForTests(catalog, _ => true, (_, _) => true);
        Assert(admitted.Decisions.All(d => d.Admitted), "synthetic fixture explicitly admitted for test only");
        Assert(admitted.StarterIds.Count == 6 && admitted.BountyIds.Single() == 1 && admitted.TeamIds.Single() == 1, "admitted offers");
        Assert(admitted.Decision(MercenariesContentKind.Bounty, 1).FidelityWarnings.Single().Contains("Passive 1"), "passive approximation reaches bounty");
        Assert(admitted.Decision(MercenariesContentKind.Team, 1).FidelityWarnings.Count == 0, "PvE warning isolated");
        Assert(!admitted.IsAdmitted(MercenariesContentKind.Bounty, 999), "unknown ID fail closed");

        // Metadata assertions alone are insufficient, even for claimed original rows.
        var claimed = Read(xml.Replace("Synthetic", "Original"));
        var unreviewed = MercenariesContentAdmission.Evaluate(claimed, _ => false, (_, _) => true);
        Assert(unreviewed.Decisions.All(d => !d.Admitted), "unreviewed original claim denied");
        Assert(MercenariesContentAdmission.Evaluate(claimed, _ => true, (_, _) => true).Decisions.All(d => d.Admitted), "host attests actual rows");
        var publicClaim = Read(xml.Replace("Synthetic", "ReviewedPublicFacts"));
        Assert(MercenariesContentAdmission.Evaluate(publicClaim, _ => false, (_, _) => true).BountyIds.Count == 0, "unreviewed public-facts claim denied");
        var missing = MercenariesContentAdmission.EvaluateSyntheticForTests(catalog, _ => true, (kind, effect) => kind != MercenariesContentKind.Passive);
        Assert(!missing.IsAdmitted(MercenariesContentKind.Passive, 1) && !missing.IsAdmitted(MercenariesContentKind.Encounter, 1)
            && !missing.IsAdmitted(MercenariesContentKind.Bounty, 1), "missing passive blocks dependent encounter and bounty");
        Assert(missing.TeamIds.Single() == 1, "missing PvE passive does not block PvP team");
        missing = MercenariesContentAdmission.EvaluateSyntheticForTests(catalog, row => !(row.Kind == MercenariesContentKind.Ability && row.Id == 1), (_, _) => true);
        Assert(!missing.IsAdmitted(MercenariesContentKind.Unit, 1) && missing.StarterIds.Count == 5 && missing.TeamIds.Count == 0,
            "missing reviewed ability blocks unit, starter, and team");
        Assert(missing.BountyIds.Single() == 1, "isolated enemy encounter remains playable");
        var unsupported = Read(xml.Replace("Approximation", "Unsupported"));
        Assert(MercenariesContentAdmission.EvaluateSyntheticForTests(unsupported, _ => true, (_, _) => true).BountyIds.Count == 0, "unsupported passive blocks bounty");
        missing = MercenariesContentAdmission.EvaluateSyntheticForTests(catalog, _ => true, (kind, effect) => kind != MercenariesContentKind.Equipment);
        Assert(missing.TeamIds.Count == 0 && missing.StarterIds.Count == 5, "equipment is not silently dropped");
        missing = MercenariesContentAdmission.EvaluateSyntheticForTests(catalog, _ => true, (kind, effect) => kind != MercenariesContentKind.Treasure);
        Assert(missing.TeamIds.Count == 1 && missing.BountyIds.Count == 0, "missing treasure blocks only dependent bounty");

        Reject(xml.Replace("schema=\"1\"", "schema=\"2\""), "schema");
        Reject(xml.Replace("<unit id=\"2\"", "<unit id=\"1\""), "duplicate ID");
        Reject(xml.Replace("origin=\"Synthetic\"", "origin=\"Client\""), "client origin");
        Reject(xml.Replace("fidelity=\"Implemented\"", "fidelity=\"Exact\""), "unrecognized fidelity");
        Reject(xml.Replace("review=\"fixture-review\"", "review=\"../file\""), "path in review key");
        Reject(xml.Replace("id=\"1\"", "id=\"0\""), "zero IDs");
        Reject(xml.Replace("role=\"Fighter\"", "role=\"1\""), "numeric enum");
        Reject(xml.Replace("role=\"Fighter\"", "role=\"Neutral\""), "neutral collectible");
        Reject(xml.Replace("starter=\"true\"", "starter=\"1\""), "invalid boolean");
        Reject(xml.Replace("<ability ref=\"1\"/>", "<ability ref=\"99\"/>"), "missing ability");
        Reject(xml.Replace("<ability ref=\"1\"/>", "<ability ref=\"1\"/><ability ref=\"1\"/>"), "duplicate abilities");
        Reject(xml.Replace("owner=\"1\" effect=\"hit\"", "owner=\"2\" effect=\"hit\""), "wrong owner");
        Reject(xml.Replace("level=\"1\" cost", "level=\"2\" cost"), "rank gap");
        Reject(xml.Replace("level=\"1\" cost=\"0\"", "level=\"1\" cost=\"1\""), "paid first rank");
        Reject(xml.Replace("speed=\"4\"", "speed=\"-1\""), "negative speed");
        Reject(xml.Replace("health=\"20\"", "health=\"0\""), "zero health");
        Reject(xml.Replace("<passive ref=\"1\"/>", "<passive ref=\"2\"/>"), "unknown passive");
        Reject(xml.Replace("boss=\"true\"", "boss=\"false\""), "bounty without boss");
        Reject(xml.Replace("<treasure ref=\"1\"/>", "<treasure ref=\"99\"/>"), "unknown treasure");
        Reject(xml.Replace("owner=\"1\" effect=\"count-win\"", "owner=\"7\" effect=\"count-win\""), "enemy personal task");
        Reject(xml.Replace("<member unit=\"2\" equipment=\"0\"/>", "<member unit=\"7\" equipment=\"0\"/>"), "enemy in team");
        Reject(xml.Replace("<member unit=\"2\" equipment=\"0\"/>", "<member unit=\"1\" equipment=\"0\"/>"), "duplicate team member");
        Reject(xml.Replace("<member unit=\"2\" equipment=\"0\"/>", "<member unit=\"2\" equipment=\"1\"/>"), "wrong team equipment owner");
        Reject(xml.Replace("<member unit=\"6\" equipment=\"0\"/>", ""), "short team");
        Reject(xml.Replace("<ability ref=\"1\"/>", "<ability ref=\"1\"><payload/></ability>"), "nested payload");
        Reject(xml.Replace("<unit id=\"1\"", "<unit secret=\"text\" id=\"1\""), "unknown attribute");
        Reject(xml.Replace("<unit id=\"1\"", "<unit xmlns=\"urn:other\" id=\"1\""), "namespace");
        Reject(xml.Replace("</mercenaries>", "<![CDATA[hidden]]></mercenaries>"), "embedded payload");
        Reject(xml.Replace("<mercenaries schema=\"1\">", "<mercenaries schema=\"1\"><?include file?>"), "processing instruction");
        Reject("<!DOCTYPE mercenaries [<!ENTITY hidden 'text'>]>" + xml, "DTD");
        Assert(Read("<mercenaries schema=\"1\"/>").Rows.Count == 0, "empty catalog is valid but supplies no mode");
        Console.WriteLine("Mercenaries catalog checks: PASS (" + checks + ")");
        return 0;
    }
}
