using System;
using System.Collections.Generic;
using System.Linq;
using SoloStone.Mercenaries.Content;

namespace SoloStone.Mercenaries.Bounty
{
    // Converts only fully admitted catalog rows. Route layout, treasure ranks
    // and eligibility are supplied explicitly by the local mode configuration:
    // the manifest intentionally has no evidence for those values yet.
    internal static class AdmittedBounty
    {
        internal static IReadOnlyList<RouteNode> Generate(MercenariesContentAdmission admission, int bountyId, int seed,
            int combatRows, IReadOnlyList<int> normalIds, IReadOnlyList<int> eliteIds)
        {
            var bounty = Require(admission, bountyId);
            var encounters = bounty.Encounters.Select(id => admission.Catalog.Find(MercenariesContentKind.Encounter, id)).ToArray();
            var boss = encounters.SingleOrDefault(e => e.Boss);
            if (boss == null || normalIds == null || eliteIds == null)
                throw new InvalidOperationException("No admitted boss or explicit route layout.");
            var catalogIds = encounters.Where(e => !e.Boss).Select(e => e.Id).OrderBy(id => id);
            if (!catalogIds.SequenceEqual(normalIds.Concat(eliteIds).OrderBy(id => id)))
                throw new InvalidOperationException("Route encounter partition differs from the admitted bounty.");
            return BountyMap.Generate(seed, combatRows, normalIds, eliteIds, boss.Id);
        }

        internal static IReadOnlyList<TreasureChoice> Offer(MercenariesContentAdmission admission, int bountyId, int mercenaryId,
            int bountyLevel, bool elite, int seed, IReadOnlyList<TreasureDefinition> layout, TreasureChoice held = null)
        {
            var bounty = Require(admission, bountyId);
            if (!admission.IsAdmitted(MercenariesContentKind.Unit, mercenaryId)
                || !admission.Catalog.Find(MercenariesContentKind.Unit, mercenaryId).Collectible || layout == null || layout.Any(t => t == null)
                || !bounty.Treasures.OrderBy(id => id).SequenceEqual(layout.Select(t => t.Id).OrderBy(id => id)))
                throw new InvalidOperationException("Treasure layout differs from the admitted bounty or recipient.");
            if (layout.SelectMany(t => t.EligibleMercenaries).Any(id => !admission.IsAdmitted(MercenariesContentKind.Unit, id)))
                throw new InvalidOperationException("Treasure eligibility contains an unsupported unit.");
            return TreasureChoices.Offer(mercenaryId, bountyLevel, elite, seed, layout, held);
        }

        private static MercenariesCatalogRow Require(MercenariesContentAdmission admission, int bountyId)
        {
            if (admission == null || !admission.IsAdmitted(MercenariesContentKind.Bounty, bountyId))
                throw new InvalidOperationException("Bounty is not admitted.");
            return admission.Catalog.Find(MercenariesContentKind.Bounty, bountyId);
        }
    }
}
