using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;

// Validates synergy-aware Duels bot drafting: catalog integrity, brick vetoes, Quel'Delar snap-pick,
// passive->bucket pivots, sharpness scaling, determinism, and a 500-run high-win soak across all 50 archetypes.
internal static class DuelsBotDraftingTests
{
    internal static void Run(
        RunDefinition duels,
        RunEngine engine,
        DuelsOpponentCatalog catalog,
        Action<bool, string> check)
    {
        CatalogIntegrityChecks(duels, catalog, check);
        UnitDecisionChecks(duels, engine, catalog, check);
        HighWinSoakCheck(duels, engine, catalog, check);
        Console.WriteLine("PASS duels bot drafting: catalog integrity, unit intent/pivot/sharpness checks, 500-run high-win soak");
    }

    private static void CatalogIntegrityChecks(RunDefinition duels, DuelsOpponentCatalog catalog, Action<bool, string> check)
    {
        var validPassives = new HashSet<string>(duels.PassiveTreasuresFor("MAGE"), StringComparer.Ordinal);
        foreach (var cls in duels.Classes)
            validPassives.UnionWith(duels.PassiveTreasuresFor(cls.Class));
        var bucketClass = duels.Buckets.ToDictionary(b => b.Id, b => b.Class, StringComparer.Ordinal);

        check(catalog.PassiveBuckets.Count >= 15, "duels-draft: passiveBuckets map populated (" + catalog.PassiveBuckets.Count + ")");
        foreach (var entry in catalog.PassiveBuckets)
        {
            check(validPassives.Contains(entry.Key), "duels-draft: passiveBuckets key exists: " + entry.Key);
            foreach (string bid in entry.Value)
                check(bucketClass.ContainsKey(bid), "duels-draft: passiveBuckets[" + entry.Key + "] valid bucket: " + bid);
        }

        foreach (DuelsOpponentArchetype arch in catalog.Archetypes)
        {
            check(arch.PreferredBuckets.Count >= 2, "duels-draft: " + arch.Id + " has >=2 preferredBuckets");
            check(arch.PreferredPassives.Count >= 4, "duels-draft: " + arch.Id + " has >=4 preferredPassives");
            check(arch.AvoidPassives.Count >= 2, "duels-draft: " + arch.Id + " has >=2 avoidPassives");
            foreach (string bid in arch.PreferredBuckets.Concat(arch.AvoidBuckets))
                check(bucketClass.TryGetValue(bid, out string bc) && bc == arch.Class,
                    "duels-draft: " + arch.Id + " bucket " + bid + " belongs to " + arch.Class);
            foreach (string pid in arch.PreferredPassives.Concat(arch.AvoidPassives))
                check(validPassives.Contains(pid),
                    "duels-draft: " + arch.Id + " passive " + pid + " is in duels-s1 passive pool");
        }
    }

