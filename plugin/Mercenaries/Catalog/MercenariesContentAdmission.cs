using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace SoloStone.Mercenaries.Content
{
    internal sealed class MercenariesAdmissionDecision
    {
        internal MercenariesCatalogRow Row { get; }
        internal IReadOnlyList<string> Reasons { get; }
        internal IReadOnlyList<string> FidelityWarnings { get; }
        internal bool Admitted => Reasons.Count == 0;

        internal MercenariesAdmissionDecision(MercenariesCatalogRow row, IEnumerable<string> reasons, IEnumerable<string> fidelityWarnings)
        {
            Row = row;
            Reasons = new ReadOnlyCollection<string>(reasons.Distinct().ToArray());
            FidelityWarnings = new ReadOnlyCollection<string>(fidelityWarnings.Distinct().ToArray());
        }
    }

    // The trusted host must review actual records and confirm that effect
    // handlers are registered for this mode and kind. Merely naming a review
    // key or an effect in the manifest never makes that record playable.
    internal sealed class MercenariesContentAdmission
    {
        private readonly Dictionary<MercenariesCatalogRow, MercenariesAdmissionDecision> decisions;
        internal MercenariesContentCatalog Catalog { get; }
        internal IReadOnlyList<MercenariesAdmissionDecision> Decisions { get; }

        private MercenariesContentAdmission(MercenariesContentCatalog catalog,
            Dictionary<MercenariesCatalogRow, MercenariesAdmissionDecision> decisions)
        {
            Catalog = catalog;
            this.decisions = decisions;
            Decisions = new ReadOnlyCollection<MercenariesAdmissionDecision>(catalog.Rows.Select(row => decisions[row]).ToArray());
        }

        internal MercenariesAdmissionDecision Decision(MercenariesContentKind kind, int id)
        {
            var row = Catalog.Find(kind, id);
            return row == null ? null : decisions[row];
        }
        internal bool IsAdmitted(MercenariesContentKind kind, int id) => Decision(kind, id)?.Admitted == true;

        // Intended profile bootstrap input, not automatic ownership grants.
        internal IReadOnlyList<int> StarterIds => new ReadOnlyCollection<int>(Decisions
            .Where(d => d.Admitted && d.Row.Kind == MercenariesContentKind.Unit && d.Row.Starter)
            .Select(d => d.Row.Id).ToArray());
        internal IReadOnlyList<int> BountyIds => AdmittedIds(MercenariesContentKind.Bounty);
        internal IReadOnlyList<int> TeamIds => AdmittedIds(MercenariesContentKind.Team);
        private IReadOnlyList<int> AdmittedIds(MercenariesContentKind kind) => new ReadOnlyCollection<int>(Decisions
            .Where(d => d.Admitted && d.Row.Kind == kind).Select(d => d.Row.Id).ToArray());

        internal static MercenariesContentAdmission Evaluate(MercenariesContentCatalog catalog,
            Func<MercenariesCatalogRow, bool> verifiedProvenance,
            Func<MercenariesContentKind, string, bool> implementedEffect)
            => EvaluateCore(catalog, verifiedProvenance, implementedEffect, false);

#if SOLOSTONE_MERCENARIES_CATALOG_TESTS
        internal static MercenariesContentAdmission EvaluateSyntheticForTests(MercenariesContentCatalog catalog,
            Func<MercenariesCatalogRow, bool> verifiedProvenance,
            Func<MercenariesContentKind, string, bool> implementedEffect)
            => EvaluateCore(catalog, verifiedProvenance, implementedEffect, true);
#endif

        private static MercenariesContentAdmission EvaluateCore(MercenariesContentCatalog catalog,
            Func<MercenariesCatalogRow, bool> verifiedProvenance,
            Func<MercenariesContentKind, string, bool> implementedEffect, bool allowSynthetic)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (verifiedProvenance == null) throw new ArgumentNullException(nameof(verifiedProvenance));
            if (implementedEffect == null) throw new ArgumentNullException(nameof(implementedEffect));
            var decisions = new Dictionary<MercenariesCatalogRow, MercenariesAdmissionDecision>();
            // Dependencies point from loadouts to units and their constituent
            // effects, and from bounties to encounters. Owner pointers are
            // structurally validated but are not recursive effect dependencies.
            MercenariesAdmissionDecision Visit(MercenariesCatalogRow row)
            {
                if (decisions.TryGetValue(row, out var prior)) return prior;

                var blocked = new List<string>();
                var warnings = new List<string>();
                string label = row.Kind + " " + row.Id;
                if (row.Origin == MercenariesContentOrigin.Synthetic && !allowSynthetic)
                    blocked.Add(label + ": synthetic fixture is not live content.");
                else if (!verifiedProvenance(row))
                    blocked.Add(label + ": provenance has not been independently approved.");
                if (row.Fidelity == MercenariesFidelity.Unsupported)
                    blocked.Add(label + ": unsupported.");
                if (row.Fidelity == MercenariesFidelity.Approximation)
                    warnings.Add(label + ": approximate offline mechanics; not historical fidelity.");
                if (row.Effect != null && !implementedEffect(row.Kind, row.Effect))
                    blocked.Add(label + ": effect is not registered for this mode: " + row.Effect);
                foreach (var dependency in Dependencies(catalog, row))
                {
                    var result = Visit(dependency);
                    if (!result.Admitted) blocked.AddRange(result.Reasons);
                    warnings.AddRange(result.FidelityWarnings);
                }
                return decisions[row] = new MercenariesAdmissionDecision(row, blocked, warnings);
            }
            foreach (var row in catalog.Rows) Visit(row);
            return new MercenariesContentAdmission(catalog, decisions);
        }

        private static IEnumerable<MercenariesCatalogRow> Dependencies(MercenariesContentCatalog catalog, MercenariesCatalogRow row)
        {
            IEnumerable<MercenariesCatalogRow> Entries(MercenariesContentKind kind, IEnumerable<int> ids) =>
                ids.Select(id => catalog.Find(kind, id));
            switch (row.Kind)
            {
                case MercenariesContentKind.Unit:
                    return Entries(MercenariesContentKind.Ability, row.Abilities)
                        .Concat(Entries(MercenariesContentKind.Equipment, row.Equipment));
                case MercenariesContentKind.Encounter:
                    return Entries(MercenariesContentKind.Unit, row.Units)
                        .Concat(Entries(MercenariesContentKind.Passive, row.Passives));
                case MercenariesContentKind.Bounty:
                    return Entries(MercenariesContentKind.Encounter, row.Encounters)
                        .Concat(Entries(MercenariesContentKind.Treasure, row.Treasures));
                case MercenariesContentKind.Task:
                    return Entries(MercenariesContentKind.Unit, new[] { row.Owner });
                case MercenariesContentKind.Team:
                    return Entries(MercenariesContentKind.Unit, row.Members.Select(member => member.Unit));
                default:
                    return Enumerable.Empty<MercenariesCatalogRow>();
            }
        }
    }
}
