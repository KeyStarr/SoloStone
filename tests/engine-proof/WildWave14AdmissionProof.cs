using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;

internal static class WildWave14AdmissionProof
{
    private static readonly string[] Wave14Ids =
    {
        "BAR_034", "BAR_044", "BAR_060", "BAR_061", "BAR_062", "BAR_305", "BAR_314", "BAR_319", "BAR_536", "BAR_745",
        "BAR_842", "BAR_880", "BAR_891", "BAR_914", "DEEP_000", "DEEP_001", "DEEP_002", "DEEP_003", "DEEP_004", "DEEP_005",
        "DEEP_006", "DEEP_007", "DEEP_008", "DEEP_009", "DEEP_010", "DEEP_011", "DEEP_012", "DEEP_013", "DEEP_014", "DEEP_015",
        "DEEP_016", "DEEP_017", "DEEP_018", "DEEP_019", "DEEP_020", "DEEP_021", "DEEP_022", "DEEP_023", "DEEP_024", "DEEP_025",
        "DEEP_026", "DEEP_027", "DEEP_029", "DEEP_030", "DEEP_031", "DEEP_032", "DEEP_033", "DEEP_034", "DEEP_035", "DEEP_036",
        "DEEP_037", "NX2_001", "NX2_002", "NX2_003", "NX2_004", "NX2_005", "NX2_006", "NX2_007", "NX2_008", "NX2_009",
        "NX2_010", "NX2_011", "NX2_012", "NX2_013", "NX2_014", "NX2_015", "NX2_016", "NX2_017", "NX2_018", "NX2_019",
        "NX2_020", "NX2_021", "NX2_023", "NX2_024", "NX2_025", "NX2_026", "NX2_027", "NX2_028", "NX2_029", "NX2_032",
        "NX2_033", "NX2_034", "NX2_035", "NX2_044", "NX2_050", "NX2_051", "REV_307", "REV_308", "REV_351", "REV_505",
        "REV_845", "RLK_029", "RLK_070", "RLK_104", "RLK_113", "RLK_116", "RLK_117", "RLK_119", "RLK_120", "RLK_121",
        "RLK_123", "RLK_206", "RLK_207", "RLK_208", "RLK_209", "RLK_210", "RLK_211", "RLK_212", "RLK_213", "RLK_214",
        "RLK_215", "RLK_216", "RLK_217", "RLK_218", "RLK_219", "RLK_220", "RLK_221", "RLK_225", "RLK_506", "RLK_518",
        "RLK_527", "RLK_529", "RLK_531", "RLK_532", "RLK_533", "RLK_534", "RLK_535", "RLK_536", "RLK_537", "RLK_538",
        "RLK_539", "RLK_540", "RLK_541", "RLK_542", "RLK_543", "RLK_544", "RLK_545", "RLK_546", "RLK_547", "RLK_548",
        "RLK_550", "RLK_551", "RLK_552", "RLK_553", "RLK_554", "RLK_567", "RLK_568", "RLK_569", "RLK_570", "RLK_571",
        "RLK_572", "RLK_573", "RLK_590", "RLK_591", "RLK_592", "RLK_593", "RLK_600", "RLK_601", "RLK_602", "RLK_603",
        "RLK_604", "RLK_605", "RLK_607", "RLK_608", "RLK_609", "RLK_650", "RLK_651", "RLK_652", "RLK_653", "RLK_654",
        "RLK_655", "RLK_656", "RLK_657", "RLK_658", "RLK_659", "RLK_677", "RLK_706", "RLK_803", "RLK_804", "RLK_812",
        "RLK_813", "RLK_814", "RLK_815", "RLK_816", "RLK_817", "RLK_818", "RLK_819", "RLK_820", "RLK_821", "RLK_822",
        "RLK_823", "RLK_824", "RLK_825", "RLK_826", "RLK_827", "RLK_828", "RLK_829", "RLK_830", "RLK_831", "RLK_832",
        "RLK_833", "RLK_834", "RLK_843", "RLK_845", "RLK_867", "RLK_900", "RLK_909", "RLK_910", "RLK_911", "RLK_912",
        "RLK_913", "RLK_914", "RLK_915", "RLK_916", "RLK_917", "RLK_918", "RLK_919", "RLK_921", "RLK_922", "RLK_923",
        "RLK_924", "RLK_926", "RLK_927", "RLK_950", "RLK_951", "RLK_952", "RLK_955", "RLK_956", "RLK_957", "RLK_960",
        "RLK_970", "SW_055", "SW_067", "SW_093", "SW_094", "SW_107", "SW_442", "TID_703", "TID_714", "TTN_039",
        "TTN_042", "TTN_071", "TTN_075", "TTN_076", "TTN_077", "TTN_078", "TTN_079", "TTN_080", "TTN_081", "TTN_083",
        "TTN_085", "TTN_087", "TTN_088", "TTN_090", "TTN_092", "TTN_095", "TTN_302", "TTN_317", "TTN_330", "TTN_401",
        "TTN_415", "TTN_429", "TTN_430", "TTN_441", "TTN_450", "TTN_454", "TTN_455", "TTN_456", "TTN_457", "TTN_458",
        "TTN_459", "TTN_460", "TTN_462", "TTN_463", "TTN_465", "TTN_466", "TTN_467", "TTN_468", "TTN_469", "TTN_470",
        "TTN_471", "TTN_475", "TTN_476", "TTN_477", "TTN_478", "TTN_479", "TTN_480", "TTN_481", "TTN_482", "TTN_483",
        "TTN_484", "TTN_485", "TTN_486", "TTN_487", "TTN_490", "TTN_503", "TTN_504", "TTN_700", "TTN_710", "TTN_711",
        "TTN_712", "TTN_713", "TTN_714", "TTN_715", "TTN_716", "TTN_717", "TTN_718", "TTN_719", "TTN_721", "TTN_722",
        "TTN_723", "TTN_724", "TTN_725", "TTN_726", "TTN_727", "TTN_728", "TTN_729", "TTN_730", "TTN_731", "TTN_732",
        "TTN_733", "TTN_734", "TTN_735", "TTN_736", "TTN_737", "TTN_741", "TTN_742", "TTN_744", "TTN_745", "TTN_751",
        "TTN_752", "TTN_753", "TTN_754", "TTN_800", "TTN_801", "TTN_803", "TTN_811", "TTN_812", "TTN_830", "TTN_831",
        "TTN_832", "TTN_833", "TTN_835", "TTN_840", "TTN_841", "TTN_842", "TTN_843", "TTN_844", "TTN_845", "TTN_850",
        "TTN_852", "TTN_853", "TTN_854", "TTN_855t", "TTN_856", "TTN_857", "TTN_858", "TTN_859", "TTN_860", "TTN_861",
        "TTN_862", "TTN_865", "TTN_866", "TTN_900", "TTN_903", "TTN_906", "TTN_907", "TTN_908", "TTN_920", "TTN_921",
        "TTN_922", "TTN_923", "TTN_924", "TTN_925", "TTN_926", "TTN_927", "TTN_930", "TTN_931", "TTN_932", "TTN_940",
        "TTN_950", "TTN_951", "TTN_954", "TTN_955", "TTN_960", "WC_024", "WW_001", "WW_002", "WW_003", "WW_006",
        "WW_009", "WW_010", "WW_024", "WW_025", "WW_026", "WW_027", "WW_041", "WW_042", "WW_043", "WW_044",
        "WW_051", "WW_052", "WW_053", "WW_080", "WW_090", "WW_091", "WW_092", "WW_300", "WW_322", "WW_324",
        "WW_325", "WW_326", "WW_327", "WW_329", "WW_331", "WW_332", "WW_333", "WW_334", "WW_335", "WW_336",
        "WW_337", "WW_341", "WW_342", "WW_344", "WW_345", "WW_346", "WW_347", "WW_348", "WW_349", "WW_351",
        "WW_352", "WW_354", "WW_356", "WW_357", "WW_358", "WW_359", "WW_360", "WW_363", "WW_364", "WW_365",
        "WW_366", "WW_367", "WW_368", "WW_372", "WW_373", "WW_374", "WW_375", "WW_376", "WW_377", "WW_378",
        "WW_379", "WW_380", "WW_381", "WW_382", "WW_383", "WW_384", "WW_387", "WW_391", "WW_392", "WW_393",
        "WW_394", "WW_395", "WW_397", "WW_398", "WW_399", "WW_400", "WW_401", "WW_402", "WW_403", "WW_404",
        "WW_405", "WW_406", "WW_407", "WW_408", "WW_409", "WW_410", "WW_411", "WW_412", "WW_413", "WW_415",
        "WW_416", "WW_417", "WW_418", "WW_419", "WW_420", "WW_421", "WW_422", "WW_423", "WW_424", "WW_425",
        "WW_426", "WW_427", "WW_428", "WW_429", "WW_430", "WW_431", "WW_432", "WW_433", "WW_434", "WW_435",
        "WW_436", "WW_437", "WW_440", "WW_441", "WW_442", "WW_600", "WW_806", "WW_807", "WW_808", "WW_809",
        "WW_810", "WW_811", "WW_812", "WW_813", "WW_814", "WW_815", "WW_816", "WW_818", "WW_819", "WW_820",
        "WW_821", "WW_822", "WW_823", "WW_824", "WW_825", "WW_826", "WW_827", "WW_900", "WW_901", "WW_906",
        "YOG_082", "YOG_300", "YOG_301", "YOG_401", "YOG_402", "YOG_403", "YOG_410", "YOG_411", "YOG_500", "YOG_501",
        "YOG_502", "YOG_503", "YOG_505", "YOG_506", "YOG_507", "YOG_508", "YOG_509", "YOG_510", "YOG_511", "YOG_512",
        "YOG_513", "YOG_515", "YOG_516", "YOG_517", "YOG_518", "YOG_519", "YOG_520", "YOG_521", "YOG_522", "YOG_523",
        "YOG_524", "YOG_525", "YOG_526", "YOG_527", "YOG_528", "YOG_529", "YOG_530"
    };