    private static void UnitDecisionChecks(
        RunDefinition duels,
        RunEngine engine,
        DuelsOpponentCatalog catalog,
        Action<bool, string> check)
    {
        DuelsOpponentArchetype ById(string id) => catalog.Archetypes.Single(a => a.Id == id);
        RunState Fresh(DuelsOpponentArchetype a) =>
            engine.StartDuels(a.Class, a.HeroPower, a.SignatureTreasure, a.Deck, 12345);
        RunOffer Offer(RunRewardKind kind, params RunOption[] opts) =>
            new RunOffer { Kind = kind, Options = opts.ToList() };
        RunOption CardOpt(string id) => new RunOption { Cards = new List<string> { id } };
        RunOption BucketOpt(string bucketId)
        {
            RunBucket b = duels.Buckets.Single(x => x.Id == bucketId);
            return new RunOption { BucketId = b.Id, Title = b.Title, Cards = b.Cards.Take(3).ToList() };
        }

        // 1. Quel'Delar completion is snap-picked 100% of the time even at 0 wins Easy.
        var palAggro = ById("paladin-divine-aggro");
        var qState = Fresh(palAggro);
        qState.AddCard(DuelsBotDrafter.QuelDelarBlade, passive: false);
        var qOffer = Offer(RunRewardKind.ActiveTreasure, CardOpt("PVPDR_SCH_Active54"), CardOpt(DuelsBotDrafter.QuelDelarHilt), CardOpt("LOOTA_843"));
        for (int seed = 0; seed < 25; seed++)
            check(DuelsBotDrafter.ChooseOptionIndex(catalog, palAggro, qState, qOffer, 0, false, "easy", seed) == 1,
                "duels-draft: Quel'Delar hilt snap-picked at 0-0 Easy (seed " + seed + ")");

        // 2. s1-mage-darkmoon-secrets strongly prefers duels-mage-secrets over duels-mage-big-spells.
        var secretMage = ById("s1-mage-darkmoon-secrets");
        var smState = Fresh(secretMage);
        var smOffer = Offer(RunRewardKind.Loot, BucketOpt("duels-mage-big-spells"), BucketOpt("duels-mage-secrets"), BucketOpt("duels-mage-group-learning"));
        check(DuelsBotDrafter.ChooseOptionIndex(catalog, secretMage, smState, smOffer, 7, true, "hard", 1) == 1,
            "duels-draft: secret mage picks duels-mage-secrets over big spells");

        // 3. paladin-divine-aggro rejects Manastorm and Floor is Lava in favor of Captured Flag.
        var palState = Fresh(palAggro);
        var palOffer = Offer(RunRewardKind.PassiveTreasure, CardOpt("PVPDR_SCH_Passive28"), CardOpt("PVPDR_SCH_Passive39"), CardOpt("LOOTA_828"));
        check(DuelsBotDrafter.ChooseOptionIndex(catalog, palAggro, palState, palOffer, 6, true, "hard", 7) == 2,
            "duels-draft: divine aggro paladin picks Captured Flag over Manastorm and Floor is Lava");

        // 4. s1-hunter-darkmoon-deathrattle picks Totem of the Dead over Dragonblood.
        var drHunter = ById("s1-hunter-darkmoon-deathrattle");
        var drState = Fresh(drHunter);
        var drOffer = Offer(RunRewardKind.PassiveTreasure, CardOpt("PVPDR_SCH_Passive21"), CardOpt("LOOTA_845"), CardOpt("PVPDR_SCH_Passive18"));
        check(DuelsBotDrafter.ChooseOptionIndex(catalog, drHunter, drState, drOffer, 6, true, "hard", 3) == 1,
            "duels-draft: deathrattle hunter picks Totem of the Dead over Dragonblood and All Shall Serve");

        // 5. Passive->bucket pivot: owning Robe of the Apprentice flips Mage toward spell-damage; Lunar Band flips Hunter toward deathrattle.
        var neutralMage = ById("mage-spell-tempo");
        var pivotMageState = Fresh(neutralMage);
        pivotMageState.AddCard("PVPDR_SCH_Passive09", passive: true);
        double sdWithPassive = DuelsBotDrafter.ScoreOption(catalog, neutralMage, pivotMageState, RunRewardKind.Loot, BucketOpt("duels-mage-spell-damage"), 3);
        double sdWithoutPassive = DuelsBotDrafter.ScoreOption(catalog, neutralMage, Fresh(neutralMage), RunRewardKind.Loot, BucketOpt("duels-mage-spell-damage"), 3);
        check(sdWithPassive > sdWithoutPassive + 25.0,
            "duels-draft: Robe of the Apprentice strongly boosts duels-mage-spell-damage (" + sdWithoutPassive + " -> " + sdWithPassive + ")");

        var midHunter = ById("hunter-beast-midrange");
        var pivotHunterState = Fresh(midHunter);
        double drBefore = DuelsBotDrafter.ScoreOption(catalog, midHunter, pivotHunterState, RunRewardKind.Loot, BucketOpt("duels-hunter-deathrattle"), 3);
        pivotHunterState.AddCard("PVPDR_SCH_Passive10", passive: true);
        double drAfter = DuelsBotDrafter.ScoreOption(catalog, midHunter, pivotHunterState, RunRewardKind.Loot, BucketOpt("duels-hunter-deathrattle"), 3);
        check(drAfter > drBefore + 30.0,
            "duels-draft: Lunar Band pivots Hunter strongly toward duels-hunter-deathrattle (" + drBefore + " -> " + drAfter + ")");

        // 6. Sharpness scaling: 8-1 Heroic Hard scores strictly higher on average than 0-0 Casual Easy.
        var testOffer = Offer(RunRewardKind.PassiveTreasure, CardOpt("PVPDR_SCH_Passive15a1"), CardOpt("PVPDR_SCH_Passive08"), CardOpt("LOOTA_828"));
        double easySum = 0, hardSum = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            int pe = DuelsBotDrafter.ChooseOptionIndex(catalog, palAggro, palState, testOffer, 0, false, "easy", seed);
            int ph = DuelsBotDrafter.ChooseOptionIndex(catalog, palAggro, palState, testOffer, 8, true, "hard", seed);
            easySum += DuelsBotDrafter.ScoreOption(catalog, palAggro, palState, testOffer.Kind, testOffer.Options[pe], 0);
            hardSum += DuelsBotDrafter.ScoreOption(catalog, palAggro, palState, testOffer.Kind, testOffer.Options[ph], 8);
        }
        check(hardSum / 200.0 > easySum / 200.0 + 3.0,
            "duels-draft: 8-1 Heroic Hard drafts sharper than 0-0 Casual Easy (" + (easySum / 200.0).ToString("0.0") + " vs " + (hardSum / 200.0).ToString("0.0") + ")");

