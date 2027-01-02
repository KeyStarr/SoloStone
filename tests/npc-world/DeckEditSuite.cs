using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using SabberStoneCore.Model;

// Player-authored opponent decks: overlay semantics, weights, automatic-plan selection and quarantine.
internal static class DeckEditSuite
{
    private static NpcDeckBaseCatalogs Base()
    {
        return new NpcDeckBaseCatalogs(NpcDeckLibrary.Parse(Program.Data("decks-v1.json")),
            CasualDeckCatalog.Parse(Program.Data("casual-decks-v1.json")),
            NpcDeckLibrary.Parse(Program.Data("wild-decks-v1.json")),
            NpcDeckLibrary.Parse(Program.Data("classic-decks-v1.json")));
    }

    internal static void Run()
    {
        var baselines = Base();
        var baseBook = new NpcDeckBook();
        var untouched = NpcDeckOverlay.Apply(baselines, baseBook);
        Program.Require(untouched.Issues.Count == 0, "empty edit book applies cleanly");
        Program.Require(untouched.StandardRanked.Decks.Select(d => d.Id).SequenceEqual(baselines.StandardRanked.Decks.Select(d => d.Id)),
            "empty edit book preserves the standard library order");
        Program.Require(untouched.Wild.Decks.All(d => d.MatchWeight == 1 && d.PlanSource == NpcPlanSource.BuiltIn),
            "unmodified decks keep weight 1 and their built-in plan source");
        Program.Require(untouched.StandardCasual.HostDeck.Count == baselines.StandardCasual.HostDeck.Count,
            "empty edit book preserves standard causal host mappings");
        Program.Require(NpcDeckWorldRules.MissingStandardClasses(baselines, untouched.StandardRanked).Count == 0,
            "the untouched standard library covers every class");
        var smallestClass = baselines.StandardRanked.Admitted.GroupBy(deck => deck.Class).OrderBy(group => group.Count()).First();
        var classDeletes = new NpcDeckBook();
        foreach (NpcDeckEntry deck in smallestClass) classDeletes.Changes.Add(new NpcDeckChange { Id = deck.Id, Format = "Standard", Kind = "delete" });
        var withoutClass = NpcDeckOverlay.Apply(baselines, classDeletes);
        Program.Require(withoutClass.Issues.Count == 0 && NpcDeckWorldRules.MissingStandardClasses(baselines, withoutClass.StandardRanked)
            .SequenceEqual(new[] { smallestClass.Key }), "deleting the last standard deck of a class is reported by the world-class guard");

        var hand = baselines.StandardRanked.Find("npc-pure-paladin");
        Program.Require(hand != null && hand.PlanId != null, "pure paladin fixture uses a hand-written plan");
        var weightOnly = ApplyWeight(baselines, hand.Id, 9);
        var weighted = weightOnly.StandardRanked.Find(hand.Id);
        Program.Require(weightOnly.Issues.Count == 0 && weighted.MatchWeight == 9,
            "weight-only edit applies its weight: " + string.Join("; ", weightOnly.Issues));
        Program.Require(weighted.PlanSource == NpcPlanSource.BuiltIn && weighted.PlanId == hand.PlanId && weighted.Origin == hand.Origin
            && weighted.Cards.Select(c => c.Id + ":" + c.Count).SequenceEqual(hand.Cards.Select(c => c.Id + ":" + c.Count)),
            "weight-only edit preserves the cards and the hand-written plan");
        Program.Require(weighted.Version == hand.Version + 1, "an edit advances the deck version");

        var rename = NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = hand.Id, Format = "Standard", Kind = "edit", Name = "My Paladins" } }
        });
        Program.Require(rename.Issues.Count == 0 && rename.StandardRanked.Find(hand.Id).Name == "My Paladins"
            && rename.StandardRanked.Find(hand.Id).PlanSource == NpcPlanSource.BuiltIn,
            "a rename preserves a hand-written plan");

        var cardEdit = ApplyCards(baselines, hand.Id, hand.Cards);
        var edited = cardEdit.StandardRanked.Find(hand.Id);
        Program.Require(cardEdit.Issues.Count == 0 && edited.Origin == "custom" && edited.PlanSource == NpcPlanSource.Auto
            && edited.PlanId == null, "a card edit switches the deck to automatic planning: " + string.Join("; ", cardEdit.Issues));
        Program.Require(edited.EffectivePlanId == AutoDeckPlan.PlanIdFor(hand.Id), "automatic plan id follows the edited cards");
        var editedPlan = cardEdit.StandardRanked.PlanFor(edited.EffectivePlanId);
        Program.Require(editedPlan != null && editedPlan.Hints.Count == 0, "a card-edited hand-tuned deck no longer applies stale hints");

        var styleEdit = NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = hand.Id, Format = "Standard", Kind = "edit", Archetype = "Aggro" } }
        });
        var aggressive = styleEdit.StandardRanked.Find(hand.Id);
        Program.Require(styleEdit.Issues.Count == 0 && aggressive.Tags.Archetype == DeckArchetype.Aggro
            && aggressive.Tags.PowerTier == hand.Tags.PowerTier && aggressive.PlanSource == NpcPlanSource.Auto
            && aggressive.PlanId == null, "a style edit switches to auto while preserving non-style tags");

        if (ClassicCompatibility.Enabled)
        {
            var classicId = baselines.Classic.Decks.First(d => d.Admission == "admitted" && d.Id.StartsWith("npc-classic-", StringComparison.Ordinal)).Id;
            var classicBase = baselines.Classic.Find(classicId);
            bool builds = false;
            try { NpcDeckLibrary.ToLocalDeck(classicBase, classicBase.Name).Build(); builds = true; }
            catch (Exception) { builds = false; }
            if (builds)
            {
                var classicEdit = ApplyCards(baselines, classicId, classicBase.Cards, "Classic");
                var classicEdited = classicEdit.Classic.Find(classicId);
                Program.Require(classicEdit.Issues.Count == 0 && classicEdited != null && classicEdited.PlanSource == NpcPlanSource.Auto
                    && AutoDeckPlan.Derive(classicEdited).Id == AutoDeckPlan.PlanIdFor(classicId),
                    "a card-edited classic deck derives without the classic overlay: " + string.Join("; ", classicEdit.Issues)
                    + " source=" + (classicEdited == null ? "missing" : classicEdited.PlanSource.ToString()));
            }
        }

        var custom = NpcDeckOverlay.Apply(baselines, new NpcDeckBook { Changes = { CustomFrom(hand, "npc-user-editstest0001", "My AI Paladins", 5) } });
        var made = custom.StandardRanked.Find("npc-user-editstest0001");
        Program.Require(custom.Issues.Count == 0 && made != null && made.Origin == "custom" && made.PlanSource == NpcPlanSource.Auto
            && made.MatchWeight == 5 && !made.IsClassic && !made.IsWild && made.Admission == "admitted",
            "custom standard deck applies with auto plan and its weight: " + string.Join("; ", custom.Issues));
        Program.Require(made.Cards.Select(c => c.Id + ":" + c.Count).SequenceEqual(hand.Cards.Select(c => c.Id + ":" + c.Count))
            && NpcDeckLibrary.ToLocalDeck(made, "Tester").Build().Count == 30, "custom deck builds with its cards");

        var delete = NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = hand.Id, Format = "Standard", Kind = "delete" } }
        });
        Program.Require(delete.Issues.Count == 0 && delete.StandardRanked.Find(hand.Id) == null, "delete removes a built-in deck");
        Program.Require(NpcDeckOverlay.Apply(baselines, baseBook).StandardRanked.Find(hand.Id) != null, "restore brings it back from the base");

        var deletedCasualHost = baselines.StandardCasual.HostDeck.First();
        var casualDelete = NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = deletedCasualHost.Value, Format = "Standard", Kind = "delete" } }
        });
        Program.Require(casualDelete.Issues.Count == 0 && casualDelete.StandardCasual.Library.Find(deletedCasualHost.Value) == null
            && !casualDelete.StandardCasual.HostDeck.ContainsKey(deletedCasualHost.Key), "deleting a casual host drops its mapping");

        var wrongHero = CustomFrom(hand, "npc-user-editstest0003", "Wrong Hero", 1);
        wrongHero.Hero = "HERO_01";
        var invalid = NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = {
                new NpcDeckChange { Id = "npc-does-not-exist", Format = "Standard", Kind = "delete" },
                new NpcDeckChange { Id = hand.Id, Format = "Standard", Kind = "edit", MatchWeight = 0 },
                CustomWith(hand, "npc-user-editstest0002", "Bad", rows => rows[0][ "id" ] = "NOT_A_REAL_CARD"),
                wrongHero
            }
        });
        Program.Require(invalid.Issues.Count >= 3 && invalid.StandardRanked.Find("npc-does-not-exist") == null,
            "bad edits are quarantined and reported");
        Program.Require(invalid.StandardRanked.Find(hand.Id) != null && invalid.StandardRanked.Find(hand.Id).MatchWeight == hand.MatchWeight,
            "a rejected edit leaves the base deck untouched");

        var malformed = NpcDeckBook.Parse("<NpcDeckBook><Changes><Change>", out string parseError);
        Program.Require(malformed == null && parseError != null, "malformed book XML is rejected");
        var book = new NpcDeckBook { Changes = { CustomFrom(hand, "npc-user-editstest0004", "Round Trip", 4), CustomFrom(hand, "npc-user-editstest0005", "Second", 2) } };
        string xml = NpcDeckBook.Serialize(book);
        var parsed = NpcDeckBook.Parse(xml, out string roundTripError);
        Program.Require(roundTripError == null && parsed.Changes.Count == 2 && parsed.Changes[0].MatchWeight == 4
            && parsed.Changes[0].Cards.Count == hand.Cards.Count, "book XML round-trips");

        var wild = baselines.Wild.Decks.First(d => d.Admission == "admitted" && !d.IsClassic);
        var wildCustom = NpcDeckOverlay.Apply(baselines, new NpcDeckBook { Changes = { CustomFrom(wild, "npc-wild-user-editstest0001", "Wild Edit", 3) } });
        Program.Require(wildCustom.Issues.Count == 0 && wildCustom.Wild.Find("npc-wild-user-editstest0001") != null
            && wildCustom.Wild.Find("npc-wild-user-editstest0001").IsWild, "custom wild id classified as wild");
        WeightSelection(baselines);
        CasualRotationWeight(baselines);
        Console.WriteLine("PASS deck edits: weights, styles, auto-plan switch, custom/delete/restore and quarantine");
    }

    private static NpcWorld StandardWorld(NpcDeckLibrary ranked, NpcDeckBaseCatalogs baselines)
    {
        return NpcWorld.Generate(new NpcWorldCatalogs(baselines.StandardCasual.MergeInto(ranked),
            SkillCatalog.Parse(Program.Data("skills-v1.json")), PersonalityCatalog.Parse(Program.Data("personalities-v1.json")),
            NpcNotables.Parse(Program.Data("notables-v1.json")), NpcNameTables.Parse(Program.Data("names-v1.json")),
            NpcCosmeticPool.Parse(Program.Data("cosmetics-v1.json"))));
    }

    private static void WeightSelection(NpcDeckBaseCatalogs baselines)
    {
        NpcDeckEntry plain = baselines.StandardRanked.Decks.First(deck => deck.Admission == "admitted" && deck.Tags.Allows(LadderBand.Bronze));
        NpcDeckEntry heavy = NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = plain.Id, Format = "Standard", Kind = "edit", MatchWeight = 100 } }
        }).StandardRanked.Find(plain.Id);
        foreach (DeckTaste taste in Enum.GetValues(typeof(DeckTaste)))
            Program.Require(Math.Abs(NpcPopulationRules.DeckWeight(taste, heavy) - 100 * NpcPopulationRules.DeckWeight(taste, plain)) < 1e-9,
                "match weight multiplies ownership weight for " + taste);
        var baseWorld = StandardWorld(baselines.StandardRanked, baselines);
        var heavyWorld = StandardWorld(NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = plain.Id, Format = "Standard", Kind = "edit", MatchWeight = 100 } }
        }).StandardRanked, baselines);
        int baseOwners = baseWorld.All.Count(npc => npc.DeckIds.Contains(plain.Id));
        int heavyOwners = heavyWorld.All.Count(npc => npc.DeckIds.Contains(plain.Id));
        Program.Require(heavyOwners >= baseOwners && heavyOwners > 0, "a high-weight deck keeps or gains owners (" + baseOwners + " -> " + heavyOwners + ")");
        int basePicks = 0, heavyPicks = 0;
        var baseMm = new LadderMatchmaker(baseWorld, null, SyntheticNpcWorld.StubProfile);
        var heavyMm = new LadderMatchmaker(heavyWorld, null, SyntheticNpcWorld.StubProfile);
        for (int seed = 1; seed <= 1500; seed++)
        {
            if (baseMm.Choose(new MatchRequest(seed, 0, 0, 1000, null, null)).Encounter.Deck.Id == plain.Id) basePicks++;
            if (heavyMm.Choose(new MatchRequest(seed, 0, 0, 1000, null, null)).Encounter.Deck.Id == plain.Id) heavyPicks++;
        }
        Program.Require(heavyPicks > basePicks, "a high-weight deck is matched more often (" + basePicks + " -> " + heavyPicks + ")");
    }

    private static void CasualRotationWeight(NpcDeckBaseCatalogs baselines)
    {
        NpcDeckEntry target = baselines.StandardCasual.Decks.First(deck => deck.Admission == "casual");
        var edited = NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = target.Id, Format = "Standard", Kind = "edit", MatchWeight = 100 } }
        });
        NpcWorld world = StandardWorld(baselines.StandardRanked, baselines);
        var baseCasual = new CasualMatchmaker(world, baselines.StandardCasual, null, null, SyntheticNpcWorld.StubProfile);
        var heavyCasual = new CasualMatchmaker(world, edited.StandardCasual, null, null, SyntheticNpcWorld.StubProfile);
        int baseIncluded = 0, heavyIncluded = 0;
        foreach (NpcIdentity npc in world.All)
        {
            if (baselines.StandardCasual.HostDeck.TryGetValue(npc.Id, out string hosted) && hosted == target.Id) continue;
            if (baseCasual.CasualDecksFor(npc).Count == 0) continue;
            if (baseCasual.CasualDecksFor(npc).Any(deck => deck.Id == target.Id)) baseIncluded++;
            if (heavyCasual.CasualDecksFor(npc).Any(deck => deck.Id == target.Id)) heavyIncluded++;
        }
        Program.Require(heavyIncluded > baseIncluded, "a high-weight casual deck enters more rotation pools (" + baseIncluded + " -> " + heavyIncluded + ")");
    }

    private static NpcDeckEffectiveCatalogs ApplyWeight(NpcDeckBaseCatalogs baselines, string id, int weight)
    {
        return NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = id, Format = "Standard", Kind = "edit", MatchWeight = weight } }
        });
    }

    private static NpcDeckEffectiveCatalogs ApplyCards(NpcDeckBaseCatalogs baselines, string id, IEnumerable<NpcDeckCard> cards, string format = "Standard")
    {
        return NpcDeckOverlay.Apply(baselines, new NpcDeckBook {
            Changes = { new NpcDeckChange { Id = id, Format = format, Kind = "edit", Cards = Rows(cards) } }
        });
    }

    private static NpcDeckChange CustomFrom(NpcDeckEntry source, string id, string name, int weight)
    {
        return new NpcDeckChange {
            Id = id, Format = source.IsClassic ? "Classic" : source.IsWild ? "Wild" : "Standard", Kind = "custom",
            Name = name, ClassName = source.Class, Hero = source.Hero, Admission = "admitted", MatchWeight = weight,
            Tags = NpcDeckTagRow.From(source.Tags), Cards = Rows(source.Cards), Sideboards = SideboardRows(source)
        };
    }

    private static NpcDeckChange CustomWith(NpcDeckEntry source, string id, string name, Action<List<Dictionary<string, object>>> mutate)
    {
        var rows = source.Cards.Select(card => new Dictionary<string, object> { ["id"] = card.Id, ["count"] = card.Count }).ToList();
        mutate(rows);
        return new NpcDeckChange {
            Id = id, Format = "Standard", Kind = "custom", Name = name, ClassName = source.Class, Hero = source.Hero,
            Admission = "admitted", MatchWeight = 1, Tags = NpcDeckTagRow.From(source.Tags),
            Cards = rows.Select(row => new NpcDeckCardRow((string)row["id"], (int)row["count"])).ToList()
        };
    }

    private static List<NpcDeckCardRow> Rows(IEnumerable<NpcDeckCard> cards) =>
        cards.Select(card => new NpcDeckCardRow(card.Id, card.Count)).ToList();

    private static List<NpcDeckSideboardRow> SideboardRows(NpcDeckEntry source) => source.Sideboards.Select(board =>
        new NpcDeckSideboardRow { Owner = board.Owner, Cards = board.Cards.Select(card => new NpcDeckCardRow(card.Id, card.Count)).ToList() }).ToList();
}