    [GroupProof("wild-wave-14-admission")]
    internal static void Run()
    {
        Check(Wave14Ids.Length == 567 && Wave14Ids.Distinct(StringComparer.Ordinal).Count() == 567,
            "Wave 14 list has 567 unique IDs");
        Check(Wave14Ids.SequenceEqual(Wave14Ids.OrderBy(id => id, StringComparer.Ordinal)),
            "Wave 14 IDs are in ordinal order");
        Check(WildCatalog.CurrentPoolVersion >= 14 && WildCatalog.Waves.Count >= 14,
            "WildCatalog currentPoolVersion is at least 14 with fourteen or more waves");
        var wave = WildCatalog.Waves.Single(entry => entry.PoolVersion == 14);
        Check(wave.CardIds.SequenceEqual(Wave14Ids),
            "Wave 14 admits exactly the 567 new IDs");
        Check(WildCatalog.IdsAtVersion(13).Count == 2552, "Wave 13 pool stays pinned at 2552 cards");
        Check(WildCatalog.IdsAtVersion(14).Count == 3119, "Wave 14 cumulative pool has 3119 cards");
        Check(WildCatalog.IdsAtVersion(14).Except(WildCatalog.IdsAtVersion(13)).SequenceEqual(Wave14Ids),
            "Wave 14 adds only these 567 cards to the admitted pool");

        // TTN_851 (Resistance Aura) is Standard Core (set 1637); TTN_908 (Crusader Aura) is Wild (set 1810).
        var resistanceAura = Cards.FromId("TTN_851");
        Check(resistanceAura != null && OfflinePoolPolicy.Load().IsStandard(resistanceAura)
            && !WildCatalog.IsAdmitted("TTN_851") && !FairPackRules.IsWildAdmitted("TTN_851"),
            "TTN_851 stays in Standard Core and is excluded from Wild admission");
        Check(WildCatalog.IsAdmitted("TTN_908") && FairPackRules.IsWildAdmitted("TTN_908"),
            "TTN_908 is admitted in Wild");

        var wildCards = LocalDecks.WildCards.Value.Select(card => card.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string id in Wave14Ids)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented && card.Collectible
                && card.Rarity != Rarity.FREE
                && !OfflinePoolPolicy.Load().IsStandard(card)
                && !id.StartsWith("VAN_", StringComparison.Ordinal),
                id + " is an implemented collectible non-FREE non-Standard Wild card");
            Check(WildCatalog.IsAdmitted(id), id + " is admitted in WildCatalog");
            Check(wildCards.Contains(id) && LocalDecks.IsAdmittedWildCard(id),
                id + " is part of the Wild collection");
            Check(LocalDecks.IsLegalWildCard(id) && Cards.IsFormatLegal(card, FormatType.FT_WILD),
                id + " is legal in Wild decks");
            var draft = LocalDecks.WildDraft("Wave 14 " + id, AllowedHero(card), new[] { id }, null, complete: false);
            Check(draft.CardIds.SequenceEqual(new[] { id }), id + " drafts as a Wild deck");
        }

        Check(FairPackRules.CurrentWildPoolVersion >= 14, "Wild fair packs are at least pool version 14");
        var wildPool = FairPackRules.Eligible(FairPackRules.Wild, FairPackRules.RuleVersion)
            .Select(card => card.Id).ToHashSet(StringComparer.Ordinal);
        Check(Wave14Ids.All(id => FairPackRules.IsWildAdmitted(id) && wildPool.Contains(id)),
            "Wild fair packs admit and include all 567 Wave 14 cards");

        foreach (var (packType, expectedCount, expectedBooster, expectedSet) in new[] {
            ("WILD_WEST", 183, 922, 1892),
            ("TITANS", 183, 819, 1858),
            ("RETURN_OF_THE_LICH_KING", 183, 821, 1776),
            ("SCHOLOMANCE", 135, 468, 1443)
        })
        {
            Check(FairPackRules.WildExpansionPackTypes.Contains(packType),
                packType + " is listed in WildExpansionPackTypes");
            Check(FairPackRules.NativeBoosterId(packType) == expectedBooster,
                packType + " uses pinned BoosterDbId " + expectedBooster);
            var pool = FairPackRules.Eligible(packType, FairPackRules.RuleVersion);
            Check(pool.Count == expectedCount && pool.All(c => (int)c.Set == expectedSet),
                packType + " pack pool has exactly " + expectedCount + " cards from set " + expectedSet);
        }

        Console.WriteLine("PASS wild-wave-14-admission: 567 cards (cumulative 3119) and 4 Wild expansion packs");
    }

    private static string AllowedHero(Card card)
    {
        string hero = LocalDecks.PlayerHeroes.FirstOrDefault(candidate =>
            LocalDecks.IsAllowedInDeck(card, LocalDecks.HeroClass(candidate)));
        Check(hero != null, card.Id + " has an allowed local hero");
        return hero;
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Wild Wave 14: " + message);
}