        // 7. Determinism.
        int detA = DuelsBotDrafter.ChooseOptionIndex(catalog, palAggro, palState, testOffer, 2, false, "medium", 4242);
        int detB = DuelsBotDrafter.ChooseOptionIndex(catalog, palAggro, palState, testOffer, 2, false, "medium", 4242);
        check(detA == detB, "duels-draft: deterministic for identical inputs");

        // 8. Regression checks for engine-exact trigger counting (Pass 1 review findings).
        // 8a. Death's Bite (weapon) is NOT counted as a Deathrattle minion for Lunar Band or Jaws.
        var drWeaponState = Fresh(ById("s0-warrior-scholomance-rattlegore"));
        drWeaponState.DeckSlots.Clear();
        drWeaponState.AddCard("FP1_021"); // Death's Bite (weapon DR)
        drWeaponState.AddCard("SCH_526"); // Lord Barov (minion DR)
        drWeaponState.AddCard("SCH_621"); // Rattlegore (minion DR)
        check(DuelsBotDrafter.ScoreOption(catalog, ById("s0-warrior-scholomance-rattlegore"), drWeaponState,
            RunRewardKind.PassiveTreasure, CardOpt("PVPDR_SCH_Passive10"), 5) <= DuelsBotDrafter.HardBrickScore,
            "duels-draft: Lunar Band treats 2 DR minions + 1 DR weapon as a hard brick");
        check(DuelsBotDrafter.ScoreOption(catalog, ById("s0-warrior-scholomance-rattlegore"), drWeaponState,
            RunRewardKind.ActiveTreasure, CardOpt("PVPDR_SCH_Active59"), 5) <= DuelsBotDrafter.HardBrickScore,
            "duels-draft: Jaws treats 2 DR minions + 1 DR weapon as a hard brick");
        check(DuelsBotDrafter.ScoreOption(catalog, ById("s0-warrior-scholomance-rattlegore"), drWeaponState,
            RunRewardKind.PassiveTreasure, CardOpt("LOOTA_845"), 5) > DuelsBotDrafter.HardBrickScore,
            "duels-draft: Totem of the Dead accepts 2 DR minions + 1 DR weapon (3 total DRs)");

        // 8b. Signature weapon already in deck is NOT double-counted for Pillage the Fallen.
        var wandMage = ById("mage-wand-combo");
        var wandState = Fresh(wandMage);
        check(DuelsBotDrafter.ScoreOption(catalog, wandMage, wandState,
            RunRewardKind.PassiveTreasure, CardOpt("PVPDR_SCH_Passive16"), 5) <= DuelsBotDrafter.HardBrickScore,
            "duels-draft: Wand of Dueling signature weapon is not double-counted for Pillage the Fallen");

