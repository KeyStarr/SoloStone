using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.CardSets.Client.Adventures;
using SabberStoneCore.Enums;
using EngineCard = SabberStoneCore.Model.Card;
using EngineCards = SabberStoneCore.Model.Cards;

// Regression checks for Duels Season 1 card-pool leaks (e.g. post-Season-1 LEGACY cards like TOY_100).
internal static class DuelsPoolLeakChecks
{
    // The 16 genuine pre-patch-19.4 (2020) collectible cards in LEGACY (1635):
    // Demon Hunter Basic (patch 17.0, Apr 2020) and 2020 Priest rework (patch 16.6, Mar 2020).
    private static readonly HashSet<string> AllowedSeason1Legacy = new HashSet<string>(StringComparer.Ordinal) {
        "BT_035", "BT_036", "BT_142", "BT_235", "BT_323", "BT_352", "BT_495", "BT_512", "BT_740", "BT_921",
        "EX1_193", "EX1_194", "EX1_195", "EX1_196", "EX1_197", "EX1_198"
    };

    private static readonly string[] ModernLeaks = {
        "TOY_100", "TOY_101", "TOY_102", "TOY_103",
        "GIFT_01", "GIFT_02", "GIFT_07",
        "BG31_BOB", "WON_113", "WON_145",
        "CORE_EDR_004", "CS3_002", "CS3_009", "LEG_CS3_001", "LEG_TTN_908", "LEG_RLK_085",
        "RLK_085", "TTN_908"
    };

