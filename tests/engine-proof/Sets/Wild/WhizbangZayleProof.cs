using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class WhizbangZayleProof
{
    private static readonly HashSet<string> AllowedExperimentalTokens = new HashSet<string>(StringComparer.Ordinal)
    {
        "TOY_700t", "TOY_700t9t2", "TOY_700t13", "TOY_700t14",
        "LOOT_998h", "LOOT_998j", "LOOT_998k", "LOOT_998l",
        "LOOTA_843", "LOOTA_806", "LOOTA_827", "LOOTA_840"
    };

    private static readonly HashSet<string> RogueTreasures = new HashSet<string>(StringComparer.Ordinal)
    {
        "LOOT_998h", "LOOT_998j", "LOOT_998k", "LOOT_998l",
        "LOOTA_843", "LOOTA_806", "LOOTA_827", "LOOTA_840"
    };

    private static readonly string[] LackeyIds =
    {
        "DAL_613", "DAL_614", "DAL_615", "DAL_739", "DAL_741", "ULD_616", "DRG_052"
    };

    [GroupProof("whizbang-zayle")]
    internal static void Run()
    {
        VerifyRecipeCatalog();
        VerifyOneCardDeckRules();
        VerifyAllElevenExperimentalTwists();
        VerifyCloneAndSnapshotRoundTrip();
        VerifyMidMatchGenerationFallback();
        VerifyFull34DeckAiSoak();
        Console.WriteLine("PASS whizbang-zayle: 34 decks (18 Whizbang + 5 Zayle + 11 Splendiferous), 11 twists, 1-card rules, clone/snapshot, random fallback, 34-deck AI soak");
    }

    private static void VerifyRecipeCatalog()
    {
        Check(WhizbangRules.WhizbangDecks.Count == 18, "BOT_914 has 18 curated Wild decks");
        Check(WhizbangRules.ZayleDecks.Count == 5, "DAL_800 has 5 curated EVIL decks");
        Check(WhizbangRules.SplendiferousDecks.Count == 11, "TOY_700 has 11 Experimental class decks");
        Check(WhizbangRules.AllDecks.Count == 34, "total curated pool has 34 decks");
        Check(WhizbangRules.AllDecks.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() == 34,
            "all 34 recipe IDs are unique");

        // BOT_914 covers 2 decks per each of the 9 original classes.
        var whizbangByHero = WhizbangRules.WhizbangDecks.GroupBy(d => d.HeroId).ToDictionary(g => g.Key, g => g.Count());
        Check(whizbangByHero.Count == 9 && whizbangByHero.Values.All(c => c == 2),
            "BOT_914 covers 2 decks per each of the 9 original classes");

        // DAL_800 covers the 5 EVIL classes: Priest, Rogue, Shaman, Warlock, Warrior.
        var zayleHeroes = WhizbangRules.ZayleDecks.Select(d => d.HeroId).OrderBy(h => h, StringComparer.Ordinal).ToArray();
        Check(zayleHeroes.SequenceEqual(new[] { "HERO_01", "HERO_02", "HERO_03", "HERO_07", "HERO_09" }),
            "DAL_800 covers all 5 League of E.V.I.L. classes");

        // TOY_700 covers all 11 classes once each.
        var toyHeroes = WhizbangRules.SplendiferousDecks.Select(d => d.HeroId).OrderBy(h => h, StringComparer.Ordinal).ToArray();
        Check(toyHeroes.Length == 11 && toyHeroes.Distinct(StringComparer.Ordinal).Count() == 11,
            "TOY_700 covers all 11 classes");

        foreach (var recipe in WhizbangRules.AllDecks)
        {
            var hero = Cards.FromId(recipe.HeroId);
            Check(hero != null && hero.Implemented && hero.Type == CardType.HERO,
                recipe.Id + ": hero " + recipe.HeroId + " exists and is implemented");
            int expectedSize = recipe.Id == "splendiferous-warlock" ? 20 : 30;
            Check(recipe.CardIds.Count == expectedSize,
                recipe.Id + ": size " + recipe.CardIds.Count + " == " + expectedSize);
            if (recipe.SourceCardId == "TOY_700")
            {
                Check(!string.IsNullOrEmpty(recipe.StartOfGameCardId), recipe.Id + ": has Start-of-Game banner card");
                var sog = Cards.FromId(recipe.StartOfGameCardId);
                Check(sog != null && sog.Implemented && StartOfGameRules.HasEffect(sog),
                    recipe.Id + ": Start-of-Game card " + recipe.StartOfGameCardId + " is implemented and declared");
            }
            foreach (string id in recipe.CardIds)
            {
                var card = Cards.FromId(id);
                Check(card != null && card.Implemented, recipe.Id + ": card " + id + " exists and is implemented");
                if (recipe.SourceCardId != "TOY_700" || !AllowedExperimentalTokens.Contains(id))
                    Check(card.Collectible, recipe.Id + ": card " + id + " is collectible");
            }
        }

        // Verify structural Experimental deck invariants.
        var priest = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-priest");
        Check(priest.CardIds.Count(id => id == "TTN_401") == 9, "Nonuplet Priest has 9 Astral Automatons");

        var dk = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-deathknight");
        var dkCards = dk.CardIds.Select(Cards.FromId).ToArray();
        var dkClasses = dkCards.Select(c => c.Class).Where(c => c != CardClass.NEUTRAL && c != CardClass.INVALID).Distinct().ToHashSet();
        Check(dkClasses.Count == 11, "Rainbow DK contains cards from all 11 classes (got " + dkClasses.Count + ")");
        var dkSchools = dkCards.Select(c => c[(GameTag)1635]).Where(s => s > 0).Distinct().ToHashSet();
        Check(new[] { 1, 2, 3, 4, 5, 6, 7 }.All(dkSchools.Contains), "Rainbow DK contains all 7 spell schools");

        var rogue = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-rogue");
        Check(rogue.CardIds.Count(RogueTreasures.Contains) == 8, "Treasures Rogue has 8 Treasures");

        var warlock = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-warlock");
        Check(warlock.CardIds.Count == 20, "Shrunken Warlock has 20 cards");

        var mage = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-mage");
        Check(mage.CardIds.Count == 30 && mage.CardIds.All(id => id == "TOY_700t13"), "Wonderful Mage has 30 Morphing Cards");

        var druid = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-druid");
        Check(druid.CardIds.Count(id => id == "TOY_700t") == 20, "Discovery Druid has 20 Moment of Discovery");

        var shaman = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-shaman");
        Check(shaman.CardIds.Count(id => id == "TOY_700t14") == 1, "Questing Shaman has Quest Accepted!");

        var dh = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-demonhunter");
        Check(dh.CardIds.Count(id => id == "TOY_700t9t2") == 3, "Wishes DH has 3 Wishes");

        var paladin = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-paladin");
        Check(paladin.CardIds.Distinct(StringComparer.Ordinal).Count() == 30, "Heroes Paladin is 30-card Highlander");

        var hunter = WhizbangRules.SplendiferousDecks.Single(d => d.Id == "splendiferous-hunter");
        var hunterGroups = hunter.CardIds.GroupBy(id => id, StringComparer.Ordinal).ToArray();
        Check(hunterGroups.Length == 15 && hunterGroups.All(g => g.Count() == 2 && Cards.FromId(g.Key).Rarity == Rarity.LEGENDARY),
            "Legends Hunter has 15 pairs of Legendary cards");
    }

    private static void VerifyOneCardDeckRules()
    {
        foreach (string id in new[] { "BOT_914", "DAL_800", "TOY_700" })
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented && card.Collectible, id + " is implemented and collectible");
            Check(FabledRules.IsPrebuiltDeckCard(id) && LocalDecks.IsPrebuiltDeckCard(id), id + " recognized as prebuilt deck card");
            Check(FabledRules.DeckSize(new[] { id }) == 1 && LocalDecks.DeckSize(new[] { id }) == 1, id + " DeckSize == 1");
            Check(!FabledRules.DeckErrors(new[] { id }).Any(), id + " alone has no FabledRules errors");
            Check(FabledRules.DeckErrors(new[] { id, "CS2_182" }).Any(), id + " mixed with another card produces DeckErrors");
            Check(FabledRules.DeckErrors(new[] { id, id }).Any(), id + " duplicated produces DeckErrors");
            DeckbuildingRules.Validate(new[] { id }, null, FormatType.FT_WILD, complete: true);
            Throws(() => DeckbuildingRules.Validate(new[] { id, "CS2_182" }, null, FormatType.FT_WILD, complete: true),
                id + " mixed rejected by DeckbuildingRules");
            Throws(() => DeckbuildingRules.Validate(new[] { id },
                new Dictionary<string, string[]> { ["JAIL_397"] = new[] { "CS2_182" } }, FormatType.FT_WILD, complete: true),
                id + " with sideboard rejected by DeckbuildingRules");
            Throws(() => DeckbuildingRules.Validate(new[] { id }, null, FormatType.FT_CLASSIC, complete: true),
                id + " rejected in Classic");
            Check(LocalDecks.PrebuiltDeckHeroOverride(new[] { id }) == id + "h", id + " UI hero override is " + id + "h");
        }
        Check(FabledRules.DeckErrors(new[] { "BOT_914", "DAL_800" }).Any(), "two prebuilt cards cannot share a deck");

        // Profile create, save, reload, and Wild playability once admitted.
        if (LocalDecks.IsAdmittedWildCard("BOT_914"))
        {
            string dir = Path.Combine(Path.GetTempPath(), "solostone-whizbang-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "profile.xml");
                long[] ids = new long[3];
                string[] prebuilts = { "BOT_914", "DAL_800", "TOY_700" };
                using (var profile = new LocalProfile(path))
                {
                    profile.CommitChange(next =>
                    {
                        foreach (string cardId in prebuilts)
                            next.Collection.Add(new LocalCardCount { Id = cardId, Count = 1, Acquired = 1 });
                        return true;
                    });
                    for (int i = 0; i < prebuilts.Length; i++)
                    {
                        string cardId = prebuilts[i];
                        var created = profile.CreateDraft("Deck " + cardId, "HERO_08", LocalProfile.WildFormat);
                        ids[i] = created.Id;
                        profile.SaveDraft(created.Id, "Deck " + cardId, "HERO_08", new[] { cardId }, created.SortOrder, format: LocalProfile.WildFormat);
                        Check(profile.IsDeckComplete(created.Id), cardId + " 1-card Wild deck is complete");
                        Throws(() => profile.SaveDraft(created.Id, "Mixed " + cardId, "HERO_08", new[] { cardId, "CS2_182" },
                            created.SortOrder, format: LocalProfile.WildFormat), cardId + " mixed draft save refused");
                    }
                }
                using (var reloaded = new LocalProfile(path))
                {
                    for (int i = 0; i < prebuilts.Length; i++)
                    {
                        var draft = reloaded.GetDraft(ids[i]);
                        Check(draft != null && draft.Cards.SequenceEqual(new[] { prebuilts[i] }) && reloaded.IsDeckComplete(ids[i]),
                            prebuilts[i] + " survives profile reload and stays complete");
                    }
                }
            }
            finally { Directory.Delete(dir, true); }
        }
    }

    private static Game StartRecipeGame(string p1CardId, int seed, string p2CardId = null, bool skipMulligan = true)
    {
        var p1Deck = new List<Card> { Cards.FromId(p1CardId) };
        var p2Deck = p2CardId != null
            ? new List<Card> { Cards.FromId(p2CardId) }
            : Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            Player1Name = "Player",
            Player2Name = "Opponent",
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = p1Deck,
            Player2Deck = p2Deck,
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            StartPlayer = 1,
            Shuffle = true,
            RandomSeed = seed,
            History = true,
            SkipMulligan = skipMulligan,
            EnableCorpses = true,
            Logging = false
        });
        game.StartGame();
        return game;
    }

    private static void VerifyAllElevenExperimentalTwists()
    {
        // 1. Priest — Nonuplet Deck (9 Astral Automatons)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-priest");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_09", "Nonuplet Priest hero is HERO_09");
            int automatons = g.Player1.DeckZone.Concat(g.Player1.HandZone).Count(c => c.Card.Id == "TTN_401");
            Check(automatons == 9, "Nonuplet Priest starts with 9 Astral Automatons");
        }

        // 2. Death Knight — Rainbow Deck (HERO_11, Corpses enabled, all 11 classes + 7 schools)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-deathknight");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_11" && g.EnableCorpses, "Rainbow DK hero is HERO_11 with Corpses enabled");
            Check(g.Player1.DeckCards.Count == 30, "Rainbow DK expanded 30 cards");
        }

        // 3. Rogue — Deck of Treasures (8 Treasures)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-rogue");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_03", "Treasures Rogue hero is HERO_03");
            int treasures = g.Player1.DeckZone.Concat(g.Player1.HandZone).Count(c => RogueTreasures.Contains(c.Card.Id));
            Check(treasures == 8, "Treasures Rogue starts with 8 Treasures");
        }

        // 4. Warlock — Shrunken Deck (20 cards, including when FillDecks = true on either seat)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-warlock");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_07", "Shrunken Warlock hero is HERO_07");
            int total = g.Player1.DeckZone.Count + g.Player1.HandZone.Count(c => c.Card.Id != "GAME_005");
            Check(total == 20, "Shrunken Warlock starts with exactly 20 cards (got " + total + ")");

            // FillDecks = true must not pad expanded prebuilt decks to 30 on Player 1 or Player 2.
            var filledP1 = new Game(new GameConfig
            {
                Player1HeroClass = CardClass.MAGE,
                Player2HeroClass = CardClass.WARRIOR,
                Player1Deck = new List<Card> { Cards.FromId("TOY_700") },
                Player2Deck = new List<Card>(),
                FormatType = FormatType.FT_WILD,
                PoolFormat = GenerationFormat.Wild,
                FillDecks = true,
                FillDecksPredictably = true,
                StartPlayer = 1,
                SkipMulligan = true,
                RandomSeed = seed,
                Logging = false
            });
            filledP1.StartGame();
            filledP1.MainReady();
            int p1Total = filledP1.Player1.DeckZone.Count + filledP1.Player1.HandZone.Count(c => c.Card.Id != "GAME_005");
            Check(p1Total == 20 && filledP1.Player2.DeckZone.Count + filledP1.Player2.HandZone.Count(c => c.Card.Id != "GAME_005") == 30,
                "FillDecks=true keeps P1 Shrunken Warlock at 20 cards while still filling non-prebuilt P2 to 30");

            int seedP2 = WhizbangRules.FindSeedForRecipe("splendiferous-warlock", seat: 2);
            var filledP2 = new Game(new GameConfig
            {
                Player1HeroClass = CardClass.MAGE,
                Player2HeroClass = CardClass.WARRIOR,
                Player1Deck = new List<Card>(),
                Player2Deck = new List<Card> { Cards.FromId("TOY_700") },
                FormatType = FormatType.FT_WILD,
                PoolFormat = GenerationFormat.Wild,
                FillDecks = true,
                FillDecksPredictably = true,
                StartPlayer = 1,
                SkipMulligan = true,
                RandomSeed = seedP2,
                Logging = false
            });
            filledP2.StartGame();
            filledP2.MainReady();
            int p2Total = filledP2.Player2.DeckZone.Count + filledP2.Player2.HandZone.Count(c => c.Card.Id != "GAME_005");
            Check(p2Total == 20 && filledP2.Player1.DeckZone.Count + filledP2.Player1.HandZone.Count(c => c.Card.Id != "GAME_005") == 30,
                "FillDecks=true keeps P2 Shrunken Warlock at 20 cards while still filling non-prebuilt P1 to 30");
        }

        // 5. Mage — Wonderful Deck (30 Morphing Cards; transform at Start of Game, on draw, and each turn start costing 1 less)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-mage");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_08", "Wonderful Mage hero is HERO_08");
            // After Start of Game + Turn 1 MainReady draw, every card in hand should have morphed and carry TOY_700t13e.
            Check(g.Player1.HandZone.Count >= 4, "Wonderful Mage has opening hand + Turn 1 draw");
            Check(g.Player1.HandZone.All(c => c.Card.Id != "TOY_700t13"
                && (c.Card.Class == CardClass.MAGE || c.Card.Class == CardClass.NEUTRAL)
                && c.AppliedEnchantments?.Any(e => e.Card.Id == "TOY_700t13e") == true
                && c.Cost == Math.Max(0, c.Card.Cost - 1)),
                "Wonderful Mage hand cards morphed into playable Mage/Neutral cards costing (1) less");
            var beforeIds = g.Player1.HandZone.Select(c => c.Card.Id).ToArray();
            g.Process(EndTurnTask.Any(g.Player1));
            g.Process(EndTurnTask.Any(g.Player2));
            // On Player 1's Turn 2, all held morphed cards still carry TOY_700t13e and cost (1) less.
            Check(g.Player1.HandZone.All(c => c.Card.Id != "TOY_700t13"
                && c.AppliedEnchantments?.Any(e => e.Card.Id == "TOY_700t13e") == true
                && c.Cost == Math.Max(0, c.Card.Cost - 1)),
                "Wonderful Mage Turn 2 draw & held morphs retain TOY_700t13e and -1 discount");
            // Newly drawn card on Turn 2 must also be playable at BaseMana (2).
            Check(g.Player1.HandZone.All(c => c.Cost <= g.Player1.BaseMana),
                "Wonderful Mage morphed cards are playable at current BaseMana");
            // Drawing Morphing Card mid-turn after spending mana must respect RemainingMana, not BaseMana.
            g.Player1.BaseMana = 8;
            g.Player1.UsedMana = 6; // 2 remaining mana
            for (int i = 0; i < 8; i++)
            {
                while (g.Player1.HandZone.Count > 2) g.Player1.HandZone.Remove(g.Player1.HandZone[0]);
                var drawn = Generic.Draw(g.Player1);
                var held = g.Player1.HandZone.Last();
                Check(drawn != null && held.Card.Id != "TOY_700t13" && held.Cost <= 2,
                    "Morphing Card drawn with 2/8 remaining mana morphs into a card playable at <= 2 mana (got " + held.Card.Id + " cost " + held.Cost + ")");
            }
            g.Player1.UsedMana = 8; // 0 remaining mana
            for (int i = 0; i < 4; i++)
            {
                while (g.Player1.HandZone.Count > 2) g.Player1.HandZone.Remove(g.Player1.HandZone[0]);
                var drawn = Generic.Draw(g.Player1);
                var held = g.Player1.HandZone.Last();
                Check(drawn != null && held.Card.Id != "TOY_700t13" && held.Cost == 0,
                    "Morphing Card drawn with 0/8 remaining mana morphs into a 0-cost card (got " + held.Card.Id + " cost " + held.Cost + ")");
            }
            Check(beforeIds.Length > 0, "sanity");
        }

        // 6. Druid — Deck of Discovery (Moment of Discovery offers affordable Druid spell / Druid minion / Neutral minion)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-druid");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_06", "Discovery Druid hero is HERO_06");
            g.Player1.BaseMana = 3;
            var moment = g.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "TOY_700t");
            if (moment == null)
            {
                moment = Entity.FromCard(g.Player1, Cards.FromId("TOY_700t"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
                Generic.AddHandPhase(g.Player1, moment);
            }
            int handBefore = g.Player1.HandZone.Count;
            Check(g.Process(PlayCardTask.Any(g.Player1, moment)), "Moment of Discovery casts cleanly");
            Check(g.Player1.Choice != null && g.Player1.Choice.Choices.Count == 3, "Moment of Discovery opens 3-card Discover");
            var offered = g.Player1.Choice.Choices.Select(id => g.IdEntityDic[id].Card).ToArray();
            Check(offered.All(c => c.Cost <= 3), "Moment of Discovery offers only affordable cards (<= 3 mana)");
            Check(offered.Any(c => c.Class == CardClass.DRUID && c.Type == CardType.SPELL)
                && offered.Any(c => c.Class == CardClass.DRUID && c.Type == CardType.MINION)
                && offered.Any(c => c.Class == CardClass.NEUTRAL && c.Type == CardType.MINION),
                "Moment of Discovery offers Druid spell + Druid minion + Neutral minion");
            Check(AnswerChoice(g, g.Player1, g.Player1.Choice.Choices[0]), "picking Moment of Discovery choice succeeds");
            Check(g.Player1.HandZone.Count == handBefore, "chosen card added to hand");

            // At 0 remaining mana, Moment of Discovery must NEVER offer an unaffordable card (no 1+ cost Druid minion fallback).
            g.Player1.UsedMana = g.Player1.BaseMana;
            for (int trial = 0; trial < 5; trial++)
            {
                while (g.Player1.HandZone.Count > 5) g.Player1.HandZone.Remove(g.Player1.HandZone[0]);
                var zeroMoment = Entity.FromCard(g.Player1, Cards.FromId("TOY_700t"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
                Generic.AddHandPhase(g.Player1, zeroMoment);
                Check(g.Process(PlayCardTask.Any(g.Player1, zeroMoment)), "zero-mana Moment of Discovery casts cleanly");
                Check(g.Player1.Choice != null && g.Player1.Choice.Choices.Count >= 1 && g.Player1.Choice.Choices.Count <= 3,
                    "zero-mana Moment of Discovery opens valid affordable Discover");
                var zeroOffered = g.Player1.Choice.Choices.Select(id => g.IdEntityDic[id].Card).ToArray();
                Check(zeroOffered.All(c => c.Cost == 0),
                    "zero-mana Moment of Discovery offers ONLY 0-cost cards (got costs: " + string.Join(",", zeroOffered.Select(c => c.Id + ":" + c.Cost)) + ")");
                Check(AnswerChoice(g, g.Player1, g.Player1.Choice.Choices[0]), "picking zero-mana Moment of Discovery choice succeeds");
            }
        }

        // 7. Shaman — Questing Deck (Quest Accepted! starts in opening hand, begins 3 Shaman Quests, draws Murloc + Overload, SW_031 advances)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-shaman");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_02", "Questing Shaman hero is HERO_02");
            var qa = g.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "TOY_700t14");
            Check(qa != null, "Quest Accepted! starts in opening hand");
            int handBefore = g.Player1.HandZone.Count;
            Check(g.Process(PlayCardTask.Any(g.Player1, qa)), "Quest Accepted! plays cleanly for 1 mana");
            Check(g.Player1.SecretZone.Quest?.Card.Id == "UNG_942", "Quest Accepted! installs Unite the Murlocs");
            Check(g.Player1.SecretZone.ModernQuests.Any(q => q.Card.Id == "ULD_291"), "Quest Accepted! installs Corrupt the Waters");
            Check(g.Player1.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_031"), "Quest Accepted! installs Command the Elements");
            Check(g.Player1.HandZone.Count == handBefore + 1, "Quest Accepted! draws a Murloc and an Overload card (-1 cast +2 drawn)");
            // Advance Command the Elements (SW_031 -> SW_031t -> SW_031t2 -> SW_031t7 Stormcaller Bru'kan).
            g.Player1.BaseMana = 10;
            g.Player1.UsedMana = 0;
            for (int i = 0; i < 3; i++)
            {
                var bolt = Entity.FromCard(g.Player1, Cards.FromId("EX1_238"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
                Generic.AddHandPhase(g.Player1, bolt);
                Check(g.Process(PlayCardTask.Any(g.Player1, bolt, g.Player2.Hero)), "Overload spell " + (i + 1) + " casts");
            }
            Check(g.Player1.OverloadOwed == 0 && g.Player1.OverloadLocked == 0, "SW_031 stage 1 unlocks Overloaded mana crystals");
            Check(g.Player1.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_031t"), "SW_031 advances to Stir the Stones (SW_031t)");
            for (int i = 0; i < 3; i++)
            {
                var bolt = Entity.FromCard(g.Player1, Cards.FromId("EX1_238"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
                Generic.AddHandPhase(g.Player1, bolt);
                Check(g.Process(PlayCardTask.Any(g.Player1, bolt, g.Player2.Hero)), "Stage 2 Overload spell " + (i + 1) + " casts");
            }
            Check(g.Player1.BoardZone.AnyInteractable(m => m.Card.Id == "SW_031t8"), "SW_031t summons 3/3 Living Earth with Taunt");
            Check(g.Player1.SecretZone.ModernQuests.Any(q => q.Card.Id == "SW_031t2"), "SW_031t advances to Tame the Flames (SW_031t2)");
            g.Player2.Hero.Health = 30;
            for (int i = 0; i < 2; i++)
            {
                var bolt = Entity.FromCard(g.Player1, Cards.FromId("EX1_238"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
                Generic.AddHandPhase(g.Player1, bolt);
                Check(g.Process(PlayCardTask.Any(g.Player1, bolt, g.Player2.Hero)), "Stage 3 Overload spell " + (i + 1) + " casts");
            }
            var brukan = g.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "SW_031t7");
            Check(brukan != null, "SW_031t2 rewards Stormcaller Bru'kan (SW_031t7)");
            g.Player1.UsedMana = 0;
            g.Player1.OverloadLocked = 0;
            Check(g.Process(PlayCardTask.Any(g.Player1, brukan)), "Stormcaller Bru'kan plays cleanly");
            Check(g.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "SW_031t7e") == true, "Stormcaller Bru'kan attaches SW_031t7e");

            // Bru'kan repeats targeted damage spells on the exact original target (never randomly hitting caster) and persists across casts.
            g.Player1.Hero.Health = 30;
            g.Player2.Hero.Health = 30;
            g.Player1.UsedMana = 0;
            var repeatBolt = Entity.FromCard(g.Player1, Cards.FromId("EX1_238"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
            Generic.AddHandPhase(g.Player1, repeatBolt);
            Check(g.Process(PlayCardTask.Any(g.Player1, repeatBolt, g.Player2.Hero)), "Bru'kan repeated Lightning Bolt casts");
            Check(g.Player2.Hero.Health == 24 && g.Player1.Hero.Health == 30,
                "Bru'kan casts Lightning Bolt twice at original enemy hero target (enemy hp=" + g.Player2.Hero.Health + ", caster hp=" + g.Player1.Hero.Health + ")");

            // Second cast proves SW_031t7e is permanent AND Choose One preserves both original target and chosen mode.
            while (g.Player1.HandZone.Count > 3) g.Player1.HandZone.Remove(g.Player1.HandZone[0]);
            var yeti = (Minion)Entity.FromCard(g.Player2, Cards.FromId("CS2_182"), new EntityData { [GameTag.ZONE] = (int)Zone.PLAY });
            g.Player2.BoardZone.Add(yeti);
            var wrath = Entity.FromCard(g.Player1, Cards.FromId("EX1_154"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
            Generic.AddHandPhase(g.Player1, wrath);
            int p1HandBeforeWrath = g.Player1.HandZone.Count;
            Check(g.Process(PlayCardTask.Any(g.Player1, wrath, yeti, chooseOne: 2)), "Bru'kan Choose One Wrath (mode 2: 1 dmg + draw) casts");
            Check(yeti.Health == 3 && g.Player1.HandZone.Count == p1HandBeforeWrath + 1,
                "Bru'kan preserves Choose One mode & target on repeat (yeti hp=" + yeti.Health + ", hand=" + g.Player1.HandZone.Count + " vs " + (p1HandBeforeWrath + 1) + ")");
            Check(g.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "SW_031t7e") == true, "SW_031t7e persists after multiple spells");
        }

        // 8. Demon Hunter — Deck of Wishes (3 Wishes backed by ZephrysWish)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-demonhunter");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_10", "Wishes DH hero is HERO_10");
            int wishes = g.Player1.DeckZone.Concat(g.Player1.HandZone).Count(c => c.Card.Id == "TOY_700t9t2");
            Check(wishes == 3, "Wishes DH starts with 3 Wishes");
            g.Player1.BaseMana = 4;
            var wish = g.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "TOY_700t9t2");
            if (wish == null)
            {
                wish = Entity.FromCard(g.Player1, Cards.FromId("TOY_700t9t2"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
                Generic.AddHandPhase(g.Player1, wish);
            }
            Check(g.Process(PlayCardTask.Any(g.Player1, wish)), "Wish casts cleanly");
            Check(g.Player1.Choice != null && g.Player1.Choice.Choices.Count >= 1 && g.Player1.Choice.Choices.Count <= 3,
                "Wish opens ZephrysWish offer choice");
            Check(AnswerChoice(g, g.Player1, g.Player1.Choice.Choices[0]), "picking Wish choice adds perfect card to hand");
        }

        // 9. Paladin — Deck of Heroes (30-card Highlander)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-paladin");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_04", "Heroes Paladin hero is HERO_04");
            var ids = g.Player1.DeckZone.Concat(g.Player1.HandZone).Where(c => c.Card.Id != "GAME_005").Select(c => c.Card.Id).ToArray();
            Check(ids.Length == 30 && ids.Distinct(StringComparer.Ordinal).Count() == 30, "Heroes Paladin has 30 distinct Highlander cards");
        }

        // 10. Hunter — Deck of Legends (15x2 Legendaries)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-hunter");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_05", "Legends Hunter hero is HERO_05");
            var cards = g.Player1.DeckZone.Concat(g.Player1.HandZone).Where(c => c.Card.Id != "GAME_005").ToArray();
            Check(cards.Length == 30 && cards.All(c => c.Card.Rarity == Rarity.LEGENDARY), "Legends Hunter has 30 Legendary cards");
        }

        // 11. Warrior — Deck of Villains (Your Lackeys cost (0) this game via TOY_700t12e)
        {
            int seed = WhizbangRules.FindSeedForRecipe("splendiferous-warrior");
            var g = StartRecipeGame("TOY_700", seed);
            Check(g.Player1.Hero.Card.Id == "HERO_01", "Villains Warrior hero is HERO_01");
            Check(g.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "TOY_700t12e") == true,
                "Villains Warrior Start-of-Game attaches TOY_700t12e");
            foreach (string lackeyId in LackeyIds)
            {
                var lackey = Entity.FromCard(g.Player1, Cards.FromId(lackeyId), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
                Generic.AddHandPhase(g.Player1, lackey);
                g.DeathProcessingAndAuraUpdate();
                Check(lackey.Cost == 0, "Villains Warrior makes Lackey " + lackeyId + " cost (0)");
                g.Player1.HandZone.Remove(lackey);
            }
            // Non-lackey EVIL generator keeps normal printed cost.
            var rat = Entity.FromCard(g.Player1, Cards.FromId("DAL_400"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
            Generic.AddHandPhase(g.Player1, rat);
            g.DeathProcessingAndAuraUpdate();
            Check(rat.Cost == rat.Card.Cost && rat.Cost > 0, "non-Lackey EVIL Cable Rat keeps printed cost");
        }
    }

    private static void VerifyCloneAndSnapshotRoundTrip()
    {
        // Both Player 1 (Villains Warrior) and Player 2 (Zayle) prebuilt in one match; clone + snapshot round-trip.
        int seed = WhizbangRules.FindSeedForRecipe("splendiferous-warrior", seat: 1);
        var g = StartRecipeGame("TOY_700", seed, p2CardId: "DAL_800", skipMulligan: true);
        var lackey = Entity.FromCard(g.Player1, Cards.FromId("DAL_614"), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
        Generic.AddHandPhase(g.Player1, lackey);
        g.DeathProcessingAndAuraUpdate();
        Check(lackey.Cost == 0, "pre-clone Lackey costs 0");

        var cloned = g.CloneExact();
        Check(cloned.Player1.Hero.Card.Id == "HERO_01"
            && cloned.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "TOY_700t12e") == true
            && cloned.Player1.HandZone.Any(c => c.Card.Id == "DAL_614" && c.Cost == 0),
            "Game.Clone preserves expanded hero, deck, and TOY_700t12e Lackey discount");
        Check(WhizbangRules.ZayleDecks.Any(d => d.HeroId == cloned.Player2.Hero.Card.Id)
            && cloned.Player2.DeckCards.Count == 30,
            "Game.Clone preserves Player 2 Zayle expansion");

        byte[] snap = g.SaveSnapshot();
        var loaded = Game.LoadSnapshot(snap);
        Check(loaded.Player1.Hero.Card.Id == "HERO_01"
            && loaded.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "TOY_700t12e") == true
            && loaded.Player1.HandZone.Any(c => c.Card.Id == "DAL_614" && c.Cost == 0),
            "SaveSnapshot/LoadSnapshot preserves expanded hero, deck, and TOY_700t12e Lackey discount");
        Check(loaded.Player2.Hero.Card.Id == g.Player2.Hero.Card.Id && loaded.Player2.DeckCards.Count == 30,
            "SaveSnapshot/LoadSnapshot preserves Player 2 Zayle expansion");

        // Also snapshot/clone mid-match on Questing Shaman with 3 active Quests.
        int shamanSeed = WhizbangRules.FindSeedForRecipe("splendiferous-shaman", seat: 1);
        var sg = StartRecipeGame("TOY_700", shamanSeed, p2CardId: "BOT_914", skipMulligan: true);
        var qa = sg.Player1.HandZone.Single(c => c.Card.Id == "TOY_700t14");
        Check(sg.Process(PlayCardTask.Any(sg.Player1, qa)), "Quest Accepted! casts before snapshot");
        var sgLoaded = Game.LoadSnapshot(sg.SaveSnapshot());
        Check(sgLoaded.Player1.SecretZone.Quest?.Card.Id == "UNG_942"
            && sgLoaded.Player1.SecretZone.ModernQuests.Count == 2,
            "SaveSnapshot/LoadSnapshot preserves all 3 active Shaman Quests");

        // Pre-start CloneForSimulation(derivedSeed) must retain the exact frozen Start-of-Game banner from initial expansion,
        // without mutating caller Player1Loadout / passive-slot alignment or leaving Shuffle enabled under DrawWithRandom.
        int warriorSeed = WhizbangRules.FindSeedForRecipe("splendiferous-warrior", seat: 1);
        int mageSeed = WhizbangRules.FindSeedForRecipe("splendiferous-mage", seat: 1);
        var preStartConfig = new GameConfig
        {
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = new List<Card> { Cards.FromId("TOY_700") },
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player1Loadout = new[] { "LOOTA_801" },
            Player1RunPassiveSlotIds = new[] { 101 },
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            DrawWithRandom = true,
            StartPlayer = 1,
            SkipMulligan = true,
            RandomSeed = warriorSeed,
            History = true,
            Logging = false
        };
        var preStart = new Game(preStartConfig);
        Check(preStartConfig.Player1Loadout.Count == 1 && preStartConfig.Player1Loadout[0] == "LOOTA_801",
            "prebuilt expansion does not mutate caller Player1Loadout");
        Check(!preStartConfig.Shuffle, "DrawWithRandom disables Shuffle on prebuilt game config");
        var simClone = preStart.CloneForSimulation(mageSeed);
        simClone.StartGame();
        simClone.MainReady();
        Check(simClone.Player1.Hero.Card.Id == "HERO_01"
            && simClone.Player1.AppliedEnchantments?.Any(e => e.Card.Id == "TOY_700t12e") == true,
            "pre-start CloneForSimulation(derivedSeed) preserves frozen Villains Warrior Start-of-Game banner (TOY_700t12) alongside run passive slot");
        preStart.StartGame();
        preStart.MainReady();
        Check(!preStart.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryShuffleDeck>().Any(),
            "DrawWithRandom on prebuilt deck skips BeginShuffle (no PowerHistoryShuffleDeck)");
    }

    private static void VerifyMidMatchGenerationFallback()
    {
        var g = new Game(new GameConfig
        {
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            StartPlayer = 1,
            SkipMulligan = true,
            Logging = false,
            RandomSeed = 42
        });
        g.StartGame();
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;

        foreach (var (id, atk, hp) in new[] { ("BOT_914", 4, 5), ("DAL_800", 3, 2), ("TOY_700", 4, 5) })
        {
            var generated = Entity.FromCard(g.Player1, Cards.FromId(id), new EntityData { [GameTag.ZONE] = (int)Zone.HAND });
            Generic.AddHandPhase(g.Player1, generated);
            Check(g.Process(PlayCardTask.Any(g.Player1, generated)), id + " plays cleanly when generated mid-match");
            var onBoard = g.Player1.BoardZone.Interactable.FirstOrDefault(m => m.Card.Id == id);
            Check(onBoard != null && onBoard.AttackDamage == atk && onBoard.Health == hp,
                id + " lands on board with printed stats " + atk + "/" + hp);
        }
    }

    private static void VerifyFull34DeckAiSoak()
    {
        // Exercise EVERY SINGLE ONE of the 34 curated decks as Player 1, AND pair against Player 2 prebuilt decks
        // covering all 3 source cards (BOT_914, DAL_800, TOY_700) — full mulligan + multi-turn AI-vs-AI play!
        string[] p2Sources = { "BOT_914", "DAL_800", "TOY_700" };
        var p2Seen = new HashSet<string>(StringComparer.Ordinal);
        int totalActions = 0;

        for (int i = 0; i < WhizbangRules.AllDecks.Count; i++)
        {
            var recipe = WhizbangRules.AllDecks[i];
            int seed = WhizbangRules.FindSeedForRecipe(recipe.Id, seat: 1);
            string p2Source = p2Sources[i % p2Sources.Length];
            var g = StartRecipeGame(recipe.SourceCardId, seed, p2CardId: p2Source, skipMulligan: false);

            Check(g.Player1.Hero.Card.Id == recipe.HeroId, "soak P1 hero matches " + recipe.Id);
            var p2Rolled = WhizbangRules.SelectDeck(p2Source, g.Seed, 2);
            Check(g.Player2.Hero.Card.Id == p2Rolled.HeroId, "soak P2 hero matches " + p2Rolled.Id);
            p2Seen.Add(p2Rolled.SourceCardId);

            // Answer both mulligans.
            Check(g.Player1.Choice != null && g.Player1.Choice.ChoiceType == ChoiceType.MULLIGAN, recipe.Id + ": P1 mulligan offered");
            Check(g.Player2.Choice != null && g.Player2.Choice.ChoiceType == ChoiceType.MULLIGAN, recipe.Id + ": P2 mulligan offered");
            Check(g.Process(ChooseTask.Mulligan(g.Player1, g.Player1.Choice.Choices.Take(2).ToList())), recipe.Id + ": P1 mulligan accepted");
            Check(g.Process(ChooseTask.Mulligan(g.Player2, g.Player2.Choice.Choices.Take(2).ToList())), recipe.Id + ": P2 mulligan accepted");
            g.MainReady();

            var rng = new Random(seed + 9973);
            int actions = 0;
            int turnActions = 0;
            int lastTurn = g.Turn;
            const int maxTurns = 16;
            const int maxActions = 512;

            while (g.State == State.RUNNING && g.Turn <= maxTurns && actions < maxActions)
            {
                if (g.Turn != lastTurn) { lastTurn = g.Turn; turnActions = 0; }
                actions++;
                turnActions++;
                totalActions++;
                var pending = g.GetPendingDecisions().FirstOrDefault();
                if (pending != null)
                {
                    int want = Math.Min(pending.Options.Count, Math.Max(pending.MinSelections, pending.MaxSelections > 0 ? 1 : 0));
                    var pickIds = pending.Options
                        .OrderBy(_ => rng.Next())
                        .Take(want)
                        .Select(o => o.OptionId)
                        .ToArray();
                    Check(g.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, pickIds), out string err),
                        recipe.Id + ": pending decision pick accepted (" + err + ")");
                    continue;
                }
                var legacyChooser = g.Player1.Choice != null ? g.Player1 : g.Player2.Choice != null ? g.Player2 : null;
                if (legacyChooser != null)
                {
                    var picks = legacyChooser.Choice.Choices;
                    Check(picks.Count > 0, recipe.Id + ": pending choice has options");
                    int pickId = picks[rng.Next(picks.Count)];
                    Check(g.Process(ChooseTask.Pick(legacyChooser, pickId)), recipe.Id + ": choice pick accepted");
                    continue;
                }

                var active = g.CurrentPlayer;
                var options = active.Options(true);
                Check(options.Count > 0, recipe.Id + ": active player has legal options (no softlock)");
                PlayerTask chosen = turnActions >= 40
                    ? options.First(o => o.PlayerTaskType == PlayerTaskType.END_TURN)
                    : LocalBot.Choose(options);
                Check(g.Process(chosen), recipe.Id + ": legal option " + chosen.PlayerTaskType + " accepted");
            }

            Check(actions > 0 && actions < maxActions && (g.State == State.COMPLETE || g.Turn > maxTurns),
                recipe.Id + ": AI soak finished or reached turn limit without exhausting action budget (state=" + g.State + ", turn=" + g.Turn + ", actions=" + actions + ")");
        }

        Check(p2Seen.Count == 3, "Player 2 soaked all 3 prebuilt deck sources (BOT_914, DAL_800, TOY_700)");
        Console.WriteLine("  34-deck AI soak complete: " + totalActions + " actions across 34 P1+P2 prebuilt matches, 0 softlocks/errors");
    }

    private static bool AnswerChoice(Game g, Controller chooser, int pickId)
    {
        var pending = g.GetPendingDecisions().FirstOrDefault(d => d.ControllerId == chooser.Id);
        if (pending != null)
            return g.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, new[] { pickId }), out _);
        return g.Process(ChooseTask.Pick(chooser, pickId));
    }

    private static void Throws(Action action, string message)
    {
        bool threw = false;
        try { action(); }
        catch (InvalidOperationException) { threw = true; }
        catch (ArgumentException) { threw = true; }
        Check(threw, message);
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "Whizbang/Zayle: " + message);
}