        // 8c. Warrior Bruising hero power (PVPDR_DMF_Warriorp1) is NOT counted as weapon generation.
        var bruisingState = Fresh(ById("s1-warrior-darkmoon-menagerie"));
        bruisingState.DeckSlots.Clear();
        bruisingState.AddCard("CS2_106"); // 1 weapon only
        check(DuelsBotDrafter.ScoreOption(catalog, ById("s1-warrior-darkmoon-menagerie"), bruisingState,
            RunRewardKind.PassiveTreasure, CardOpt("PVPDR_SCH_Passive16"), 5) <= DuelsBotDrafter.HardBrickScore,
            "duels-draft: PVPDR_DMF_Warriorp1 (Bruising) is not counted as weapon generation");

        // 8d. Rinling's Rifle (DMF_088) lacks GameTag.DISCOVER==1 so it does NOT unlock Staking A Claim.
        var rifleState = Fresh(ById("hunter-beast-midrange"));
        rifleState.DeckSlots.Clear();
        rifleState.AddCard("DMF_088"); // Rinling's Rifle
        rifleState.AddCard("DMF_088");
        check(DuelsBotDrafter.ScoreOption(catalog, ById("hunter-beast-midrange"), rifleState,
            RunRewardKind.PassiveTreasure, CardOpt("PVPDR_SCH_Passive34"), 5) <= DuelsBotDrafter.HardBrickScore,
            "duels-draft: Rinling's Rifle does not satisfy Staking A Claim's GameTag.DISCOVER==1 requirement");

        // 8e. IsAffectedBySpellDamage catches spells without '$' (e.g. Shield Slam EX1_410, Blade Dance BT_354).
        var sdState = Fresh(ById("mage-spell-tempo"));
        sdState.DeckSlots.Clear();
        sdState.AddCard("EX1_410"); // Shield Slam
        sdState.AddCard("BT_354");  // Blade Dance
        double sdScore = DuelsBotDrafter.ScoreOption(catalog, ById("mage-spell-tempo"), sdState,
            RunRewardKind.PassiveTreasure, CardOpt("PVPDR_SCH_Passive09"), 5);
        check(sdScore >= 40.0,
            "duels-draft: Shield Slam + Blade Dance satisfy Robe of the Apprentice via IsAffectedBySpellDamage (got " + sdScore + ")");

