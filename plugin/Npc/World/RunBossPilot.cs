using System;
using System.IO;
using System.Linq;
using SabberStoneCore.Model;

// A mission keeps its client presentation and uses the shared NPC planner with its own deck.
internal static class RunBossPilot
{
    private static readonly Personality Mission = new Personality(0, 0, 0, 0, new EmoteProfile(0, 0), .35, 0, 0);

    // The shipped skill tiers (data/npc/skills-v1.json), read once from the embedded copy. A boss met while no opponent world
    // is installed scales by round and difficulty from these, as one met with a world does from the world's. Null in a host
    // that embeds no copy (the test harness passes its own catalog).
    private static bool shippedRead;
    private static SkillCatalog shipped;
    internal static SkillCatalog Shipped
    {
        get
        {
            if (!shippedRead) { shippedRead = true; shipped = ReadShipped(); }
            return shipped;
        }
    }

    private static SkillCatalog ReadShipped()
    {
        using (var stream = typeof(RunBossPilot).Assembly.GetManifestResourceStream(SkillCatalog.ResourceName))
        {
            if (stream == null) return null;
            using (var reader = new StreamReader(stream)) return SkillCatalog.Parse(reader.ReadToEnd());
        }
    }

    internal static IFrameSlicedGoldenPilot Create(EncounterSpec encounter, int seed, string difficultyId,
        SkillCatalog catalog, out NpcProfile profile, bool live = false)
    {
        string hero = encounter.NpcHero;
        string id = "run-boss:" + hero;
        int round = Math.Max(1, Math.Min(8, encounter.PlayerBossesDefeated + 1));
        var deck = new NpcDeckEntry(id, 1, encounter.NpcName ?? Cards.FromId(hero).Name, Cards.FromId(hero).Class.ToString(),
            hero, "run", "admitted", null, new NpcDeckTags(DeckArchetype.Midrange, 3, 3, 0, 3, LadderBand.Bronze, LadderBand.Legend),
            null, encounter.NpcDeck.GroupBy(card => card, StringComparer.Ordinal).Select(cards => new NpcDeckCard(cards.Key, cards.Count())),
            Array.Empty<NpcDeckSideboard>());
        // With an empty deck, Derive supplies the same baseline weights and empty card rules.
        DeckPlan plan = AutoDeckPlan.Derive(deck);
        SkillCatalog tiers = catalog ?? Shipped;
        SkillProfile skill = null;
        if (tiers?.Tiers.Count > 0)
        {
            int tier = (round - 1) * (tiers.Tiers.Count - 1) / 7;
            int position = (round - 1) * LadderRules.LegendIndex / 7;
            skill = NpcDifficulties.Find(difficultyId).Apply(tiers.Tiers[tier], tiers.Tiers[0], position);
        }
        var budget = skill?.Budget ?? NpcCatalog.All[0].Budget;
        if (live)
        {
            var master = tiers?.Find("master")?.Budget ?? NpcCatalog.All[0].Budget;
            if (budget.PlanNodes > master.PlanNodes || budget.TurnNodes > master.TurnNodes) budget = master;
            budget = new Budget(budget.TurnNodes, budget.PlanNodes, budget.LethalNodes, budget.ReplyK, budget.ReplyL,
                budget.ReplyR, budget.OwnBeamWidth, budget.Dedupe, 10, budget.TurnWallSeconds, budget.Brain, 2.75);
            if (skill != null) skill = new SkillProfile(skill.Id, skill.Tier, skill.RatingMin, skill.RatingMax, budget,
                skill.Temperature, skill.TopN, skill.ReplyBlendScale, skill.Mistakes, skill.SoftmaxMaxValueLoss)
                { PersonalityStyle = skill.PersonalityStyle };
        }
        profile = new NpcProfile(id, 1, deck.Name, deck.Id, null, 0, Mission, budget, plan.Id);
        return skill == null ? (IFrameSlicedGoldenPilot)new GoldenPilot(profile, plan) : SkilledPilot.Wrap(profile, skill, seed, plan);
    }
}
