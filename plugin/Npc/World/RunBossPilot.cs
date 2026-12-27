using System;
using System.IO;
using System.Linq;
using SabberStoneCore.Model;

// A mission keeps its client presentation and uses the shared NPC planner with its own deck. An encounter with an
// NpcPersonalityId (Duels duelists) instead plays like a ladder NPC: the shared personality archetype supplies pacing,
// reply risk, concessions and emotes, and its evaluation style rides on the round/difficulty skill.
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

    // The shipped personality archetypes (data/npc/personalities-v1.json), same embedded-copy fallback as Shipped.
    private static bool shippedPersonalitiesRead;
    private static PersonalityCatalog shippedPersonalities;
    internal static PersonalityCatalog ShippedPersonalities
    {
        get
        {
            if (!shippedPersonalitiesRead)
            {
                shippedPersonalitiesRead = true;
                using (var stream = typeof(RunBossPilot).Assembly.GetManifestResourceStream(PersonalityCatalog.ResourceName))
                    if (stream != null) using (var reader = new StreamReader(stream))
                        shippedPersonalities = PersonalityCatalog.Parse(reader.ReadToEnd());
            }
            return shippedPersonalities;
        }
    }

    private static DeckArchetype ParseArchetype(string style)
    {
        switch (style)
        {
            case "AGGRO": return DeckArchetype.Aggro;
            case "TEMPO": return DeckArchetype.Tempo;
            case "CONTROL": return DeckArchetype.Control;
            case "COMBO": return DeckArchetype.Combo;
            default: return DeckArchetype.Midrange;
        }
    }

    internal static IFrameSlicedGoldenPilot Create(EncounterSpec encounter, int seed, string difficultyId,
        SkillCatalog catalog, PersonalityCatalog personalities, out NpcProfile profile)
    {
        string hero = encounter.NpcHero;
        string id = "run-boss:" + hero;
        int maxRounds = encounter.MaxWins > 1 ? encounter.MaxWins : 8;
        int round = Math.Max(1, Math.Min(maxRounds, encounter.PlayerBossesDefeated + 1));
        DeckArchetype archetype = ParseArchetype(encounter.NpcArchetype);
        var deck = new NpcDeckEntry(id, 1, encounter.NpcName ?? Cards.FromId(hero).Name, Cards.FromId(hero).Class.ToString(),
            hero, "run", "admitted", null, new NpcDeckTags(archetype, 3, 3, 0, 3, LadderBand.Bronze, LadderBand.Legend),
            null, encounter.NpcDeck.GroupBy(card => card, StringComparer.Ordinal).Select(cards => new NpcDeckCard(cards.Key, cards.Count())),
            Array.Empty<NpcDeckSideboard>());
        // With an empty deck, Derive supplies the same baseline weights and empty card rules.
        DeckPlan plan = AutoDeckPlan.Derive(deck);
        SkillCatalog tiers = catalog ?? Shipped;
        SkillProfile skill = null;
        if (tiers?.Tiers.Count > 0)
        {
            // Round 8 caps at the highest standard-budget tier ('master'); the 10x 'elite' tier is search-only and stalls
            // slow devices, so run bosses never use it.
            int denom = maxRounds - 1;
            int tier = (round - 1) * (tiers.Tiers.Count - 1) / denom;
            while (tier >= 0 && tiers.Tiers[tier].Id == "elite") tier--;
            if (tier >= 0)
            {
                int position = (round - 1) * LadderRules.LegendIndex / denom;
                skill = NpcDifficulties.Find(difficultyId).Apply(tiers.Tiers[tier], tiers.Tiers[0], position);
            }
        }
        // A personality-bearing encounter (Duels) takes its pacing, reply risk, concessions and emote profile from the
        // shared archetype, styled onto the skill budget exactly as NpcEncounterProfiles.Build does for ladder NPCs.
        // An unknown id keeps the boss Mission personality rather than failing the match.
        PersonalityArchetype personalityArchetype = !string.IsNullOrEmpty(encounter.NpcPersonalityId)
            ? (personalities ?? ShippedPersonalities)?.Find(encounter.NpcPersonalityId) : null;
        Personality personality = personalityArchetype == null ? Mission : personalityArchetype.ToPersonality(skill?.ReplyBlendScale ?? 1);
        Budget budget = skill == null ? NpcCatalog.All[0].Budget
            : personalityArchetype == null ? skill.Budget : NpcEncounterProfiles.StyledBudget(skill, personalityArchetype);
        profile = new NpcProfile(id, 1, deck.Name, deck.Id, null, 0, personality, budget, plan.Id);
        return skill == null ? (IFrameSlicedGoldenPilot)new GoldenPilot(profile, plan) : SkilledPilot.Wrap(profile, skill, seed, plan);
    }
}