    internal static void Run(RunDefinition duels, DuelsOpponentCatalog catalog, Func<string, bool> playable,
        Func<string, bool> labelled, Action<bool, string> check)
    {
        // 1. Denylist is sorted, unique, non-empty, and matches DuelsCards.Season1Denylist / Season1LegalSets.
        var sorted = duels.Denylist.OrderBy(id => id, StringComparer.Ordinal).ToList();
        check(duels.Denylist.Count == 63 && duels.Denylist.SequenceEqual(sorted),
            "duels-s1 pool: denylist has all 63 post-Season-1 LEGACY cards sorted ordinally");
        check(DuelsCards.Season1LegalSets.SetEquals(duels.LegalSets),
            "duels-s1 pool: DuelsCards.Season1LegalSets matches duels-s1-v1.json legalSets");
        check(DuelsCards.Season1Denylist.SetEquals(duels.Denylist),
            "duels-s1 pool: DuelsCards.Season1Denylist matches duels-s1-v1.json denylist");

        // 2. Every collectible LEGACY (1635) card in EngineCards.All is explicitly classified (allowed S1 vs denylisted).
        var denySet = new HashSet<string>(duels.Denylist, StringComparer.Ordinal);
        var unclassifiedLegacy = EngineCards.All
            .Where(c => c != null && c.Collectible && (int)c.Set == 1635
                && !AllowedSeason1Legacy.Contains(c.Id) && !denySet.Contains(c.Id))
            .Select(c => c.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
        check(unclassifiedLegacy.Count == 0,
            "duels-s1 pool: unclassified collectible LEGACY cards: " + string.Join(", ", unclassifiedLegacy));

        // 3. No denylisted or out-of-set card appears in any loot bucket or opponent archetype deck.
        var legalSets = new HashSet<int>(duels.LegalSets);
        Func<string, int> setOf = id => (int)EngineCards.FromId(id).Set;
        var badBuckets = duels.Buckets
            .SelectMany(b => b.Cards.Where(id => denySet.Contains(id) || !legalSets.Contains(setOf(id)))
                .Select(id => b.Id + ":" + id))
            .ToList();
        check(badBuckets.Count == 0, "duels-s1 pool: loot buckets contain banned/out-of-set cards: " + string.Join(", ", badBuckets));

        var badOpps = catalog.Archetypes
            .SelectMany(a => a.Deck.Where(id => denySet.Contains(id) || !legalSets.Contains(setOf(id)))
                .Select(id => a.Id + ":" + id))
            .ToList();
        check(badOpps.Count == 0, "duels-s1 pool: opponent archetypes contain banned/out-of-set cards: " + string.Join(", ", badOpps));

        // 4. Starting deck validation rejects modern LEGACY leaks and accepts genuine Classic/Legacy cards.
        RunAdmission admission = RunAdmission.Evaluate(duels, playable, labelled);
        var engine = new RunEngine(admission);
        var baseMageDeck = new[] {
            "CS2_023", "CS2_024", "CS2_025", "CS2_028", "CS2_029",
            "CS2_022", "EX1_277", "EX1_608", "EX1_289", "CS2_182",
            "CS2_120", "CS2_121", "CS2_171", "CS2_172"
        };
        foreach (string leak in ModernLeaks)
        {
            var deck = baseMageDeck.Concat(new[] { leak }).ToList();
            var errs = engine.ValidateStartingDeck("MAGE", deck, setOf);
            check(errs.Count > 0, "duels-s1 pool: starting deck validation rejects " + leak);
        }
        check(engine.ValidateStartingDeck("MAGE", baseMageDeck.Concat(new[] { "EX1_001" }).ToList(), setOf).Count == 0,
            "duels-s1 pool: starting deck validation still accepts Lightwarden (EX1_001)");
        check(engine.ValidateStartingDeck("PRIEST",
            new[] { "CS1_112", "CS1_129", "CS1_130", "CS2_003", "CS2_004", "CS2_234", "CS2_235", "CS2_236",
                    "EX1_332", "EX1_334", "EX1_335", "EX1_195", "EX1_196", "EX1_197", "EX1_198" }, setOf).Count == 0,
            "duels-s1 pool: starting deck validation still accepts 2020 Priest rework (EX1_195..198)");
        check(engine.ValidateStartingDeck("DEMONHUNTER",
            new[] { "BT_035", "BT_036", "BT_142", "BT_235", "BT_323", "BT_352", "BT_495", "BT_512", "BT_740", "BT_921",
                    "BT_351", "BT_416", "CS2_120", "CS2_182", "CS2_200" }, setOf).Count == 0,
            "duels-s1 pool: starting deck validation still accepts DH Basic LEGACY cards (BT_*)");

        // 5. DuelsCards.RandomPool excludes all modern leaks and out-of-set cards while preserving genuine S1 pools.
        List<EngineCard> allRandom = DuelsCards.RandomPool(null, _ => true);
        var randomIds = new HashSet<string>(allRandom.Select(c => c.Id), StringComparer.Ordinal);
        foreach (string leak in ModernLeaks)
            check(!randomIds.Contains(leak), "duels-s1 pool: DuelsCards.RandomPool excludes " + leak);
        check(!allRandom.Any(c => !legalSets.Contains((int)c.Set) || denySet.Contains(c.Id) || c.Id.StartsWith("CORE_", StringComparison.Ordinal)),
            "duels-s1 pool: DuelsCards.RandomPool contains only legal, non-denylisted Season 1 cards");
        foreach (string keep in new[] { "EX1_001", "CS2_029", "EX1_198", "BT_035", "SCH_348", "DMF_100", "YOP_035" })
            check(randomIds.Contains(keep), "duels-s1 pool: DuelsCards.RandomPool keeps " + keep);
        int felSpells = allRandom.Count(c => c.Type == CardType.SPELL && c[GameTag.SPELL_SCHOOL] == 7);
        check(felSpells >= 5, "duels-s1 pool: DuelsCards.RandomPool keeps Season 1 Fel spells (got " + felSpells + ")");

        // 6. DuelsCards.RandomPool enforces shared GenerationBans (unconditional + conditional per-controller unlocks).
        var banGame = new SabberStoneCore.Model.Game(new SabberStoneCore.Config.GameConfig {
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
            FormatType = FormatType.FT_WILD, FillDecks = false, Shuffle = false, SkipMulligan = true, History = false
        });
        check(!randomIds.Contains("DMF_254"), "duels-s1 pool: DuelsCards.RandomPool unconditionally bans DMF_254 (DBF 61503)");
        check(!randomIds.Contains("OG_280"), "duels-s1 pool: DuelsCards.RandomPool excludes conditional C'Thun card OG_280 without unlock");
        check(!randomIds.Contains("OG_281"), "duels-s1 pool: DuelsCards.RandomPool excludes conditional C'Thun card OG_281 without unlock");
        check(!allRandom.Any(SabberStoneCore.Model.GenerationBans.AlwaysBanned),
            "duels-s1 pool: DuelsCards.RandomPool contains zero AlwaysBanned cards");
        banGame.Player1.GenerationUnlocksOverride = SabberStoneCore.Model.GenerationBans.Groups.All;
        var allUnlockedIds = new HashSet<string>(DuelsCards.RandomPool(banGame, _ => true, banGame.Player1).Select(c => c.Id), StringComparer.Ordinal);
        check(!allUnlockedIds.Contains("DMF_254") && !allUnlockedIds.Any(id => SabberStoneCore.Model.GenerationBans.AlwaysBanned(EngineCards.FromId(id))),
            "duels-s1 pool: GenerationBans unconditional bans hold even with Groups.All unlock");
        check(allUnlockedIds.Contains("OG_281") && allUnlockedIds.Contains("OG_280"),
            "duels-s1 pool: GenerationBans conditional C'Thun cards unlock for C'Thun controller");
    }
}
