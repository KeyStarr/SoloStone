using System.Text;
using System.Security.Cryptography;
using System.Xml;
using SoloStone.Mercenaries;
using SoloStone.Mercenaries.Content;
using SoloStone.Mercenaries.Village;

// Real profile transactions and synthetic mode-local Village definitions.
internal static class MercenariesVillageChecks
{
    private static int checks;
    private static void Check(bool ok, string text) { if (!ok) throw new Exception(text); checks++; }
    private static LocalMercenariesVillage Village(LocalProfile p) => p.MercenariesSnapshot().Village;
    private static LocalMercenaryProgress Member(LocalProfile p, int id) => p.MercenariesSnapshot().Collection.Single(x => x.Id == id);
    private static long Seq(LocalProfile p) => Village(p).Sequence;
    private static LocalMercenariesNode[] Boss() => new[] { new LocalMercenariesNode { Id = 1, Row = 0, Kind = MercenariesNodeKind.Boss } };
    private static void Reject(Action action, string message, string path = null)
    {
        var old = path == null ? null : File.ReadAllBytes(path);
        try { action(); }
        catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is IOException || ex is OverflowException || ex is FormatException || ex is XmlException)
        { Check(path == null || old.SequenceEqual(File.ReadAllBytes(path)), message + " no write"); return; }
        throw new Exception(message);
    }
    private static MercenariesVillageCatalog Rules(int cardWeight = 1000)
    {
        var members = new[] {
            new MercenaryProgressionDefinition(11, 9, new[] { new MercenaryAbilityProgression(110, 1, 10) }, Array.Empty<MercenaryEquipmentProgression>()),
            new MercenaryProgressionDefinition(12, 9, new[] { new MercenaryAbilityProgression(120, 1) },
                new[] { new MercenaryEquipmentProgression(121, 1, MercenariesEquipmentUnlockKind.Level, 2, 3) }),
            new MercenaryProgressionDefinition(13, 9, new[] { new MercenaryAbilityProgression(130, 1) }, Array.Empty<MercenaryEquipmentProgression>()) };
        var progression = new MercenariesProgressionCatalog(new long[] { 0, 10 }, members);
        return new MercenariesVillageCatalog(progression, new[] {
            new MercenariesVillageUnit(11, 3, 2, 5, 4, new[] { 331 }),
            new MercenariesVillageUnit(12, 1, 3, 6, 5, new[] { 332 }),
            new MercenariesVillageUnit(13, 1, 4, 7, 3, new[] { 333 }) }, new[] {
            new MercenariesVillageOffer(1, MercenariesVillageOfferKind.Packs, MercenariesVillageCurrency.Supplies, 7, 2),
            new MercenariesVillageOffer(2, MercenariesVillageOfferKind.Portrait, MercenariesVillageCurrency.Supplies, 3, 1, 11, 331),
            new MercenariesVillageOffer(3, MercenariesVillageOfferKind.Coins, MercenariesVillageCurrency.Renown, 2, 4, 12)
        }, new[] { new MercenariesVillageBuilding(5, 77, 6, 11) },
        new[] { new MercenariesMythicDefinition(11, MercenariesMythicKind.Ability, 110, 5, 10) },
        new[] { new MercenariesVillageBountyReward(77, 5, 1, 2) }, 20, 2, 5, cardWeight, 0, 5, 1);
    }
    private static string PackSignature(IEnumerable<LocalMercenariesVillageItem> items)
        => string.Join("|", items.Select(i => $"{i.Kind}:{i.MercenaryId}:{i.PortraitId}:{i.Coins}"));

    private static string Digest(string xml) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(xml)));
    private static MercenariesContentAdmission Admitted()
    {
        var xml = new StringBuilder("<mercenaries schema=\"1\">");
        const string head = " origin=\"Synthetic\" fidelity=\"Implemented\" review=\"village-test\"";
        foreach (int id in new[] { 11, 12, 13, 99 })
        {
            string owned = id != 99 ? "true" : "false", starter = id == 11 ? "true" : "false";
            xml.Append($"<unit id=\"{id}\"{head} role=\"Fighter\" collectible=\"{owned}\" starter=\"{starter}\" attack=\"2\" health=\"6\" craftCost=\"{(id == 99 ? 0 : 9)}\"><ability ref=\"{id * 10}\"/>");
            if (id == 12) xml.Append("<equipment ref=\"121\"/>");
            xml.Append("</unit>");
            xml.Append($"<ability id=\"{id * 10}\"{head} owner=\"{id}\" effect=\"damage\" unlockLevel=\"1\"><rank level=\"1\" cost=\"0\" speed=\"1\" cooldown=\"0\" amount=\"2\" secondary=\"0\"/></ability>");
        }
        xml.Append($"<equipment id=\"121\"{head} owner=\"12\" effect=\"attack-health\" unlockLevel=\"2\"><rank level=\"1\" cost=\"0\" amount=\"1\" secondary=\"1\"/></equipment>");
        xml.Append($"<encounter id=\"1\"{head} boss=\"false\"><unit ref=\"99\"/></encounter>");
        xml.Append($"<encounter id=\"2\"{head} boss=\"false\"><unit ref=\"99\"/></encounter>");
        xml.Append($"<encounter id=\"3\"{head} boss=\"true\"><unit ref=\"99\"/></encounter>");
        xml.Append($"<bounty id=\"77\"{head} heroic=\"false\"><encounter ref=\"1\"/><encounter ref=\"2\"/><encounter ref=\"3\"/></bounty></mercenaries>");
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml.ToString()));
        return MercenariesContentAdmission.EvaluateSyntheticForTests(MercenariesContentCatalog.Read(input), _ => true, MercenariesMode.Supports);
    }

    private static void ReaderChecks(MercenariesVillageCatalog original, string root)
    {
        const string xml = "<mercenariesVillage schema=\"1\" starterSupplies=\"20\" starterPacks=\"2\" packSlots=\"5\" bonusCardWeight=\"1000\" bonusPortraitWeight=\"0\" mythicBuilding=\"5\" mythicBuildingRank=\"1\">"
            + "<unit id=\"11\" weight=\"3\" coins=\"2\" duplicateCoins=\"5\" coinsPerRenown=\"4\"><portrait id=\"331\"/></unit>"
            + "<unit id=\"12\" weight=\"1\" coins=\"3\" duplicateCoins=\"6\" coinsPerRenown=\"5\"><portrait id=\"332\"/></unit>"
            + "<unit id=\"13\" weight=\"1\" coins=\"4\" duplicateCoins=\"7\" coinsPerRenown=\"3\"><portrait id=\"333\"/></unit>"
            + "<offer id=\"1\" kind=\"Packs\" currency=\"Supplies\" cost=\"7\" amount=\"2\" mercenary=\"0\" portrait=\"0\"/>"
            + "<offer id=\"2\" kind=\"Portrait\" currency=\"Supplies\" cost=\"3\" amount=\"1\" mercenary=\"11\" portrait=\"331\"/>"
            + "<offer id=\"3\" kind=\"Coins\" currency=\"Renown\" cost=\"2\" amount=\"4\" mercenary=\"12\" portrait=\"0\"/>"
            + "<building id=\"5\" requiredBounty=\"77\"><rank cost=\"6\"/><rank cost=\"11\"/></building>"
            + "<mythic mercenary=\"11\" kind=\"Ability\" item=\"110\"><rank cost=\"5\"/><rank cost=\"10\"/></mythic>"
            + "<bounty id=\"77\" supplies=\"5\" packs=\"1\" renown=\"2\"/></mercenariesVillage>";
        var admitted = Admitted();
        MercenariesVillageCatalog Read(string raw, string digest = null)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(raw));
            var parsed = MercenariesVillageRulesReader.Read(stream, digest ?? Digest(raw), admitted, original.Progression);
            Check(stream.CanRead, "Village reader leaves caller stream open");
            return parsed;
        }
        var rules = Read(xml);
        Check(rules.Units.Count == 3 && rules.Offers.Count == 3 && rules.Buildings[5].MaximumRank == 2 &&
            rules.Mythic.Count == 1 && rules.BountyRewards[77].Supplies == 5 && rules.Units[11].Portraits.Single() == 331,
            "Reviewed local XML instantiates immutable rule definitions");
        Reject(() => Read(xml, new string('0', 64)), "Untrusted or altered Village file digest");
        Reject(() => Read(xml.Replace("coins=\"2\"", "coins=\"9\""), Digest(xml)), "Economic values pinned");
        Reject(() => Read(xml.Replace("portrait=\"331\"", "portrait=\"999\"")), "Portrait offer must be explicitly listed");
        Reject(() => Read(xml.Replace("id=\"13\"", "id=\"99\"")), "Noncollectible enemy rejected");
        Reject(() => Read(xml.Replace("id=\"13\"", "id=\"14\"")), "Unknown unit rejected");
        Reject(() => Read(xml.Replace("requiredBounty=\"77\"", "requiredBounty=\"78\"")), "Building unsupported bounty rejected");
        Reject(() => Read(xml.Replace("item=\"110\"", "item=\"120\"")), "Cross-unit Mythic rejected");
        Reject(() => Read(xml.Replace("id=\"13\"", "id=\"12\"")), "Duplicate Village unit rejected");
        Reject(() => Read(xml.Replace("schema=\"1\"", "schema=\"1\" unexpected=\"1\"")), "Unknown rule attribute rejected");
        Reject(() => Read(xml.Replace("starterPacks=\"2\"", "starterPacks=\"-1\"")), "Negative initial packs rejected");
        Reject(() => Read("<!DOCTYPE mercenariesVillage [<!ENTITY external SYSTEM 'file:///ignored'>]>" + xml), "DTD rejected even with matching digest");
        Reject(() => Read(xml.Replace("<portrait id=\"331\"/>", "<portrait id=\"331\"><item/></portrait>")), "Unknown nested rule rejected");
        Reject(() => Read(xml.Replace("requiredBounty=\"77\"", "requiredBounty=\"9999999999999\"")), "Overflowing ID rejected");
        using var profile = new LocalProfile(Path.Combine(root, "mercenaries-village-xml.xml"));
        profile.InitializeMercenaries(new[] { 11 });
        profile.InitializeMercenariesVillage(rules, 123);
        profile.BuyMercenariesVillageOffer(rules, 2, 0);
        Check(Village(profile).Supplies == 17 && Village(profile).Portraits.Single().PortraitId == 331,
            "Reviewed XML rule reaches profile purchase");
    }

    internal static void Run(string root)
    {
        checks = 0;
        var rules = Rules();
        Reject(() => Rules(1001), "Invalid pack probabilities");
        Reject(() => new MercenariesVillageUnit(1, 0, 5, 5, 5, Array.Empty<int>()), "Invalid weight");
        Reject(() => new MercenariesVillageUnit(1, 5, 5, 5, 5, new[] { 1, 1 }), "Duplicate portrait");
        Reject(() => new MercenariesVillageOffer(1, MercenariesVillageOfferKind.Portrait, MercenariesVillageCurrency.Supplies, 3, 2, 11, 331), "Portrait amount mismatch");
        string path = Path.Combine(root, "mercenaries-village.xml");
        long finalSequence, balances, renownBalance;
        string receiptSignature;
        using (var p = new LocalProfile(path))
        {
            p.InitializeMercenaries(new[] { 11 });
            Check(!File.ReadAllText(path).Contains("<Village>"), "Optional Village absent in older state");
            var gold = p.Gold; var dust = p.DustBalance;
            p.InitializeMercenariesVillage(rules, 17);
            Check(Village(p).Supplies == 20 && Village(p).Packs == 2 && Seq(p) == 0, "Explicit bootstrap only");
            Reject(() => p.InitializeMercenariesVillage(rules, 17), "Cannot regrant initial assets", path);
            Reject(() => p.EquipMercenariesPortrait(rules, 11, 331, Seq(p)), "Unowned portrait cannot equip", path);
            p.BuyMercenariesVillageOffer(rules, 2, 0);
            Check(Village(p).Supplies == 17 && Village(p).Portraits.Single().PortraitId == 331, "Portrait purchase debits and grants");
            Reject(() => p.BuyMercenariesVillageOffer(rules, 2, 0), "Stale offer replay", path);
            Reject(() => p.BuyMercenariesVillageOffer(rules, 2, Seq(p)), "Already owned portrait not repurchased", path);
            Check(Village(p).Supplies == 17, "Failed pack/portrait purchase does not spend");
            p.EquipMercenariesPortrait(rules, 11, 331, Seq(p));
            Check(Village(p).EquippedPortraits.Single().PortraitId == 331, "Equip purchased alternate");
            p.EquipMercenariesPortrait(rules, 11, 0, Seq(p));
            Check(Village(p).EquippedPortraits.Count == 0 && Village(p).Portraits.Count == 1, "Default does not delete ownership");
            p.BuyMercenariesVillageOffer(rules, 1, Seq(p));
            Check(Village(p).Supplies == 10 && Village(p).Packs == 4, "Local pack market");
            Reject(() => p.BuyMercenariesVillageOffer(rules, 3, Seq(p)), "Insufficient Renown", path);
            Reject(() => p.UpgradeMercenariesVillageBuilding(rules, 5, 0, Seq(p)), "Building unlock needs normal clear", path);
            Reject(() => p.ConvertMercenariesCoinsToRenown(rules, new[] { 11 }, Seq(p)), "No early coin conversion", path);
            var snapshot = p.MercenariesSnapshot();
            var planned = MercenariesVillagePackRoller.Roll(rules, snapshot, snapshot.Village);
            Check(PackSignature(planned) == PackSignature(MercenariesVillagePackRoller.Roll(rules,snapshot,snapshot.Village)), "Seeded retry stable");
            Check(planned.Count == 5 && planned[0].Kind == MercenariesVillageItemKind.Mercenary &&
                planned.Where(x => x.Kind == MercenariesVillageItemKind.Mercenary).Select(x => x.MercenaryId).Distinct().Count() == 2 &&
                planned.Count(x => x.Kind == MercenariesVillageItemKind.Portrait) == 2, "Guaranteed unowned cards then portraits and duplicate coins");
            var startSequence = Seq(p);
            p.CommitFailure = stage => { if (stage == "replace") throw new IOException("injected"); };
            try { Reject(() => p.OpenMercenariesPack(rules, startSequence), "Pack atomic rollback", path); }
            finally { p.CommitFailure = null; }
            Check(Village(p).Packs == 4 && p.MercenariesSnapshot().Collection.Count == 1, "Rollback restores pack and ownership");
            var first = p.OpenMercenariesPack(rules, startSequence);
            Check(PackSignature(first.Pack) == PackSignature(planned) && Village(p).Packs == 3 &&
                p.MercenariesSnapshot().Collection.All(x => x.Owned) && Village(p).Portraits.Count == 3,
                "Pack grants every item in one commit");
            first.Pack.Clear();
            Check(Village(p).LastPack.Pack.Count == 5, "Returned receipt cannot mutate profile");
            Reject(() => p.OpenMercenariesPack(rules, startSequence), "Pack replay stale", path);
            var allOwned = p.OpenMercenariesPack(rules, Seq(p));
            Check(allOwned.Pack.All(x => x.Kind == MercenariesVillageItemKind.Coins), "Exhausted collection yields coins");
            var map = p.StartMercenariesBounty(77, new[] { 11 }, Boss(), true);
            Reject(() => p.OpenMercenariesPack(rules, Seq(p)), "Cannot purchase during a debug run", path);
            var token = p.BeginMercenariesFight(map, 1);
            p.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 1,
                new[] { new MercenariesRewardDelta { MercenaryId = 11, Experience = 10, Coins = 100 } });
            Reject(() => p.ClaimMercenariesVillageBountyReward(rules, 77, Seq(p)), "Debug bounty cannot claim", path);
            map = p.StartMercenariesBounty(77, new[] { 11 }, Boss());
            token = p.BeginMercenariesFight(map, 1);
            Reject(() => p.OpenMercenariesPack(rules, Seq(p)), "Pending fight isolates Village", path);
            p.ResolveMercenariesFight(token, MercenariesFightOutcome.Won, 1,
                new[] { new MercenariesRewardDelta { MercenaryId = 11, Experience = 10, Coins = 100 } });
            p.ClaimMercenariesVillageBountyReward(rules, 77, Seq(p));
            Check(Village(p).Supplies == 15 && Village(p).Renown == 2 && Village(p).Packs == 3 &&
                Village(p).ClaimedBountyClears.Single().Count == 1, "Earned normal clear claim");
            Reject(() => p.ClaimMercenariesVillageBountyReward(rules, 77, Seq(p)), "Actual clear claimed once", path);
            Reject(() => p.ConvertMercenariesCoinsToRenown(rules, new[] { 11 }, Seq(p)), "Max level but ability not maxed", path);
            p.UpgradeMercenaryAbility(rules.Progression, 11, 110, 1);
            var oldCoins = Member(p, 11).Coins;
            long amount = p.ConvertMercenariesCoinsToRenown(rules, new[] { 11 }, Seq(p));
            Check(amount == oldCoins / 4 && Member(p, 11).Coins == oldCoins % 4 &&
                Village(p).Renown == amount + 2, "Excess coins convert precisely and keep remainder");
            Reject(() => p.ConvertMercenariesCoinsToRenown(rules, new[] { 11, 13 }, Seq(p)), "Mixed valid and unmaxed batch rejects", path);
            Reject(() => p.UpgradeMercenariesMythic(rules, 11, MercenariesMythicKind.Ability, 110, 0, Seq(p)), "Mythic locked before building", path);
            p.UpgradeMercenariesVillageBuilding(rules, 5, 0, Seq(p));
            Check(Village(p).BuildingRank(5) == 1 && Village(p).Supplies == 9, "Building unlock and cost");
            Reject(() => p.UpgradeMercenariesVillageBuilding(rules, 5, 0, Seq(p)), "Building rank cannot skip", path);
            Reject(() => p.UpgradeMercenariesVillageBuilding(rules, 5, 1, Seq(p)), "Cannot overdraw supplies", path);
            p.UpgradeMercenariesMythic(rules, 11, MercenariesMythicKind.Ability, 110, 0, Seq(p));
            Check(Village(p).MythicRank(11, MercenariesMythicKind.Ability, 110) == 1 && Village(p).Renown == amount + 2 - 5, "Mythic rank and Renown atom");
            Reject(() => p.UpgradeMercenariesMythic(rules, 11, MercenariesMythicKind.Ability, 110, 0, Seq(p)), "Mythic rank changed", path);
            var coins12 = Member(p, 12).Coins;
            p.BuyMercenariesVillageOffer(rules, 3, Seq(p));
            Check(Member(p, 12).Coins == coins12 + 4 && Village(p).Renown == amount + 2 - 7, "Local Renown trade");
            Check(p.Gold == gold && p.DustBalance == dust, "Ordinary economy isolated");
            p.EquipMercenariesPortrait(rules, 11, 331, Seq(p));
            finalSequence = Seq(p); balances = Village(p).Supplies; renownBalance = Village(p).Renown;
            receiptSignature = PackSignature(Village(p).LastPack.Pack);
        }
        using (var reopened = new LocalProfile(path))
        {
            var state = Village(reopened);
            Check(state.Sequence == finalSequence && state.Supplies == balances && state.Renown == renownBalance &&
                state.EquippedPortraits.Single().PortraitId == 331 && state.MythicRank(11, MercenariesMythicKind.Ability, 110) == 1 &&
                PackSignature(state.LastPack.Pack) == receiptSignature, "Reopen preserves Village, receipt, rank and portrait");
            Reject(() => reopened.ClaimMercenariesVillageBountyReward(rules, 77, Seq(reopened)), "Receipt protects after reopening", path);
            state.Portraits.Clear();
            Check(Village(reopened).Portraits.Count == 3, "Snapshot deep copies Village");
        }
        string automaticPath = Path.Combine(root, "mercenaries-village-automatic.xml");
        using (var auto = new LocalProfile(automaticPath))
        {
            auto.InitializeMercenaries(new[] { 11 });
            auto.InitializeMercenariesVillage(rules, 1);
            var debugMap = auto.StartMercenariesBounty(77, new[] { 11 }, Boss(), true);
            var debugFight = auto.BeginMercenariesFight(debugMap, 1);
            auto.ResolveMercenariesFight(debugFight, MercenariesFightOutcome.Won, 1, villageRules: rules);
            Check(Village(auto).Supplies == 20 && Seq(auto) == 0 && Village(auto).ClaimedBountyClears.Count == 0,
                "Debug settlement cannot apply automatic Village reward");
            var bountyMap = auto.StartMercenariesBounty(77, new[] { 11 }, Boss());
            var fight = auto.BeginMercenariesFight(bountyMap, 1);
            auto.CommitFailure = stage => { if (stage == "replace") throw new IOException("injected"); };
            try { Reject(() => auto.ResolveMercenariesFight(fight, MercenariesFightOutcome.Won, 1, villageRules: rules), "Automatic Village settlement rollback", automaticPath); }
            finally { auto.CommitFailure = null; }
            Check(Village(auto).Supplies == 20 && Seq(auto) == 0 && auto.MercenariesSnapshot().Clears.Count == 0 &&
                auto.MercenariesSnapshot().Run.FightId == fight.FightId, "Rejected Village settlement retains pending fight");
            auto.ResolveMercenariesFight(fight, MercenariesFightOutcome.Won, 1, villageRules: rules);
            Check(Village(auto).Supplies == 25 && Village(auto).Packs == 3 && Village(auto).Renown == 2 &&
                Village(auto).ClaimedBountyClears.Single().Count == 1 && Seq(auto) == 1, "Normal clear and automatic Village reward atom");
            Reject(() => auto.ClaimMercenariesVillageBountyReward(rules, 77, Seq(auto)), "Manual claim cannot replay automatic payout", automaticPath);
            Reject(() => auto.ResolveMercenariesFight(fight, MercenariesFightOutcome.Won, 1, villageRules: rules), "Repeated settlement cannot grant Village rewards", automaticPath);
        }
        var fullRules = new MercenariesVillageCatalog(rules.Progression, rules.Units.Values, rules.Offers.Values, rules.Buildings.Values,
            rules.Mythic, rules.BountyRewards.Values, long.MaxValue, 0, 5, 1000, 0, 5, 1);
        string fullPath = Path.Combine(root, "mercenaries-village-overflow.xml");
        using (var full = new LocalProfile(fullPath))
        {
            full.InitializeMercenaries(new[] { 11 });
            full.InitializeMercenariesVillage(fullRules, 1);
            var map = full.StartMercenariesBounty(77, new[] { 11 }, Boss());
            var fight = full.BeginMercenariesFight(map, 1);
            Reject(() => full.ResolveMercenariesFight(fight, MercenariesFightOutcome.Won, 1, villageRules: fullRules), "Overflow cannot partially settle boss or reward", fullPath);
            Check(full.MercenariesSnapshot().Clears.Count == 0 && Village(full).Supplies == long.MaxValue &&
                full.MercenariesSnapshot().Run.FightId == fight.FightId, "Overflow leaves actual profile untouched");
        }
        string sandboxPath = Path.Combine(root, "mercenaries-village-sandbox.xml");
        using (var sandbox = new LocalProfile(sandboxPath, new ProfileOptions { AllCards = true }))
        {
            sandbox.InitializeMercenaries(new[] { 11 });
            Reject(() => sandbox.InitializeMercenariesVillage(rules, 1), "Sandbox cannot initialize reward economy", sandboxPath);
        }
        ReaderChecks(rules, root);
        Console.WriteLine($"PASS Mercenaries Village economy, packs, portraits, Renown and Mythic: {checks} checks");
    }
}
