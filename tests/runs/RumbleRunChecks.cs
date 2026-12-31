using System;
using System.Collections.Generic;
using System.Linq;
using EngineCards = SabberStoneCore.Model.Cards;

internal static class RumbleRunChecks
{
    internal static void Run(RunDefinition definition, Action<bool, string> check)
    {
        check(definition.Id == RumbleRunCatalog.Id && definition.Client.Adventure == 432
            && definition.Client.Scenario == 2890 && definition.Client.Wing == 1662
            && definition.Client.ServerKey == 51 && definition.Client.ClientKey == 52
            && definition.Client.Board == 68 && definition.Client.BossCardBack == 153
            && definition.Client.SkipHeroSelect && definition.Client.MustPickShrine,
            "rumble-run client IDs match Adventure 432 / TRLA_Dungeon");

        check(definition.Shrines.Count == 27 && definition.Classes.Count == 9
            && definition.Bosses.Count == 27 && definition.Buckets.Count >= 90
            && definition.PassiveTreasures.Count == 9 && definition.ActiveTreasures.Count == 54,
            "rumble-run catalog has 27 Shrines, 9 classes, 27 boss tiers, 90+ buckets, 9 upgrades, 54 teammates");

        var admission = RunAdmission.Evaluate(definition, id => EngineCards.FromId(id).Implemented,
            id => EngineCards.FromId(id) != null, RunClassCards.ClassCards);
        check(admission.IsReady, "rumble-run strict admission ready: " + string.Join("; ", admission.Problems()));
        var engine = new RunEngine(admission, allowIncomplete: false);

        // 1. Shrine offer: always 3 distinct classes, and post-loss guarantees both played + killer Shrines.
        for (int seed = 1; seed <= 25; seed++)
        {
            var offer = engine.OfferShrines(seed);
            check(offer.Count == 3 && offer.Select(id => definition.Shrine(id).Class).Distinct().Count() == 3,
                "idle Shrine offer picks 3 distinct classes (seed " + seed + ")");
        }
        var postLoss = engine.OfferShrines(77, "TRLA_116", "TRLA_128"); // Druid + Mage
        check(postLoss.Count == 3 && postLoss.Contains("TRLA_116") && postLoss.Contains("TRLA_128")
            && postLoss.Select(id => definition.Shrine(id).Class).Distinct().Count() == 3,
            "post-loss Shrine offer includes last played Shrine, killer boss Shrine, and a 3rd distinct class");

        // 2. Native SaveData Shrine handshake projection + write decoding (247 / 241).
        int Dbf(string id) => EngineCards.FromId(id).AssetId;
        int ClassId(string cls) => (int)(SabberStoneCore.Enums.CardClass)Enum.Parse(typeof(SabberStoneCore.Enums.CardClass), cls);
        int Health(string id) => EngineCards.FromId(id).Health;
        var idleSave = RunSaveData.Project(definition, null, null, 20, Dbf, ClassId, Health, shrineOffer: postLoss);
        check(idleSave.ContainsKey(RunSaveData.ShrineOptions)
            && idleSave[RunSaveData.ShrineOptions].SequenceEqual(postLoss.Select(id => (long)Dbf(id))),
            "idle Rumble Run save data projects DUNGEON_CRAWL_SHRINE_OPTIONS (247)");
        var write = RunSaveData.Interpret(RunSaveData.ChosenShrine, new[] { 2L });
        check(write.Kind == RunWriteKind.ChooseShrine && write.Index == 1,
            "RunSaveData decodes DUNGEON_CRAWL_PLAYER_CHOSEN_SHRINE (241)");

        // 3. Full 8-round simulation across ALL 27 Shrines (all 9 classes).
        int runSeed = 1000;
        bool sawMalacrassMed = false, sawVooneMed = false;
        foreach (var shrine in definition.Shrines)
        {
            var state = engine.StartWithShrine(shrine.Id, runSeed++);
            check(state.SelectedShrineId == shrine.Id && state.Class == shrine.Class
                && state.Hero == shrine.Hero && state.Deck.Count == 10
                && state.Deck.SequenceEqual(shrine.StarterDeck),
                shrine.Id + " starts with exact 10-card starter deck and Rikkar hero");

            var activeSave = RunSaveData.Project(definition, state, null, 20, Dbf, ClassId, Health);
            check(activeSave[RunSaveData.DeckCardList][0] == Dbf(shrine.Id),
                shrine.Id + " prepends selected Shrine to DeckCardList");

            var foughtFamilies = new HashSet<string>(StringComparer.Ordinal);
            for (int round = 1; round <= 8; round++)
            {
                var enc = engine.NextEncounter(state);
                check(enc.Round == round, shrine.Id + " round " + round);
                check(enc.PlayerHealth == 20 + (round - 1) * 5, shrine.Id + " player HP scales 20..55");
                check(enc.BossHealth == round * 10, shrine.Id + " boss HP scales 10..80");
                int expectedMana = round == 7 ? 1 : round == 8 ? 2 : 0;
                check(enc.BossStartingMana == expectedMana, shrine.Id + " boss mana R" + round);
                check(enc.PlayerBoard.Count == 1 && enc.PlayerBoard[0] == shrine.Id,
                    shrine.Id + " starts on PlayerBoard");
                check(enc.Boss.Board.Count == 1 && enc.Boss.Board[0] == enc.Boss.ShrineId,
                    enc.Boss.Id + " starts with opposing Shrine on Boss board");
                check(!enc.Boss.ExcludeClasses.Contains(shrine.Class),
                    shrine.Id + " never fights own class Champion (" + enc.Boss.Id + ")");
                check(foughtFamilies.Add(enc.Boss.Family),
                    shrine.Id + " never fights same Champion family twice (" + enc.Boss.Family + ")");

                string expectedTier = round <= 2 ? "-low" : round <= 5 ? "-med" : "-high";
                check(enc.Boss.Id.EndsWith(expectedTier, StringComparison.Ordinal),
                    enc.Boss.Id + " matches tier " + expectedTier + " on R" + round);

                if (enc.Boss.Id == "hex-lord-malacrass-med")
                {
                    sawMalacrassMed = true;
                    check(enc.Boss.Deck.Distinct(StringComparer.Ordinal).Count() == enc.Boss.Deck.Count,
                        "Malacrass Med is strictly Highlander (no duplicates)");
                }
                if (enc.Boss.Id == "war-master-voone-med")
                {
                    sawVooneMed = true;
                    check(enc.Boss.Deck.Distinct(StringComparer.Ordinal).Count() == enc.Boss.Deck.Count,
                        "Voone Med is strictly Highlander (no duplicates)");
                }

                engine.ResolveFight(state, RunFightResult.Won);
                int treasuresPicked = 0, lootPicked = 0;
                while (state.Offer != null)
                {
                    if (state.Offer.Kind == RunRewardKind.ActiveTreasure)
                    {
                        check(round == 2 || round == 4, "Teammate offered only after R2 and R4");
                        check(state.Offer.Options.Count == 3
                            && state.Offer.Options.All(o => definition.ActiveTreasuresFor(shrine.Class).Contains(o.Cards[0])),
                            "Teammate offer draws 3 class-specific Teammates");
                        treasuresPicked++;
                    }
                    else if (state.Offer.Kind == RunRewardKind.PassiveTreasure)
                    {
                        check(round == 6, "Shrine Upgrade offered only after R6");
                        check(state.Offer.Options.Count == 3
                            && state.Offer.Options.All(o => definition.PassiveTreasures.Contains(o.Cards[0])),
                            "Upgrade offer draws 3 neutral Shrine Upgrades");
                        treasuresPicked++;
                    }
                    else if (state.Offer.Kind == RunRewardKind.Loot)
                    {
                        check(state.Offer.Options.Count == 3 && state.Offer.Options.All(o => o.Cards.Count == 3),
                            "Loot offer shows 3 buckets of 3 cards");
                        lootPicked++;
                    }
                    engine.Choose(state, 0);
                }
                if (round < 8) check(lootPicked == 1, "R" + round + " grants 1 loot bucket");
                if (round == 2 || round == 4 || round == 6) check(treasuresPicked == 1, "R" + round + " grants 1 teammate/upgrade");
            }
            check(state.Status == RunStatus.Won && foughtFamilies.Count == 8,
                shrine.Id + " completes 8/8 wins against all 8 opposing Champions");
        }
        check(sawMalacrassMed && sawVooneMed, "Highlander boss tiers (Malacrass Med & Voone Med) exercised");
    }
}
