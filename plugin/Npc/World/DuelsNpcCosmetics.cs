using System;
using System.Collections.Generic;
using System.Linq;

// Presentation only: deterministic card backs, cosmetic pets, and premium card finishes for simulated Duels opponents.
// Mirrors ladder NPC rules (NpcPopulation, NpcPets, NpcPremiums) using each Duels persona's stable id and archetype,
// scaled by the opponent's public win count across the run. Never reads or writes profile state or RNG.
public static class DuelsNpcCosmetics
{
    private const long Salt = 0x44434F53; // "DCOS"
    private const int HomeStream = 1, CardBackShareStream = 2, CardBackPickStream = 3;

    // Maps an opponent's win count (0 .. maxWins - 1) linearly across Bronze .. Legend.
    public static int StarIndex(int opponentWins, int maxWins)
    {
        int max = Math.Max(1, maxWins - 1);
        int wins = Math.Max(0, Math.Min(max, opponentWins));
        return wins * LadderRules.LegendIndex / max;
    }

    // Stable home-band star index per persona (used by NpcPets for ownership and family count).
    public static int HomeStarIndex(string personaId)
    {
        if (string.IsNullOrEmpty(personaId)) return 0;
        int hash = SkilledPilot.StableHashOf(personaId);
        return StableSeed.Index(StableSeed.Derive(Salt, hash, HomeStream), LadderRules.LegendIndex + 1);
    }

    public static string NpcId(string personaId) =>
        string.IsNullOrEmpty(personaId) ? null : "duels:" + personaId;

    // Picks a deterministic non-zero card back from the NPC world catalog (filtered to client-known backs when supplied).
    // Below Legend, DefaultCardBackShare (25%) keep the classic card back (0), matching NpcPopulation.
    public static int CardBack(string personaId, int starIndex, IReadOnlyList<int> catalogCardBacks, Func<int, bool> known = null)
    {
        if (string.IsNullOrEmpty(personaId) || catalogCardBacks == null || catalogCardBacks.Count == 0) return 0;
        var valid = catalogCardBacks.Where(id => id > 0 && (known == null || SafeKnown(known, id)))
            .Distinct().OrderBy(id => id).ToList();
        if (valid.Count == 0) return 0;
        int hash = SkilledPilot.StableHashOf(personaId);
        if (starIndex < LadderRules.LegendIndex)
        {
            double shareRoll = unchecked((uint)StableSeed.Derive(Salt, hash, CardBackShareStream)) / 4294967296.0;
            if (shareRoll < NpcPopulationRules.DefaultCardBackShare) return 0;
        }
        return valid[StableSeed.Index(StableSeed.Derive(Salt, hash, CardBackPickStream), valid.Count)];
    }

    public static NpcPet Pet(string personaId, string archetypeId, int opponentWins, int maxWins,
        IReadOnlyList<NpcPetFamily> families)
    {
        if (string.IsNullOrEmpty(personaId) || families == null || families.Count == 0) return null;
        var seat = new NpcPetSeat(NpcId(personaId), archetypeId, HomeStarIndex(personaId), StarIndex(opponentWins, maxWins));
        return NpcPets.Resolve(seat, families);
    }

    public static NpcPremiumSeat PremiumSeat(string personaId, string archetypeId, string personalityId,
        int opponentWins, int maxWins)
    {
        if (string.IsNullOrEmpty(personaId)) return null;
        return new NpcPremiumSeat(NpcId(personaId), archetypeId, StarIndex(opponentWins, maxWins), personalityId);
    }

    private static bool SafeKnown(Func<int, bool> known, int id)
    {
        try { return known(id); } catch (Exception) { return false; }
    }
}
