using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Snapshots;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class TouristsProof
{
    private static readonly (string Id, CardClass Owner, CardClass Visited)[] AllTourists =
    {
        ("VAC_336", CardClass.ROGUE, CardClass.WARLOCK),
        ("VAC_340", CardClass.WARRIOR, CardClass.DRUID),
        ("VAC_413", CardClass.HUNTER, CardClass.WARRIOR),
        ("VAC_424", CardClass.MAGE, CardClass.PALADIN),
        ("VAC_437", CardClass.DEATHKNIGHT, CardClass.SHAMAN),
        ("VAC_450", CardClass.SHAMAN, CardClass.DEMONHUNTER),
        ("VAC_501", CardClass.DEMONHUNTER, CardClass.PRIEST),
        ("VAC_503", CardClass.WARLOCK, CardClass.DEATHKNIGHT),
        ("VAC_507", CardClass.PALADIN, CardClass.ROGUE),
        ("VAC_519", CardClass.DRUID, CardClass.MAGE),
        ("VAC_957", CardClass.PRIEST, CardClass.HUNTER),
        ("WORK_013", CardClass.SHAMAN, CardClass.HUNTER),
        ("WORK_063", CardClass.MAGE, CardClass.ROGUE),
    };

    private static void Check(bool ok, string msg) => Core2026Proof.Check(ok, "TouristsProof: " + msg);

    private static void Reject(Action action, string msg)
    {
        bool threw = false;
        try { action(); }
        catch (InvalidOperationException) { threw = true; }
        catch (ArgumentException) { threw = true; }
        Check(threw, msg);
    }

    private static Game NewGame(int seed, CardClass p1Class = CardClass.MAGE, CardClass p2Class = CardClass.WARRIOR, bool history = true)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            Player1HeroClass = p1Class,
            Player2HeroClass = p2Class,
            History = history,
            Logging = false,
            Player1Deck = deck.ToList(),
            Player2Deck = deck.ToList(),
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild
        });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray())
            {
                owner.HandZone.Remove(opening);
                owner.SetasideZone.Add(opening);
            }
            owner.BaseMana = 10;
        }
        return game;
    }

    private static IPlayable AddHand(Controller c, string id) => Generic.DrawCard(c, Cards.FromId(id));
    private static Minion Summon(Controller c, string id) => Core2026Proof.Summon(c, id);
    private static void End(Game g) => Check(g.Process(EndTurnTask.Any(g.CurrentPlayer)), "end turn accepted");

    private static IPlayable Play(Controller c, string id, ICharacter target = null)
    {
        var card = AddHand(c, id);
        Check(c.Game.Process(PlayCardTask.Any(c, card, target: target)), "play " + id);
        return card;
    }

    private static bool PickChoice(Game game, Controller owner, int pickId)
    {
        if (game.Resolution.HasSuspendedEffect)
        {
            var pending = game.GetPendingDecisions().Single(d => d.ControllerId == owner.Id);
            return game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, new[] { pickId }), out _);
        }
        return game.Process(ChooseTask.Pick(owner, pickId));
    }

    private static bool ApplyTask(Game game, PlayerTask task)
    {
        if (task is ChooseTask choose && game.Resolution.HasSuspendedEffect)
        {
            var pending = game.GetPendingDecisions().Single(d => d.ControllerId == choose.Controller.Id);
            return game.TryAnswer(new DecisionAnswer(pending.Id, pending.ControllerId, choose.Choices.ToArray()), out _);
        }
        return game.Process(task);
    }

    [GroupProof("wild-tourists")]
    internal static void Run()
    {
        // Preserve the SnapshotSchema layout fingerprint: engine types only, so it is the same on Mono and .NET (non-serialized SelectorSpec/GameConfig fields).
        const string mainFingerprint = "D30paBTOHRjinSnG0jQgUnClcncR0UAlJPO7twLhG7s=";
        Check(SabberStoneCore.Model.Snapshots.SnapshotSchema.Fingerprint == mainFingerprint,
            "SnapshotSchema.Fingerprint must match origin/main (got " + SabberStoneCore.Model.Snapshots.SnapshotSchema.Fingerprint + ")");
        DeckbuildingRulesChecks();
        ProfileSaveReloadChecks();
        MaestraCheck();
        HammCheck();
        RangerGillyCheck();
        RayllaCheck();
        ButtonsCheck();
        CarefreeCookieCheck();
        ArannaCheck();
        SummonerDarkmarrowCheck();
        SunsapperLynessaCheck();
        MistahVistahCheck();
        ChillinVoljinCheck();
        TurbulusCheck();
        PortalmancerSkylaCheck();
        AiSmartVoljinAndSoakCheck();
        Console.WriteLine("PASS wild-tourists: all 13 Tourists, deckbuilding rules, clone/snapshot, and AI soak");
    }

    private static void DeckbuildingRulesChecks()
    {
        foreach (var (id, owner, visited) in AllTourists)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented && card.Collectible && (int)card.Set == CardClassRules.TouristCardSet,
                id + " is an implemented collectible card in set 1905");
            Check(card.Class == owner && CardClassRules.IsTourist(card) && CardClassRules.TouristClass(card) == visited,
                id + " has exact owner " + owner + " and visited Tourist class " + visited);
        }

        // Valid Tourist + off-class set 1905 card (verified against facts metadata; works standalone on origin/main).
        var magePaladin1905 = new[] { "VAC_424", "VAC_558" }; // Raylla (Mage->Paladin) + Sea Shanty (Paladin, 1905)
        DeckbuildingRules.Validate(magePaladin1905, CardClass.MAGE, null, FormatType.FT_WILD, complete: false);
        Check(CardClassRules.IsAllowedInDeck(Cards.FromId("VAC_558"), CardClass.MAGE, CardClass.PALADIN),
            "Paladin 1905 card allowed in Mage deck with Paladin Tourist");

        // Reject 2 Tourists in the same deck (Mage: Raylla + Portalmancer Skyla).
        Reject(() => DeckbuildingRules.Validate(new[] { "VAC_424", "WORK_063" }, CardClass.MAGE, null, FormatType.FT_WILD, complete: false),
            "reject 2 Tourists in the same Mage deck");
        Reject(() => DeckbuildingRules.Validate(new[] { "VAC_424", "WORK_063" }, null, FormatType.FT_WILD, complete: false),
            "DeckbuildingRules.Validate rejects 2 Tourists even without heroClass");

        // Reject off-class Tourist (Warlock Darkmarrow in Mage).
        Reject(() => DeckbuildingRules.Validate(new[] { "VAC_503", "VAC_427" }, CardClass.MAGE, null, FormatType.FT_WILD, complete: false),
            "reject off-class Tourist in Mage");

        // Reject visited-class Tourist (Warlock Darkmarrow + DK Buttons).
        Reject(() => DeckbuildingRules.Validate(new[] { "VAC_503", "VAC_437" }, CardClass.WARLOCK, null, FormatType.FT_WILD, complete: false),
            "reject 2nd Tourist from visited class (Darkmarrow + Buttons)");
        Check(!CardClassRules.IsAllowedInDeck(Cards.FromId("VAC_437"), CardClass.WARLOCK, CardClass.DEATHKNIGHT),
            "Buttons (Tourist) is forbidden even when Warlock visits Death Knight");

        // Reject non-1905 off-class card even with a Tourist (Mage + Raylla + Paladin Consecration CS2_093).
        Reject(() => DeckbuildingRules.Validate(new[] { "VAC_424", "CS2_093" }, CardClass.MAGE, null, FormatType.FT_WILD, complete: false),
            "reject non-1905 Paladin card in Mage with Raylla");

        // Removing the Tourist invalidates off-class 1905 cards.
        Reject(() => DeckbuildingRules.Validate(new[] { "VAC_558" }, CardClass.MAGE, null, FormatType.FT_WILD, complete: false),
            "removing Raylla invalidates Paladin 1905 card in Mage");

        // Warlock visiting DK via Summoner Darkmarrow: standard 3-rune limit applies.
        // VAC_426 Eliza (1B+1F) + VAC_436 Brittlebone (1U) = 3 runes (legal).
        DeckbuildingRules.Validate(new[] { "VAC_503", "VAC_426", "VAC_436" }, CardClass.WARLOCK, null, FormatType.FT_WILD, complete: false);
        // VAC_513 Slippery Slope (2F) + WORK_070 Soul Searching (2U) = 4 runes (illegal).
        Reject(() => DeckbuildingRules.Validate(new[] { "VAC_503", "VAC_513", "WORK_070" }, CardClass.WARLOCK, null, FormatType.FT_WILD, complete: false),
            "Warlock + Darkmarrow rejects >3 DK runes (2F + 2U)");
        // VAC_426 Eliza (1B+1F) + WORK_070 Soul Searching (2U) = 4 runes (illegal).
        Reject(() => DeckbuildingRules.Validate(new[] { "VAC_503", "VAC_426", "WORK_070" }, CardClass.WARLOCK, null, FormatType.FT_WILD, complete: false),
            "Warlock + Darkmarrow rejects >3 DK runes (1B+1F + 2U)");

        // Sideboard compatibility: Hunter Ranger Gilly (Warrior Tourist) + King of the Underbelly sideboard.
        var beast = Cards.All.First(c => DeckbuildingRules.Eligible(DeckbuildingRules.Underbelly, c, FormatType.FT_WILD));
        DeckbuildingRules.Validate(new[] { "VAC_413", "VAC_341", "JAIL_831" }, CardClass.HUNTER,
            new Dictionary<string, string[]> { [DeckbuildingRules.Underbelly] = new[] { beast.Id } },
            FormatType.FT_WILD, complete: false);

        // Direct DeckbuildingRules.Bind checks via Game construction (constructed vs drafted/simulation exceptions).
        Game BindGame(CardClass heroClass, string[] deckIds, bool drafted = false, bool unrestricted = false) =>
            new Game(new GameConfig
            {
                RandomSeed = 99, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
                History = false, Logging = false, FormatType = FormatType.FT_WILD,
                Player1HeroClass = heroClass, Player2HeroClass = CardClass.MAGE,
                Player1Deck = deckIds.Select(Cards.FromId).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
                DraftedDecks = drafted, EnforceConstructedClasses = !unrestricted
            });
        // Valid Tourist + visited-class 1905 deck passes Bind.
        _ = BindGame(CardClass.MAGE, new[] { "VAC_424", "VAC_558" }.Concat(Enumerable.Repeat("CS2_182", 28)).ToArray());
        // Valid Warlock + Darkmarrow + 3 DK runes passes Bind.
        _ = BindGame(CardClass.WARLOCK, new[] { "VAC_503", "VAC_426", "VAC_436" }.Concat(Enumerable.Repeat("CS2_182", 27)).ToArray());
        // Invalid Tourist class mix (off-class Tourist / visited card without Tourist / non-1905 card) fails Bind.
        Reject(() => BindGame(CardClass.MAGE, new[] { "VAC_558" }.Concat(Enumerable.Repeat("CS2_182", 29)).ToArray()),
            "Bind rejects visited-class 1905 card without Tourist");
        Reject(() => BindGame(CardClass.MAGE, new[] { "VAC_503", "VAC_427" }.Concat(Enumerable.Repeat("CS2_182", 28)).ToArray()),
            "Bind rejects off-class Tourist");
        Reject(() => BindGame(CardClass.MAGE, new[] { "VAC_424", "CS2_093" }.Concat(Enumerable.Repeat("CS2_182", 28)).ToArray()),
            "Bind rejects non-1905 visited-class card");
        // Extra Tourist fails Bind.
        Reject(() => BindGame(CardClass.MAGE, new[] { "VAC_424", "WORK_063" }.Concat(Enumerable.Repeat("CS2_182", 28)).ToArray()),
            "Bind rejects extra Tourist in constructed deck");
        // Darkmarrow rune overflow (>3 runes) fails Bind.
        Reject(() => BindGame(CardClass.WARLOCK, new[] { "VAC_503", "VAC_513", "WORK_070" }.Concat(Enumerable.Repeat("CS2_182", 27)).ToArray()),
            "Bind rejects Warlock + Darkmarrow DK rune overflow");
        // Drafted and explicit simulation opt-out preserve unrestricted deck construction.
        _ = BindGame(CardClass.MAGE, new[] { "VAC_424", "WORK_063", "CS2_093" }.Concat(Enumerable.Repeat("CS2_182", 27)).ToArray(), drafted: true);
        _ = BindGame(CardClass.MAGE, new[] { "VAC_558", "CS2_093" }.Concat(Enumerable.Repeat("CS2_182", 28)).ToArray(), unrestricted: true);
    }

    private static void ProfileSaveReloadChecks()
    {
        // Only run full LocalProfile Wild save/reload assertions once Tourists are admitted.
        if (!LocalDecks.IsAdmittedWildCard("VAC_424")) return;

        // Isolated test-only admitted fixtures for visited-class 1905 cards (production wave 12 stays untouched).
        using var testAdmitted = LocalDecks.WithTestAdmittedWildCards("VAC_558", "VAC_426", "VAC_436", "VAC_513", "WORK_070");
        var temp = Directory.CreateTempSubdirectory("tourists-profile-");
        try
        {
            string path = Path.Combine(temp.FullName, "profile.xml");
            var options = new ProfileOptions { InfiniteDust = true };
            long deckId, dkDeckId;
            var neutralPairs = new[] {
                "CS2_179", "CS2_182", "CS2_200", "CS2_222", "CS2_120", "CS2_171", "CS2_172",
                "CS2_173", "EX1_015", "EX1_019", "EX1_096", "EX1_066", "EX1_007", "EX1_556"
            }.SelectMany(id => new[] { id, id }).ToArray(); // 28 cards
            var deckCards = new[] { "VAC_424", "VAC_558" }.Concat(neutralPairs).ToArray(); // 30 cards (Mage + Raylla + admitted Paladin 1905)
            var dkCards = new[] { "VAC_503", "VAC_426", "VAC_436" }.Concat(neutralPairs.Take(27)).ToArray(); // 30 cards (Warlock + Darkmarrow + 3 DK runes)
            Check(deckCards.Length == 30 && dkCards.Length == 30, "test Tourist decks have 30 cards");

            using (var p = new LocalProfile(path, options))
            {
                var seedCards = deckCards.Concat(dkCards).Concat(new[] { "VAC_513", "WORK_070", "WORK_063" });
                p.CommitChange(next =>
                {
                    foreach (var grp in seedCards.GroupBy(id => id, StringComparer.Ordinal))
                    {
                        var existing = next.Collection.SingleOrDefault(row => row.Id == grp.Key);
                        int need = Math.Min(grp.Count(), LocalEconomy.PlayableCap(Cards.FromId(grp.Key)));
                        if (existing == null) next.Collection.Add(new LocalCardCount { Id = grp.Key, Count = need, Acquired = need });
                        else
                        {
                            existing.Count = Math.Max(existing.Count, need);
                            existing.Acquired = Math.Max(existing.Acquired, need);
                        }
                    }
                    return true;
                });
                var draft = p.CreateDraft("Raylla Wild", "HERO_08", LocalProfile.WildFormat);
                deckId = draft.Id;
                p.SaveDraft(deckId, "Raylla Wild", "HERO_08", deckCards, draft.SortOrder, format: LocalProfile.WildFormat);
                Check(p.IsDeckComplete(deckId), "owned 30-card Mage + Raylla + visited Paladin 1905 deck is complete and playable");
                // Reject adding a second Tourist (WORK_063) to the same Mage deck.
                Reject(() => p.SaveDraft(deckId, "Two Tourists", "HERO_08", new[] { "VAC_424", "WORK_063" }, draft.SortOrder, format: LocalProfile.WildFormat),
                    "LocalProfile.SaveDraft rejects 2 Tourists in the same deck");
                // Reject off-class Tourist (VAC_503 in Mage).
                Reject(() => p.SaveDraft(deckId, "Wrong Tourist", "HERO_08", new[] { "VAC_503" }, draft.SortOrder, format: LocalProfile.WildFormat),
                    "LocalProfile.SaveDraft rejects off-class Tourist");

                // Warlock + Summoner Darkmarrow + admitted 3-rune DK 1905 cards saves cleanly; 4-rune overflow fails.
                var dkDraft = p.CreateDraft("Darkmarrow Wild", "HERO_07", LocalProfile.WildFormat);
                dkDeckId = dkDraft.Id;
                p.SaveDraft(dkDeckId, "Darkmarrow Wild", "HERO_07", dkCards, dkDraft.SortOrder, format: LocalProfile.WildFormat);
                Check(p.IsDeckComplete(dkDeckId), "owned 30-card Warlock + Darkmarrow + 3-rune DK 1905 deck is complete and playable");
                Reject(() => p.SaveDraft(dkDeckId, "Darkmarrow Overflow", "HERO_07", new[] { "VAC_503", "VAC_513", "WORK_070" }, dkDraft.SortOrder, format: LocalProfile.WildFormat),
                    "LocalProfile.SaveDraft rejects Warlock + Darkmarrow DK rune overflow (>3 runes)");
                Reject(() => p.SaveDraft(dkDeckId, "Darkmarrow Removed", "HERO_07", new[] { "VAC_426" }, dkDraft.SortOrder, format: LocalProfile.WildFormat),
                    "LocalProfile.SaveDraft rejects admitted DK 1905 card once Darkmarrow is removed");
            }
            using (var reloaded = new LocalProfile(path, options))
            {
                var saved = reloaded.GetDraft(deckId);
                Check(saved != null && saved.Format == LocalProfile.WildFormat && saved.Cards.Contains("VAC_424") && saved.Cards.Contains("VAC_558"),
                    "Wild Tourist + visited-class 1905 deck survives save/reload");
                Check(reloaded.IsDeckComplete(deckId), "reloaded Wild Tourist + visited-class 1905 deck remains complete");
                var built = LocalDecks.WildDraft(saved.Name, saved.Hero, saved.Cards.ToArray(), saved.Sideboards, complete: true);
                Check(built.Build().Count == 30, "reloaded Wild Tourist + visited-class 1905 deck builds cleanly");

                var savedDk = reloaded.GetDraft(dkDeckId);
                Check(savedDk != null && savedDk.Cards.Contains("VAC_503") && savedDk.Cards.Contains("VAC_426") && savedDk.Cards.Contains("VAC_436"),
                    "Warlock + Darkmarrow + 3-rune DK 1905 deck survives save/reload");
                Check(reloaded.IsDeckComplete(dkDeckId), "reloaded Darkmarrow 3-rune deck remains complete");

                // Deck-code round-trip via DeckSerializer for Mage + Raylla + admitted visited-class VAC_558 deck.
                var deckDto = new Deck
                {
                    HeroDbfId = Cards.FromId("HERO_08").AssetId,
                    Format = FormatType.FT_WILD,
                    CardDbfIds = saved.Cards.GroupBy(id => Cards.FromId(id).AssetId).ToDictionary(g => g.Key, g => g.Count())
                };
                string code = DeckSerializer.Serialize(deckDto, includeComments: false);
                var decoded = DeckSerializer.Deserialize(code);
                var decodedIds = decoded.CardDbfIds.SelectMany(kv => Enumerable.Repeat(Cards.FromAssetId(kv.Key).Id, kv.Value)).ToArray();
                Check(decoded.Format == FormatType.FT_WILD && decodedIds.Contains("VAC_424") && decodedIds.Contains("VAC_558") && decodedIds.Length == 30,
                    "Wild Tourist + visited-class 1905 deck survives DeckSerializer deck-code round-trip");
                Check(LocalDecks.WildDraft("RoundTrip", "HERO_08", decodedIds, null, complete: true).Build().Count == 30,
                    "deck-code round-tripped Wild Tourist + visited-class deck validates and builds");

                // Removing the Tourist while keeping the ADMITTED visited-class VAC_558 fails strictly due to missing Tourist!
                var withoutTouristKeepingVisited = saved.Cards.Where(id => id != "VAC_424").ToArray();
                Check(LocalDecks.IsAdmittedWildCard("VAC_558"), "VAC_558 is admitted inside test fixture scope");
                Reject(() => reloaded.SaveDraft(deckId, saved.Name, saved.Hero, withoutTouristKeepingVisited, saved.SortOrder, format: LocalProfile.WildFormat),
                    "removing Raylla while keeping admitted visited-class VAC_558 is rejected");
                Reject(() => LocalDecks.WildDraft("Removed Tourist", "HERO_08", withoutTouristKeepingVisited, null, complete: false),
                    "LocalDecks.WildDraft rejects admitted visited-class VAC_558 once Raylla is removed");
                var withoutTouristOrVisited = saved.Cards.Where(id => id != "VAC_424" && id != "VAC_558").ToArray();
                reloaded.SaveDraft(deckId, saved.Name, saved.Hero, withoutTouristOrVisited, saved.SortOrder, format: LocalProfile.WildFormat);
            }
            using (var afterRemoval = new LocalProfile(path, options))
            {
                var broken = afterRemoval.GetDraft(deckId);
                Check(broken != null && !broken.Cards.Contains("VAC_424") && !broken.Cards.Contains("VAC_558") && broken.Cards.Count == 28,
                    "stored Wild deck after removing Tourist and visited card reloads cleanly");
                Check(!afterRemoval.IsDeckComplete(deckId) && !string.IsNullOrEmpty(afterRemoval.NotPlayableReason(deckId)),
                    "removing the Tourist cleanly marks the Wild deck incomplete/unplayable");
            }
        }
        finally { temp.Delete(true); }
    }

    private static void MaestraCheck()
    {
        var g = NewGame(101, CardClass.ROGUE, CardClass.MAGE);
        var p1 = g.Player1;
        Play(p1, "VAC_336");
        Check(p1.Choice != null && p1.Choice.ChoiceType == ChoiceType.GENERAL && p1.Choice.Choices.Count == 3,
            "Maestra opens a 3-card Hero Discover");
        var offered = p1.Choice.Choices.Select(id => g.IdEntityDic[id].Card).ToArray();
        Check(offered.Select(c => c.Id).Distinct().Count() == 3, "Maestra offers 3 distinct Hero cards");
        foreach (var hero in offered)
        {
            Check(hero.Type == CardType.HERO && hero.Collectible && hero.Implemented && hero.Cost > 0,
                "Maestra offer is an implemented playable Hero card: " + hero.Id);
            Check(!SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds.Contains(hero.Id),
                "Maestra offer is from the past: " + hero.Id);
            Check(hero.Class != CardClass.NEUTRAL && !CardClassRules.IsAllowedInDeck(hero, CardClass.ROGUE),
                "Maestra offer is from another class (not Rogue or Neutral): " + hero.Id);
        }

        // Verify Clone and SaveSnapshot/LoadSnapshot mid-Discover!
        int pickId = p1.Choice.Choices[0];
        string expectedId = g.IdEntityDic[pickId].Card.Id;
        var clone = g.CloneExact();
        Check(PickChoice(clone, clone.Player1, pickId), "Maestra clone choice accepted");
        Check(clone.Player1.HandZone.Any(c => c.Card.Id == expectedId), "Maestra clone delivers chosen Hero");

        var snap = g.SaveSnapshot();
        var loaded = Game.LoadSnapshot(snap);
        Check(PickChoice(loaded, loaded.Player1, pickId), "Maestra snapshot choice accepted");
        Check(loaded.Player1.HandZone.Any(c => c.Card.Id == expectedId), "Maestra snapshot delivers chosen Hero");

        Check(PickChoice(g, p1, pickId), "Maestra live choice accepted");
        Check(p1.Choice == null && p1.HandZone.Any(c => c.Card.Id == expectedId), "Maestra puts chosen Hero in hand");
    }

    private static void HammCheck()
    {
        var g = NewGame(102, CardClass.WARRIOR, CardClass.MAGE);
        var p1 = g.Player1;
        var p2 = g.Player2;
        int enemyDeckBefore = p2.DeckZone.Count;
        var hamm = (Minion)Play(p1, "VAC_340");
        Check(hamm.HasTaunt && hamm.AttackDamage == 3 && hamm.Health == 3, "Hamm enters as 3/3 Taunt");
        End(g);
        Check(p2.DeckZone.Count == enemyDeckBefore - 2 && p2.GraveyardZone.Count == 1 && p2.HandZone.Count == 1,
            "Hamm eats one minion from enemy deck to graveyard at end of turn (and opponent draws 1 for turn)");
        Check(hamm.AttackDamage == 5 && hamm.Health == 5, "Hamm gains +2/+2 after eating");

        // No minions in enemy deck: does nothing.
        var g2 = NewGame(103, CardClass.WARRIOR, CardClass.MAGE);
        foreach (var card in g2.Player2.DeckZone.ToArray()) g2.Player2.DeckZone.Remove(card);
        Entity.FromCard(g2.Player2, Cards.FromId("CS2_029"), zone: g2.Player2.DeckZone); // Fireball (spell)
        var hamm2 = (Minion)Play(g2.Player1, "VAC_340");
        End(g2);
        Check(g2.Player2.GraveyardZone.Count == 0 && g2.Player2.HandZone.Any(c => c.Card.Id == "CS2_029")
            && hamm2.AttackDamage == 3 && hamm2.Health == 3,
            "Hamm does not eat spells and gains no stats when enemy deck has no minions");
    }

    private static void RangerGillyCheck()
    {
        var g = NewGame(104, CardClass.HUNTER, CardClass.WARRIOR);
        var p1 = g.Player1;
        var gilly = (Minion)Play(p1, "VAC_413");
        var spellInHand = AddHand(p1, "CS2_029");
        End(g);
        var croc = p1.HandZone.FirstOrDefault(c => c.Card.Id == "VAC_413t") as Minion;
        Check(croc != null && croc.Card.ATK == 2 && croc.Card.Health == 3, "Ranger Gilly adds 2/3 Island Crocolisk at end of turn");
        gilly.Destroy();
        g.DeathProcessingAndAuraUpdate();
        Check(croc.AttackDamage == 4 && croc.Health == 6, "Ranger Gilly Deathrattle buffs hand minion +2/+3");
        Check(spellInHand.AppliedEnchantments == null || spellInHand.AppliedEnchantments.All(e => e.Card.Id != "VAC_413e3"),
            "Ranger Gilly Deathrattle ignores spells");
    }

    private static void RayllaCheck()
    {
        var g = NewGame(105, CardClass.MAGE, CardClass.WARRIOR);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var raylla = (Minion)Play(p1, "VAC_424");
        Play(p1, "CS2_023"); // Arcane Intellect
        Check(p1.BoardZone.Count == 2, "Raylla summons a minion after friendly spell");
        var summoned = p1.BoardZone.Single(m => m.Id != raylla.Id);
        Check(summoned.Card.Cost == 2 && summoned.HasDivineShield, "Raylla summons a 2-Cost minion with Divine Shield");

        // Enemy spell does NOT trigger Raylla.
        End(g);
        Play(p2, "CS2_023");
        Check(p1.BoardZone.Count == 2, "Raylla ignores enemy spells");

        // Countered spell does NOT trigger Raylla.
        var g2 = NewGame(106, CardClass.MAGE, CardClass.MAGE);
        Play(g2.Player1, "EX1_287"); // Counterspell
        End(g2);
        var raylla2 = (Minion)Play(g2.Player2, "VAC_424");
        Play(g2.Player2, "CS2_023");
        Check(g2.Player2.BoardZone.Count == 1 && g2.Player2.BoardZone[0].Id == raylla2.Id,
            "Raylla does not trigger when a spell is Countered");
    }

    private static void ButtonsCheck()
    {
        var g = NewGame(107, CardClass.DEATHKNIGHT, CardClass.WARRIOR);
        var p1 = g.Player1;
        foreach (var card in p1.DeckZone.ToArray()) p1.DeckZone.Remove(card);
        // Put 2 Fire, 1 Frost, 1 Shadow, 1 school-less spell, and 1 minion into deck.
        Entity.FromCard(p1, Cards.FromId("CS2_029"), zone: p1.DeckZone); // Fireball (Fire)
        Entity.FromCard(p1, Cards.FromId("CS2_032"), zone: p1.DeckZone); // Flamestrike (Fire)
        Entity.FromCard(p1, Cards.FromId("CS2_024"), zone: p1.DeckZone); // Frostbolt (Frost)
        Entity.FromCard(p1, Cards.FromId("CS2_234"), zone: p1.DeckZone); // Shadow Word: Pain (Shadow)
        Entity.FromCard(p1, Cards.FromId("CS2_023"), zone: p1.DeckZone); // Arcane Intellect (Arcane)
        Entity.FromCard(p1, Cards.FromId("CS2_108"), zone: p1.DeckZone); // Execute (no spell school)
        Entity.FromCard(p1, Cards.FromId("CS2_182"), zone: p1.DeckZone); // Yeti (minion)

        Play(p1, "VAC_437");
        Check(p1.HandZone.Count == 4, "Buttons draws 1 spell of each of the 4 distinct schools present");
        var drawnSchools = p1.HandZone.Select(c => c[GameTag.SPELL_SCHOOL]).OrderBy(x => x).ToArray();
        Check(drawnSchools.Distinct().Count() == 4 && drawnSchools.All(s => s > 0),
            "every drawn spell has a distinct non-zero spell school");
        Check(p1.DeckZone.Any(c => c.Card.Id == "CS2_108"), "Buttons does not draw school-less spells");
        Check(p1.DeckZone.Count(c => c.Card.Id == "CS2_029" || c.Card.Id == "CS2_032") == 1,
            "Buttons draws only 1 Fire spell when 2 are in deck");
    }

    private static void CarefreeCookieCheck()
    {
        var g = NewGame(108, CardClass.SHAMAN, CardClass.MAGE);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var cookie = (Minion)Play(p1, "VAC_450");
        var yeti = Summon(p1, "CS2_182"); // 4-cost
        var enemy = Summon(p2, "CS2_182");

        enemy.Destroy();
        g.DeathProcessingAndAuraUpdate();
        Check(p1.BoardZone.Count == 2, "Carefree Cookie ignores enemy minion deaths");

        yeti.Destroy();
        g.DeathProcessingAndAuraUpdate();
        Check(p1.BoardZone.Count == 2, "Carefree Cookie summons a replacement when friendly minion dies");
        var summoned = p1.BoardZone.Single(m => m.Id != cookie.Id);
        Check(summoned.Card.Cost == 5, "Carefree Cookie summons a 5-Cost minion for a dead 4-Cost minion");

        // Cookie dying itself does NOT summon.
        cookie.Destroy();
        g.DeathProcessingAndAuraUpdate();
        Check(p1.BoardZone.Count == 1 && p1.BoardZone[0].Id == summoned.Id,
            "Carefree Cookie does not trigger on its own death");

        // Regression (caught live 2026-12-27): when an ENEMY minion attacks and kills a friendly minion,
        // CurrentEventData.EventSource is the enemy attacker; Cookie must inspect trigger target `t` (the dead minion).
        var g2 = NewGame(118, CardClass.SHAMAN, CardClass.MAGE);
        var p1b = g2.Player1;
        var p2b = g2.Player2;
        var cookie2 = (Minion)Play(p1b, "VAC_450");
        var victim = Summon(p1b, "WORK_013"); // 3-cost 3/3
        var attacker = Summon(p2b, "CS2_182"); // 4-cost 4/5
        End(g2);
        Check(g2.Process(MinionAttackTask.Any(p2b, attacker, victim)), "enemy Yeti attacks and kills Turbulus");
        Check(p1b.BoardZone.Count == 2, "Carefree Cookie summons when an enemy minion attacks and kills a friendly minion");
        var replacement = p1b.BoardZone.Single(m => m.Id != cookie2.Id);
        Check(replacement.Card.Cost == 4, "Carefree Cookie summons a 4-Cost minion for a 3-Cost minion killed by an enemy attack");
    }

    private static void ArannaCheck()
    {
        var g = NewGame(109, CardClass.DEMONHUNTER, CardClass.WARRIOR);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Play(p1, "VAC_501");
        p1.Hero.Armor = 5;
        int enemyHpBefore = p2.Hero.Health;

        // Self-damage on own turn redirects BEFORE Armor absorbs it!
        Play(p1, "EX1_319"); // Flame Imp: Battlecry deal 3 damage to your hero
        Check(p1.Hero.Armor == 5 && p1.Hero.Damage == 0, "Aranna redirects self-damage before Armor absorbs it");
        Check(p2.Hero.Health == enemyHpBefore - 3, "Aranna redirects 3 damage to the only enemy (enemy hero)");

        // Fatigue damage on own turn also redirects!
        foreach (var card in p1.DeckZone.ToArray()) p1.DeckZone.Remove(card);
        Generic.Draw(p1); // 1 fatigue damage
        Check(p1.Hero.Armor == 5 && p1.Hero.Damage == 0 && p2.Hero.Health == enemyHpBefore - 4,
            "Aranna redirects Fatigue damage on your turn");

        // Weapon attack recoil on own turn redirects!
        var enemyMinion = Summon(p2, "CS2_182"); // 4/5
        p1.Hero.AttackDamage = 2;
        Check(g.Process(HeroAttackTask.Any(p1, enemyMinion)), "hero attacks enemy minion");
        Check(p1.Hero.Armor == 5 && p1.Hero.Damage == 0, "Aranna redirects combat damage taken on your turn");
        int totalEnemyDamage = (enemyHpBefore - 4 - p2.Hero.Health) + (enemyMinion.Damage - 2);
        Check(totalEnemyDamage == 4, "4 redirected combat damage hit a random enemy");

        // Immune hero does NOT redirect.
        p1.Hero.IsImmune = true;
        int enemyHpBeforeImmune = p2.Hero.Health;
        int minionDmgBeforeImmune = enemyMinion.Damage;
        Generic.DamageCharFunc(p1.Hero, p1.Hero, 3, false);
        Check(p2.Hero.Health == enemyHpBeforeImmune && enemyMinion.Damage == minionDmgBeforeImmune,
            "Aranna does not redirect damage prevented by Immune");
        p1.Hero.IsImmune = false;

        // Opponent's turn does NOT redirect!
        End(g);
        Generic.DamageCharFunc(p2.Hero, p1.Hero, 3, false);
        Check(p1.Hero.Armor == 2, "Aranna does not redirect damage taken on opponent's turn");

        // Freezing attacker triggers Aranna's redirect: combat attribution is preserved and the actual recipient is Frozen!
        var gf = NewGame(122, CardClass.DEMONHUNTER, CardClass.MAGE);
        var fp1 = gf.Player1;
        var fp2 = gf.Player2;
        Play(fp1, "VAC_501");
        var waterEle = Summon(fp2, "CS2_033"); // 3/6 Freeze any character damaged by this minion
        fp1.Hero.AttackDamage = 2;
        int damageCountBefore = gf.HistoryFacts.Query.Damage().Count();
        Check(gf.Process(HeroAttackTask.Any(fp1, waterEle)), "hero attacks Freezing Water Elemental");
        Check(fp1.Hero.Damage == 0 && !fp1.Hero.IsFrozen,
            "Aranna redirects Water Elemental's Freeze recoil away from own hero");
        var redirectedHit = gf.HistoryFacts.Query.Damage().Skip(damageCountBefore)
            .Single(d => d.SourceId == waterEle.Id);
        var actualRecipient = (ICharacter)gf.IdEntityDic[redirectedHit.VictimId];
        Check(redirectedHit.Cause == HistoryDamageCause.Combat && redirectedHit.AttackId != 0 && redirectedHit.Amount == 3,
            "redirected recoil preserves Combat damage attribution and AttackId");
        Check(actualRecipient.Controller == fp2 && actualRecipient.IsFrozen,
            "actual enemy recipient of Aranna's redirected Freezing combat hit is Frozen");
    }

    private static void SummonerDarkmarrowCheck()
    {
        var g = NewGame(110, CardClass.WARLOCK, CardClass.MAGE);
        var p1 = g.Player1;
        Play(p1, "VAC_503");

        // Non-Deathrattle minion survives!
        var yeti = (Minion)Play(p1, "CS2_182");
        Check(yeti.Zone == p1.BoardZone && !yeti.IsDead, "Darkmarrow does not destroy non-Deathrattle minions");

        // Playing a Deathrattle minion (Loot Hoarder EX1_096: draw 1) destroys it AND triggers Deathrattle twice!
        int handBefore = p1.HandZone.Count;
        var hoarder = (Minion)Play(p1, "EX1_096");
        Check(hoarder.Zone == p1.GraveyardZone, "Darkmarrow destroys played Deathrattle minion");
        Check(p1.HandZone.Count == handBefore + 2, "Darkmarrow triggers its Deathrattle twice");
    }

    private static void SunsapperLynessaCheck()
    {
        var g = NewGame(111, CardClass.PALADIN, CardClass.WARRIOR);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Play(p1, "VAC_507");
        int hpBefore = p2.Hero.Health;

        // 2-cost spell (Frostbolt, 3 dmg) casts twice -> 6 damage!
        Play(p1, "CS2_024", p2.Hero);
        Check(p2.Hero.Health == hpBefore - 6, "Lynessa casts 2-cost spell twice");

        // 3-cost spell (Arcane Intellect, draw 2) casts once -> +2 cards!
        int handBefore = p1.HandZone.Count;
        Play(p1, "CS2_023");
        Check(p1.HandZone.Count == handBefore + 2, "Lynessa does not double 3-cost spells");

        // 3-cost spell discounted to 2 casts twice!
        p1.UsedMana = 0;
        var discounted = AddHand(p1, "CS2_023");
        SabberStoneCore.Enchants.Effects.ReduceCost(1).ApplyTo(discounted);
        Check(discounted.Cost == 2, "discounted spell costs 2");
        handBefore = p1.HandZone.Count - 1;
        Check(g.Process(PlayCardTask.Any(p1, discounted)), "play discounted 2-cost spell");
        Check(p1.HandZone.Count == handBefore + 4, "Lynessa doubles spell discounted to 2");

        // Second Lynessa does NOT triple-cast!
        p1.UsedMana = 0;
        Play(p1, "VAC_507");
        int hpBefore2 = p2.Hero.Health;
        Play(p1, "CS2_024", p2.Hero);
        Check(p2.Hero.Health == hpBefore2 - 6, "two Lynessas still cast twice, not thrice");
    }

    private static void MistahVistahCheck()
    {
        var g = NewGame(112, CardClass.DRUID, CardClass.WARRIOR);
        var p1 = g.Player1;
        var p2 = g.Player2;

        // Spell cast BEFORE Mistah Vistah must NOT be replayed.
        Play(p1, "CS2_023"); // Arcane Intellect before Mistah Vistah
        int handCountAfterPre = p1.HandZone.Count;

        Play(p1, "VAC_519");
        var vista = p1.SecretZone.SingleOrDefault(s => s.Card.Id == "VAC_519t3");
        Check(vista != null && vista.QuestTotalProgress == 3 && vista.QuestProgress == 0,
            "Mistah Vistah installs Scenic Vista Objective with 3-turn countdown");

        // Cast 1 spell on the same turn after Mistah Vistah (Claw CS2_005: +2 Attack, +2 Armor).
        p1.UsedMana = 0;
        Play(p1, "CS2_005");
        Check(p1.Hero.Armor == 2, "Claw grants 2 Armor immediately");
        End(g); // End P1 turn 1
        End(g); // End P2 turn 1 -> Start P1 turn 2 (tick 1/3)
        Check(vista.QuestProgress == 1 && vista.Zone == p1.SecretZone, "Scenic Vista ticks to 1/3");

        // Cast a second spell (CS2_005 Claw again) on turn 2.
        Play(p1, "CS2_005");
        Check(p1.Hero.Armor == 4, "second Claw grants 2 more Armor");

        // Clone and SaveSnapshot/LoadSnapshot mid-countdown!
        var clone = g.CloneExact();
        var snap = g.SaveSnapshot();
        var loaded = Game.LoadSnapshot(snap);

        foreach (var (label, branch) in new[] { ("live", g), ("clone", clone), ("loaded", loaded) })
        {
            End(branch); // End P1 turn 2
            End(branch); // End P2 turn 2 -> Start P1 turn 3 (tick 2/3)
            var v2 = branch.Player1.SecretZone.SingleOrDefault(s => s.Card.Id == "VAC_519t3");
            Check(v2 != null && v2.QuestProgress == 2,
                $"Scenic Vista ticks to 2/3 on {label} (v2={v2?.Card.Id}, prog={v2?.QuestProgress}, turn={branch.Turn})");
            int armorBefore = branch.Player1.Hero.Armor;
            int handBefore = branch.Player1.HandZone.Count;
            End(branch); // End P1 turn 3
            End(branch); // End P2 turn 3 -> Start P1 turn 4 (tick 3/3 -> REPLAY!)
            Check(!branch.Player1.SecretZone.Any(s => s.Card.Id == "VAC_519t3"),
                "Scenic Vista retires after 3rd turn");
            Check(branch.Player1.Hero.Armor == armorBefore + 4,
                "Scenic Vista replays both Claws (+4 Armor) and does not replay pre-Vistah Arcane Intellect");
            Check(branch.Player1.HandZone.Count == handBefore + 1,
                "only the regular start-of-turn draw occurred (pre-Vistah Arcane Intellect was not replayed)");
        }
    }

    private static void ChillinVoljinCheck()
    {
        // 0 minions on board -> skips gracefully with no choice.
        var g0 = NewGame(113, CardClass.PRIEST, CardClass.WARRIOR);
        Play(g0.Player1, "VAC_957");
        Check(g0.Player1.Choice == null && g0.Player1.BoardZone.Count == 1,
            "Vol'jin with 0 other minions skips Battlecry gracefully");

        // 1 minion on board -> skips gracefully (cannot choose self!).
        var g1 = NewGame(114, CardClass.PRIEST, CardClass.WARRIOR);
        Summon(g1.Player2, "CS2_182");
        Play(g1.Player1, "VAC_957");
        Check(g1.Player1.Choice == null && g1.Player1.BoardZone.Count == 1,
            "Vol'jin with only 1 other minion skips Battlecry and never targets himself");

        // 2+ minions on board: real 2-target swap, damaged minion health preserved as new max health, clone & snapshot mid-choice!
        var g = NewGame(115, CardClass.PRIEST, CardClass.WARRIOR);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var wisp = Summon(p1, "CS2_231"); // 1/1
        var ogre = Summon(p2, "CS2_200"); // 6/7
        ogre.Damage = 2; // currently 6/5
        var stealthedEnemy = Summon(p2, "CS2_182");
        stealthedEnemy.HasStealth = true;

        var voljin = (Minion)Play(p1, "VAC_957");
        Check(p1.Choice != null && p1.Choice.ChoiceType == ChoiceType.TARGET, "Vol'jin opens Target Choice 1");
        Check(p1.Choice.Choices.Contains(wisp.Id) && p1.Choice.Choices.Contains(ogre.Id)
            && !p1.Choice.Choices.Contains(voljin.Id) && !p1.Choice.Choices.Contains(stealthedEnemy.Id),
            "Target Choice 1 includes valid minions and excludes Vol'jin himself and enemy Stealth");

        Check(PickChoice(g, p1, wisp.Id), "pick first Vol'jin target");
        Check(p1.Choice != null && p1.Choice.ChoiceType == ChoiceType.TARGET, "Vol'jin opens Target Choice 2");
        Check(!p1.Choice.Choices.Contains(wisp.Id) && p1.Choice.Choices.Contains(ogre.Id) && !p1.Choice.Choices.Contains(voljin.Id),
            "Target Choice 2 excludes first pick and Vol'jin");

        // Clone and SaveSnapshot/LoadSnapshot between target 1 and target 2!
        var clone = g.CloneExact();
        var loaded = Game.LoadSnapshot(g.SaveSnapshot());
        foreach (var branch in new[] { g, clone, loaded })
        {
            Check(PickChoice(branch, branch.Player1, ogre.Id), "pick second Vol'jin target");
            Check(branch.Player1.Choice == null, "Vol'jin choice finishes cleanly");
            var m1 = (Minion)branch.IdEntityDic[wisp.Id];
            var m2 = (Minion)branch.IdEntityDic[ogre.Id];
            Check(m1.AttackDamage == 6 && m1.Health == 5 && m1.Damage == 0,
                "Wisp received damaged Ogre's 6/5 stats cleanly");
            Check(m2.AttackDamage == 1 && m2.Health == 1 && m2.Damage == 0,
                "Ogre received Wisp's 1/1 stats cleanly");
        }
    }

    private static void TurbulusCheck()
    {
        var g = NewGame(116, CardClass.SHAMAN, CardClass.WARRIOR);
        var p1 = g.Player1;
        foreach (var card in p1.DeckZone.ToArray()) p1.DeckZone.Remove(card);
        var boardBc = Summon(p1, "CS2_189"); // Elven Archer (Battlecry 1/1)
        var boardPlain = Summon(p1, "CS2_182"); // Yeti (no Battlecry 4/5)
        var boardDormant = Summon(p1, "CS2_189");
        boardDormant[GameTag.DORMANT] = 1;
        var handBc = (Minion)AddHand(p1, "CS2_189");
        var handPlain = (Minion)AddHand(p1, "CS2_182");
        var deckBc = (Minion)Entity.FromCard(p1, Cards.FromId("CS2_189"), zone: p1.DeckZone);
        var deckPlain = (Minion)Entity.FromCard(p1, Cards.FromId("CS2_182"), zone: p1.DeckZone);

        var turbulus = (Minion)Play(p1, "WORK_013");
        Check(turbulus.AttackDamage == 3 && turbulus.Health == 3, "Turbulus does not buff himself");
        Check(boardBc.AttackDamage == 2 && boardBc.Health == 2, "Turbulus buffs Battlecry minion on board");
        Check(boardPlain.AttackDamage == 4 && boardPlain.Health == 5, "Turbulus ignores non-Battlecry minion on board");
        Check(boardDormant.AttackDamage == 1 && boardDormant.Health == 1, "Turbulus skips Dormant minion via Interactable");
        Check(handBc.AttackDamage == 2 && handBc.Health == 2 && handPlain.AttackDamage == 4 && handPlain.Health == 5,
            "Turbulus buffs only Battlecry minions in hand");
        Check(deckBc.AttackDamage == 2 && deckBc.Health == 2 && deckPlain.AttackDamage == 4 && deckPlain.Health == 5,
            "Turbulus buffs only Battlecry minions in deck");
    }

    private static void PortalmancerSkylaCheck()
    {
        var g = NewGame(117, CardClass.MAGE, CardClass.WARRIOR);
        var p1 = g.Player1;
        var low = AddHand(p1, "CS2_024");  // Frostbolt (2)
        var mid = AddHand(p1, "CS2_029");  // Fireball (4)
        var high = AddHand(p1, "CS2_032"); // Flamestrike (7)
        Play(p1, "WORK_063");
        Check(low.Cost == 7 && mid.Cost == 4 && high.Cost == 2,
            "Skyla swaps lowest (2) and highest (7) Cost spells in hand, leaving middle untouched");

        // <2 spells -> no-op.
        var g2 = NewGame(118, CardClass.MAGE, CardClass.WARRIOR);
        var only = AddHand(g2.Player1, "CS2_029");
        Play(g2.Player1, "WORK_063");
        Check(only.Cost == 4, "Skyla is a no-op with only 1 spell in hand");
    }

    private static void AiSmartVoljinAndSoakCheck()
    {
        // 1. Smart AI targeting for Chillin' Vol'jin: swaps a friendly 1/1 with an enemy 6/7!
        var puzzle = NewGame(201, CardClass.PRIEST, CardClass.WARRIOR, history: false);
        var p1 = puzzle.Player1;
        var p2 = puzzle.Player2;
        var wisp = Summon(p1, "CS2_231"); // 1/1
        var ogre = Summon(p2, "CS2_200"); // 6/7
        var voljin = AddHand(p1, "VAC_957");
        Check(puzzle.Process(PlayCardTask.Any(p1, voljin)), "AI puzzle plays Vol'jin");
        var budget = new BotBudget(depth: 3, branch: 12, nodes: 200, milliseconds: 2000);
        int decisionIndex = 0;
        int steps = 0;
        while (p1.Choice != null && steps++ < 4)
        {
            var (task, _) = BotDriver.Decide(puzzle, p1.PlayerId, DeckStyle.Value,
                fair => PilotDecision.From(BotSearch.Choose(fair, budget)), ref decisionIndex);
            Check(task != null && ApplyTask(puzzle, task), "BotDriver picks legal Vol'jin target");
        }
        Check(p1.Choice == null && wisp.AttackDamage == 6 && wisp.Health == 7 && ogre.AttackDamage == 1 && ogre.Health == 1,
            "AI smartly swaps friendly 1/1 with enemy 6/7 via Chillin' Vol'jin");

        // 2. Automated Player + NPC AI soak exercising ALL 13 Tourists across validated class-legal 1-Tourist decks!
        string[] allTouristIds =
        {
            "VAC_336", "VAC_340", "VAC_413", "VAC_424", "VAC_437", "VAC_450", "VAC_501",
            "VAC_503", "VAC_507", "VAC_519", "VAC_957", "WORK_013", "WORK_063"
        };
        var neutralFill = new[] {
            "CS2_182", "CS2_189", "EX1_096", "CS2_222", "CS2_231", "CS2_200", "CS2_172", "CS2_173",
            "CS2_120", "CS2_179", "CS2_118", "EX1_066", "CS2_171", "EX1_015", "EX1_019"
        };
        var classSpells = new Dictionary<CardClass, string[]>
        {
            [CardClass.MAGE] = new[] { "CS2_024", "CS2_029" },
            [CardClass.PALADIN] = new[] { "CS2_087", "CS2_092" },
            [CardClass.PRIEST] = new[] { "CS1_130", "CS2_004" },
            [CardClass.WARLOCK] = new[] { "EX1_302", "CS2_062" },
            [CardClass.HUNTER] = new[] { "DS1_184", "EX1_538" },
            [CardClass.WARRIOR] = new[] { "CS2_108", "EX1_400" },
            [CardClass.DRUID] = new[] { "CS2_005", "CS2_008" },
            [CardClass.ROGUE] = new[] { "CS2_072", "CS2_073" },
            [CardClass.SHAMAN] = new[] { "EX1_238", "CS2_045" },
            [CardClass.DEMONHUNTER] = new[] { "BT_351", "BT_491" },
            [CardClass.DEATHKNIGHT] = new[] { "RLK_015", "RLK_024" }
        };
        List<Card> BuildLegalTouristDeck(string touristId, out CardClass heroClass)
        {
            var tourist = Cards.FromId(touristId);
            heroClass = tourist.Class;
            var spells = classSpells.TryGetValue(heroClass, out var s) ? s : Array.Empty<string>();
            var ids = new[] { touristId }
                .Concat(spells)
                .Concat(neutralFill.SelectMany(id => new[] { id, id }))
                .Take(30).ToArray();
            DeckbuildingRules.Validate(ids, heroClass, null, FormatType.FT_WILD, complete: true);
            return ids.Select(Cards.FromId).ToList();
        }
        var soakBudget = new BotBudget(depth: 2, branch: 6, nodes: 48, milliseconds: 400);
        var played = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < allTouristIds.Length; i++)
        {
            string p1Tourist = allTouristIds[i];
            string p2Tourist = allTouristIds[(i + 1) % allTouristIds.Length];
            var d1 = BuildLegalTouristDeck(p1Tourist, out var p1Class);
            var d2 = BuildLegalTouristDeck(p2Tourist, out var p2Class);
            var soak = new Game(new GameConfig
            {
                RandomSeed = 300 + i,
                StartPlayer = 1,
                Shuffle = true,
                SkipMulligan = true,
                Player1HeroClass = p1Class,
                Player2HeroClass = p2Class,
                History = false,
                Logging = false,
                Player1Deck = d1,
                Player2Deck = d2,
                FormatType = FormatType.FT_WILD,
                PoolFormat = GenerationFormat.Wild
            });
            soak.StartGame();
            // Draw the existing Tourist entity from deck (skipping if already in opening hand), keeping 1 Tourist per seat!
            static void DrawExistingTourist(Controller player, string touristId)
            {
                if (!player.HandZone.Any(c => c.Card.Id == touristId))
                {
                    var deckCopy = player.DeckZone.Single(c => c.Card.Id == touristId);
                    Generic.Draw(player, deckCopy);
                }
                Check(player.HandZone.Count(c => c.Card.Id == touristId) == 1
                    && player.DeckZone.Count(c => c.Card.Id == touristId) == 0,
                    "soak preserves exactly one " + touristId + " entity per seat");
            }
            DrawExistingTourist(soak.Player1, p1Tourist);
            DrawExistingTourist(soak.Player2, p2Tourist);
            soak.Player1.BaseMana = 8;
            soak.Player2.BaseMana = 8;

            int actions = 0;
            int soakDecision = 0;
            while (soak.State == State.RUNNING && actions < 40 && soak.Turn < 12)
            {
                var active = soak.Player1.Choice != null ? soak.Player1
                    : soak.Player2.Choice != null ? soak.Player2
                    : soak.CurrentPlayer;
                var (task, _) = BotDriver.Decide(soak, active.PlayerId, DeckStyle.Value,
                    fair => PilotDecision.From(BotSearch.Choose(fair, soakBudget)), ref soakDecision);
                task ??= active.Options().First();
                if (task is PlayCardTask pct && pct.Source != null && allTouristIds.Contains(pct.Source.Card.Id))
                    played.Add(pct.Source.Card.Id);
                Check(ApplyTask(soak, task), "soak action accepted for " + p1Tourist + " at step " + actions);
                actions++;
            }
        }
        Check(played.Count == 13, "AI soak actively played all 13 Tourists across matches (played=" + played.Count + "/13, missing="
            + string.Join(",", allTouristIds.Except(played)) + ")");
    }
}