        // 8f. Verify passiveBuckets for Lunar Band and Totem of the Dead contain actual Deathrattle cards.
        foreach (string p in new[] { "PVPDR_SCH_Passive10", "LOOTA_845" })
            foreach (string bid in catalog.PassiveBuckets[p])
            {
                var bucket = duels.Buckets.Single(b => b.Id == bid);
                bool hasDr = bucket.Cards.Any(cid => {
                    var c = Cards.FromId(cid);
                    return c[GameTag.DEATHRATTLE] > 0 && (p == "LOOTA_845" || c.Type == CardType.MINION);
                });
                check(hasDr, "duels-draft: passiveBuckets[" + p + "] bucket " + bid + " contains matching Deathrattle card");
            }
    }

    private static void HighWinSoakCheck(
        RunDefinition duels,
        RunEngine engine,
        DuelsOpponentCatalog catalog,
        Action<bool, string> check)
    {
        int deadDragons = 0, deadDrMinions = 0, deadDrAll = 0, deadDemons = 0, deadBeasts = 0, deadWeapons = 0, deadDiscovers = 0, deadManastorm = 0, deadPlague = 0, otherBricks = 0, totalPassivePicks = 0;
        string[] dragonPassives = { "PVPDR_SCH_Passive20", "PVPDR_SCH_Passive21", "PVPDR_SCH_Passive22" };

        bool IsRealPassiveBrick(RunState st, string pid)
        {
            Card SafeCard(string id) { try { return Cards.FromId(id); } catch { return null; } }
            var deck = st.Deck.Select(SafeCard).Where(c => c != null).ToList();
            if (dragonPassives.Contains(pid)) return deck.Count(c => c.IsRace(Race.DRAGON)) < 3;
            if (pid == "PVPDR_SCH_Passive10") return deck.Count(c => c.Type == CardType.MINION && c[GameTag.DEATHRATTLE] > 0) < 3;
            if (pid == "LOOTA_845") return deck.Count(c => c[GameTag.DEATHRATTLE] > 0) < 3;
            if (pid == "PVPDR_SCH_Passive18") return deck.Count(c => c.IsRace(Race.DEMON)) < 3;
            if (pid == "PVPDR_SCH_Passive36") return deck.Count(c => c.IsRace(Race.BEAST)) < 3;
            if (pid == "PVPDR_DMF_Passive01") return deck.Count(c => c.Type == CardType.WEAPON) < 2;
            if (pid == "PVPDR_SCH_Passive16") return deck.Count(c => c.Type == CardType.WEAPON) + (st.HeroPower == "PVPDR_SCH_Roguep1" ? 1 : 0) < 2;
            if (pid == "PVPDR_SCH_Passive34") return deck.Count(c => c[GameTag.DISCOVER] == 1) < 2;
            if (pid == "PVPDR_SCH_Passive28") return deck.Count > 0 && deck.Average(c => (double)c.Cost) <= 2.6;
            if (pid == "PVPDR_SCH_Passive30")
            {
                var spells = deck.Where(c => c.Type == CardType.SPELL).ToList();
                return spells.Count < 7 || spells.Average(c => (double)c.Cost) < 2.5;
            }
            return false;
        }

        for (int i = 0; i < 500; i++)
        {
            DuelsOpponentArchetype arch = catalog.Archetypes[i % catalog.Archetypes.Count];
            RunState state = engine.StartDuels(arch.Class, arch.HeroPower, arch.SignatureTreasure, arch.Deck, 50000 + i);
            int wins = 7, losses = 1;
            int winsLeft = wins, lossesLeft = losses, step = 0;
            for (int m = 0; m < wins + losses && state.Status == RunStatus.Active; m++)
            {
                bool winMatch = lossesLeft == 0 || (winsLeft > 0 && StableSeed.Index(StableSeed.Derive(50000 + i, m), winsLeft + lossesLeft) < winsLeft);
                if (winMatch) winsLeft--; else lossesLeft--;
                engine.ResolveFight(state, winMatch ? RunFightResult.Won : RunFightResult.Lost);
                while (state.Offer != null && state.Status == RunStatus.Active)
                {
                    var offer = state.Offer;
                    int pick = DuelsBotDrafter.ChooseOptionIndex(catalog, arch, state, offer, wins, true, "hard",
                        StableSeed.Derive(50000 + i, 999, step++));
                    if (offer.Kind == RunRewardKind.PassiveTreasure)
                    {
                        totalPassivePicks++;
                        string chosenId = offer.Options[pick].Cards[0];
                        bool anyRealNonBrick = offer.Options.Any(o => !IsRealPassiveBrick(state, o.Cards[0]));
                        if (anyRealNonBrick && IsRealPassiveBrick(state, chosenId))
                        {
                            if (dragonPassives.Contains(chosenId)) deadDragons++;
                            else if (chosenId == "PVPDR_SCH_Passive10") deadDrMinions++;
                            else if (chosenId == "LOOTA_845") deadDrAll++;
                            else if (chosenId == "PVPDR_SCH_Passive18") deadDemons++;
                            else if (chosenId == "PVPDR_SCH_Passive36") deadBeasts++;
                            else if (chosenId == "PVPDR_SCH_Passive16" || chosenId == "PVPDR_DMF_Passive01") deadWeapons++;
                            else if (chosenId == "PVPDR_SCH_Passive34") deadDiscovers++;
                            else if (chosenId == "PVPDR_SCH_Passive28") deadManastorm++;
                            else if (chosenId == "PVPDR_SCH_Passive30") deadPlague++;
                            else otherBricks++;
                        }
                    }
                    engine.Choose(state, pick);
                }
            }
        }
        check(totalPassivePicks >= 900, "duels-draft soak: observed " + totalPassivePicks + " passive picks across 500 runs");
        check(deadDragons == 0 && deadDrMinions == 0 && deadDrAll == 0 && deadDemons == 0
            && deadBeasts == 0 && deadWeapons == 0 && deadDiscovers == 0
            && deadManastorm == 0 && deadPlague == 0 && otherBricks == 0,
            $"duels-draft soak: 0 independent hard bricks (dragon={deadDragons}, drMin={deadDrMinions}, drAll={deadDrAll}, demon={deadDemons}, beast={deadBeasts}, wpn={deadWeapons}, disc={deadDiscovers}, mana={deadManastorm}, plague={deadPlague}, other={otherBricks})");
    }
}
