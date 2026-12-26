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
        Assert(Read("\n" + xml + "\n").Rows.Count == 21, "whitespace around manifest is harmless");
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
        // Optional extension fields do not require invented values in old manifests.
        Assert(catalog.Find(MercenariesContentKind.Unit, 1).Tribe == null, "old unit tribe is unspecified");
        var oldAbility = catalog.Find(MercenariesContentKind.Ability, 1);
        Assert(oldAbility.School == null && oldAbility.Condition == null && oldAbility.Hits == 1, "old ability defaults");
        var oldTeam = catalog.Find(MercenariesContentKind.Team, 1);
        Assert(oldTeam.Tier == 0 && oldTeam.PreferredLevel == 0 && oldTeam.Rating == 0 && oldTeam.Archetype == null, "old team defaults");
        var oldTask = catalog.Find(MercenariesContentKind.Task, 1);
        Assert(oldTask.Quota == 0 && oldTask.CoinReward == 0, "old task has no runtime quota");
        string extended = xml.Replace("role=\"Fighter\"", "role=\"Fighter\" tribe=\"Beast\"")
            .Replace("effect=\"hit\"", "effect=\"hit\" school=\"Fire\" condition=\"PriorAllyAction\" hits=\"3\"")
            .Replace("<team id=\"1\"", "<team id=\"1\" tier=\"5\" preferredLevel=\"30\" rating=\"9000\" archetype=\"Mixed-role\"")
            .Replace("effect=\"count-win\"", "effect=\"count-win\" quota=\"6\" coinReward=\"100\"");
        var newCatalog = Read(extended);
        Assert(newCatalog.Find(MercenariesContentKind.Unit, 1).Tribe == "Beast", "explicit tribe");
        var ability = newCatalog.Find(MercenariesContentKind.Ability, 1);
        Assert(ability.School == "Fire" && ability.Condition == "PriorAllyAction" && ability.Hits == 3, "explicit ability metadata");
        var team = newCatalog.Find(MercenariesContentKind.Team, 1);
        Assert(team.Tier == 5 && team.PreferredLevel == 30 && team.Rating == 9000 && team.Archetype == "Mixed-role", "explicit team metadata");
        var task = newCatalog.Find(MercenariesContentKind.Task, 1);
        Assert(task.Quota == 6 && task.CoinReward == 100, "explicit task rules");
        Reject(extended.Replace("tribe=\"Beast\"", "tribe=\"../path\""), "invalid tribe token");
        Reject(extended.Replace("school=\"Fire\"", "school=\"\""), "empty school");
        Reject(extended.Replace("condition=\"PriorAllyAction\"", "condition=\"two words\""), "invalid condition token");
        Reject(extended.Replace("hits=\"3\"", "hits=\"0\""), "zero hits");
        Reject(extended.Replace("hits=\"3\"", "hits=\"17\""), "too many hits");
        Reject(extended.Replace("tier=\"5\"", "tier=\"6\""), "tier range");
        Reject(extended.Replace("preferredLevel=\"30\"", "preferredLevel=\"31\""), "level range");
        Reject(extended.Replace("rating=\"9000\"", "rating=\"-1\""), "negative rating");
        Reject(extended.Replace("archetype=\"Mixed-role\"", "archetype=\"../path\""), "invalid archetype token");
        Reject(extended.Replace("quota=\"6\"", "quota=\"0\""), "explicit zero quota");
        Reject(extended.Replace("coinReward=\"100\"", "coinReward=\"-1\""), "negative task reward");
        Reject(extended.Replace("quota=\"6\" ", ""), "paid task without quota");
        Reject(xml.Replace("<passive id=\"1\"", "<passive id=\"1\" hits=\"3\""), "kind-specific optional attributes");
        checks += MercenariesProvenanceProof.Run(xml);
        checks += MercenariesProvenanceProof.ExtendedFields(extended);
        string extra = extended.Replace("condition=\"PriorAllyAction\"", "condition=\"PriorAllyAction\" conditionTribe=\"Beast\" conditionSchool=\"Fire\"")
            .Replace("<task id=\"1\"", "<task id=\"1\" prerequisiteTask=\"2\" bounty=\"1\" actor=\"1\" ability=\"1\"")
            .Replace("</mercenaries>", "<task id=\"2\"" + Header() + " owner=\"1\" effect=\"count-win\" quota=\"1\"/></mercenaries>")
            .Replace("<passive id=\"1\"", "<passive id=\"1\" owner=\"7\" school=\"Shadow\" amount=\"4\" secondary=\"3\"")
            .Replace("<treasure id=\"1\"", "<treasure id=\"1\" school=\"Nature\" amount=\"7\" secondary=\"5\"");
        var extraCatalog = Read(extra);
        var extraAbility = extraCatalog.Find(MercenariesContentKind.Ability, 1);
        Assert(extraAbility.ConditionTribe == "Beast" && extraAbility.ConditionSchool == "Fire", "explicit condition filters");
        Assert(oldAbility.ConditionTribe == null && oldAbility.ConditionSchool == null, "old condition filters unspecified");
        var extraTask = extraCatalog.Find(MercenariesContentKind.Task, 1);
        Assert(extraTask.PrerequisiteTask == 2 && extraTask.Bounty == 1 && extraTask.Actor == 1 && extraTask.Ability == 1, "explicit task filters and prerequisite");
        Assert(oldTask.PrerequisiteTask == 0 && oldTask.Bounty == 0 && oldTask.Actor == 0 && oldTask.Ability == 0, "old task filters unspecified");
        var extraPassive = extraCatalog.Find(MercenariesContentKind.Passive, 1);
        Assert(extraPassive.Owner == 7 && extraPassive.Amount == 4 && extraPassive.Secondary == 3 && extraPassive.School == "Shadow", "explicit owned passive");
        var extraTreasure = extraCatalog.Find(MercenariesContentKind.Treasure, 1);
        Assert(extraTreasure.Amount == 7 && extraTreasure.Secondary == 5 && extraTreasure.School == "Nature" && extraTreasure.Owner == 0, "explicit treasure scalars");
        var originalPassive = catalog.Find(MercenariesContentKind.Passive, 1);
        Assert(originalPassive.Owner == 0 && originalPassive.Amount == 0 && originalPassive.Secondary == 0 && originalPassive.School == null, "old passive defaults");
        var blockedPrerequisite = MercenariesContentAdmission.EvaluateSyntheticForTests(extraCatalog,
            row => row.Kind != MercenariesContentKind.Task || row.Id != 2, (_, _) => true);
        Assert(!blockedPrerequisite.IsAdmitted(MercenariesContentKind.Task, 1) && blockedPrerequisite.TeamIds.Count == 1, "missing prerequisite review denies task");
        var blockedBounty = MercenariesContentAdmission.EvaluateSyntheticForTests(extraCatalog,
            row => row.Kind != MercenariesContentKind.Bounty, (_, _) => true);
        Assert(!blockedBounty.IsAdmitted(MercenariesContentKind.Task, 1) && blockedBounty.IsAdmitted(MercenariesContentKind.Task, 2), "missing bounty review denies only filtered task");
        Reject(extra.Replace("conditionTribe=\"Beast\"", "conditionTribe=\"/path\""), "invalid condition tribe");
        Reject(extra.Replace("conditionSchool=\"Fire\"", "conditionSchool=\"two words\""), "invalid condition school");
        Reject(extra.Replace("prerequisiteTask=\"2\"", "prerequisiteTask=\"1\""), "self prerequisite");
        Reject(extra.Replace("<task id=\"2\"", "<task id=\"2\" prerequisiteTask=\"1\""), "cyclic task chain");
        Reject(extra.Replace("<task id=\"2\"" + Header() + " owner=\"1\"", "<task id=\"2\"" + Header() + " owner=\"2\""), "different prerequisite owner");
        Reject(extra.Replace("prerequisiteTask=\"2\"", "prerequisiteTask=\"999\""), "missing task prerequisite");
        Reject(extra.Replace("bounty=\"1\"", "bounty=\"999\""), "missing bounty filter");
        Reject(extra.Replace("actor=\"1\"", "actor=\"7\""), "enemy actor filter");
        Reject(extra.Replace("ability=\"1\"", "ability=\"2\""), "ability does not belong to actor");
        Reject(extra.Replace("actor=\"1\" ability=\"1\"", "ability=\"2\""), "ability does not belong to owner");
        Reject(extra.Replace("owner=\"7\" school=\"Shadow\"", "owner=\"6\" school=\"Shadow\""), "passive owner absent from encounter");
        Reject(extra.Replace("owner=\"7\" school=\"Shadow\"", "owner=\"999\" school=\"Shadow\""), "missing passive owner");
        Reject(extra.Replace("school=\"Shadow\" amount=\"4\"", "school=\"Shadow\" amount=\"-1\""), "negative passive amount");
        Reject(extra.Replace("secondary=\"5\"", "secondary=\"100001\""), "treasure scalar range");
        Reject(extra.Replace("<treasure id=\"1\"", "<treasure id=\"1\" owner=\"1\""), "treasure is run-scoped, no passive owner");
        checks += MercenariesProvenanceProof.MoreFields(extra);
        string route = xml.Replace("<bounty id=\"1\"", "<bounty id=\"1\" prerequisiteBounty=\"2\" level=\"30\" combatRows=\"4\"")
            .Replace("<encounter ref=\"1\"/><treasure", "<encounter ref=\"1\"/><encounter ref=\"2\"/><treasure")
            .Replace("</mercenaries>", "<bounty id=\"2\"" + Header() + " heroic=\"false\"><encounter ref=\"1\"/></bounty>"
                + "<encounter id=\"2\"" + Header() + " boss=\"false\" elite=\"true\"><unit ref=\"7\"/></encounter></mercenaries>");
        var routeCatalog = Read(route);
        var routed = routeCatalog.Find(MercenariesContentKind.Bounty, 1);
        Assert(routed.PrerequisiteBounty == 2 && routed.Level == 30 && routed.CombatRows == 4, "explicit bounty route and prerequisite");
        Assert(routeCatalog.Find(MercenariesContentKind.Encounter, 2).Elite, "explicit elite");
        var legacyBounty = catalog.Find(MercenariesContentKind.Bounty, 1);
        Assert(legacyBounty.PrerequisiteBounty == 0 && legacyBounty.Level == 1 && legacyBounty.CombatRows == 0, "legacy bounty defaults");
        Assert(!catalog.Find(MercenariesContentKind.Encounter, 1).Elite, "legacy encounter defaults normal");
        var missingRoute = MercenariesContentAdmission.EvaluateSyntheticForTests(routeCatalog,
            row => row.Kind != MercenariesContentKind.Bounty || row.Id != 2, (_, _) => true);
        Assert(!missingRoute.IsAdmitted(MercenariesContentKind.Bounty, 1) && missingRoute.TeamIds.Count == 1, "bounty dependency admission");
        Reject(route.Replace("prerequisiteBounty=\"2\"", "prerequisiteBounty=\"1\""), "self prerequisite bounty");
        Reject(route.Replace("<bounty id=\"2\"", "<bounty id=\"2\" prerequisiteBounty=\"1\""), "cyclic bounty prerequisite");
        Reject(route.Replace("prerequisiteBounty=\"2\"", "prerequisiteBounty=\"999\""), "missing prerequisite bounty");
        Reject(route.Replace("level=\"30\" combatRows", "level=\"0\" combatRows"), "bounty level zero");
        Reject(route.Replace("level=\"30\" combatRows", "level=\"31\" combatRows"), "bounty level upper bound");
        Reject(route.Replace("combatRows=\"4\"", "combatRows=\"1\""), "too few combat rows");
        Reject(route.Replace("combatRows=\"4\"", "combatRows=\"31\""), "too many combat rows");
        Reject(route.Replace("boss=\"false\" elite=\"true\"", "boss=\"true\" elite=\"true\""), "boss cannot be elite");
        Reject(route.Replace("elite=\"true\"", "elite=\"yes\""), "strict elite boolean");
        checks += MercenariesProvenanceProof.RouteFields(route);
        string curve = string.Concat(Enumerable.Range(1, 30).Select(level =>
            $"<stats level=\"{level}\" attack=\"{level + 3}\" health=\"{level + 19}\"/>"));
        string scaling = xml.Replace("<ability ref=\"1\"/>", "<ability ref=\"1\"/>" + curve)
            .Replace("<encounter id=\"1\"", "<encounter id=\"1\" level=\"16\" abilityRank=\"3\"")
            .Replace("owner=\"1\" effect=\"hit\"", "owner=\"1\" effect=\"summon\" summonUnit=\"7\"")
            .Replace("</mercenaries>", "<unit id=\"8\"" + Header() + " role=\"Fighter\" collectible=\"false\" starter=\"false\" attack=\"1\" health=\"1\" craftCost=\"0\"><ability ref=\"8\"/></unit>"
                + "<ability id=\"8\"" + Header() + " owner=\"8\" effect=\"hit\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"4\" cooldown=\"0\" amount=\"1\" secondary=\"0\"/></ability></mercenaries>");
        var scalingCatalog = Read(scaling);
        var scaled = scalingCatalog.Find(MercenariesContentKind.Unit, 1);
        Assert(scaled.LevelStats.Count == 30 && scaled.LevelStats[29].Level == 30 && scaled.LevelStats[29].Attack == 33 && scaled.LevelStats[29].Health == 49, "complete reviewed curve");
        Assert(catalog.Find(MercenariesContentKind.Unit, 1).LevelStats.Count == 0, "legacy unit no fabricated curve");
        var scaledEncounter = scalingCatalog.Find(MercenariesContentKind.Encounter, 1);
        Assert(scaledEncounter.Level == 16 && scaledEncounter.AbilityRank == 3, "explicit encounter scaling");
        var legacyEncounter = catalog.Find(MercenariesContentKind.Encounter, 1);
        Assert(legacyEncounter.Level == 0 && legacyEncounter.AbilityRank == 0, "legacy encounter scaling omitted");
        Assert(scalingCatalog.Find(MercenariesContentKind.Ability, 1).SummonUnit == 7 && oldAbility.SummonUnit == 0, "explicit summon unit");
        var missingSummon = MercenariesContentAdmission.EvaluateSyntheticForTests(scalingCatalog,
            row => row.Kind != MercenariesContentKind.Unit || row.Id != 7, (_, _) => true);
        Assert(!missingSummon.IsAdmitted(MercenariesContentKind.Ability, 1) && !missingSummon.IsAdmitted(MercenariesContentKind.Unit, 1), "unreviewed summon blocks ability and owning unit");
        Assert(MercenariesContentAdmission.EvaluateSyntheticForTests(scalingCatalog, _ => true, (_, _) => true).Decisions.All(d => d.Admitted), "valid summon graph");
        Reject(scaling.Replace("<stats level=\"30\" attack=\"33\" health=\"49\"/>", ""), "partial growth curve");
        Reject(scaling.Replace("<stats level=\"2\"", "<stats level=\"1\""), "duplicate growth level");
        Reject(scaling.Replace("<stats level=\"2\"", "<stats level=\"31\""), "growth level bound");
        Reject(scaling.Replace("<stats level=\"1\" attack=\"4\"", "<stats level=\"1\" attack=\"5\""), "base growth anchor mismatch");
        Reject(scaling.Replace("<stats level=\"2\" attack=\"5\"", "<stats level=\"2\" attack=\"-1\""), "negative growth attack");
        Reject(scaling.Replace("<stats level=\"2\" attack=\"5\" health=\"21\"", "<stats level=\"2\" attack=\"5\" health=\"0\""), "zero growth health");
        Reject(scaling.Replace("level=\"16\" abilityRank", "level=\"0\" abilityRank"), "encounter level zero");
        Reject(scaling.Replace("level=\"16\" abilityRank", "level=\"31\" abilityRank"), "encounter level upper bound");
        Reject(scaling.Replace("abilityRank=\"3\"", "abilityRank=\"6\""), "encounter ability rank bound");
        Reject(scaling.Replace("summonUnit=\"7\" ", ""), "missing summon unit");
        Reject(scaling.Replace("summonUnit=\"7\"", "summonUnit=\"999\""), "unknown summon unit");
        Reject(scaling.Replace("summonUnit=\"7\"", "summonUnit=\"2\""), "collectible summon unit denied");
        Reject(scaling.Replace("effect=\"summon\" summonUnit", "effect=\"hit\" summonUnit"), "summon unit on non-summon effect");
        Reject(scaling.Replace("owner=\"7\" effect=\"hit\"", "owner=\"7\" effect=\"summon\" summonUnit=\"7\""), "self summon cycle");
        Reject(scaling.Replace("owner=\"7\" effect=\"hit\"", "owner=\"7\" effect=\"summon\" summonUnit=\"8\"")
            .Replace("owner=\"8\" effect=\"hit\"", "owner=\"8\" effect=\"summon\" summonUnit=\"7\""), "mutual summon cycle");
        string longChain = "<mercenaries schema=\"1\">" + string.Concat(Enumerable.Range(1, 33).Select(id =>
            $"<unit id=\"{id}\"{Header()} role=\"Fighter\" collectible=\"false\" starter=\"false\" attack=\"1\" health=\"1\" craftCost=\"0\"><ability ref=\"{id}\"/></unit>"
            + $"<ability id=\"{id}\"{Header()} owner=\"{id}\" unlockLevel=\"1\" "
            + (id < 33 ? $"effect=\"summon\" summonUnit=\"{id + 1}\"" : "effect=\"hit\"")
            + "><rank level=\"1\" cost=\"0\" speed=\"1\" cooldown=\"0\" amount=\"1\" secondary=\"0\"/></ability>"))
            + "</mercenaries>";
        Reject(longChain, "summon graph depth bound");
        checks += MercenariesProvenanceProof.ScalingFields(scaling);
        const string reviewedName = "Клинок γ é 𐐷";
        string named = xml.Replace("review=\"fixture-review\"", "review=\"fixture-review\" name=\"" + reviewedName + "\"");
        var namedCatalog = Read(named);
        Assert(namedCatalog.Rows.All(row => row.Name == reviewedName), "printable Unicode name on every kind");
        Assert(catalog.Rows.All(row => row.Name == null), "missing name remains unspecified");
        Assert(Read(named.Replace(reviewedName, new string('a', 80))).Rows.All(row => row.Name.Length == 80), "80 character name accepted");
        Assert(Read(named.Replace(reviewedName, string.Concat(Enumerable.Repeat("𐐷", 80)))).Rows.All(row => row.Name.Length == 160), "supplementary Unicode scalars count once");
        Reject(named.Replace(reviewedName, ""), "empty name rejected");
        Reject(named.Replace(reviewedName, " "), "blank name rejected");
        Reject(named.Replace(reviewedName, " leading"), "leading whitespace rejected");
        Reject(named.Replace(reviewedName, "trailing "), "trailing whitespace rejected");
        Reject(named.Replace(reviewedName, new string('a', 81)), "overlong name rejected");
        Reject(named.Replace(reviewedName, "first&#10;second"), "line break rejected");
        Reject(named.Replace(reviewedName, "first&#9;second"), "control character rejected");
        Reject(named.Replace(reviewedName, "first&#x2028;second"), "Unicode line separator rejected");
        Reject(named.Replace(reviewedName, "first&#x202E;second"), "Unicode bidi format rejected");
        Reject(named.Replace(reviewedName, "&lt;b&gt;name&lt;/b&gt;"), "markup rejected");
        Assert(MercenariesProvenanceLedger.Fingerprint(namedCatalog.Find(MercenariesContentKind.Unit, 1)) !=
            MercenariesProvenanceLedger.Fingerprint(Read(named.Replace(reviewedName, "New name")).Find(MercenariesContentKind.Unit, 1)),
            "display name is fingerprinted");
        Assert(MercenariesProvenanceLedger.Fingerprint(namedCatalog.Find(MercenariesContentKind.Unit, 1)) !=
            MercenariesProvenanceLedger.Fingerprint(catalog.Find(MercenariesContentKind.Unit, 1)),
            "review distinguishes omitted and present name");




        Console.WriteLine("Mercenaries catalog checks: PASS (" + checks + ")");
        return 0;
    }
}
