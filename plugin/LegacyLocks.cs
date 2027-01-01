using System;
using System.Collections.Generic;
using System.Linq;

// Which fights of a classic adventure are open, from the client's own mission table and the bosses beaten so far: the bosses of a wing
// in order, its Heroic fights and class challenges once the wing is cleared. The original sold the wings in order; here a wing opens
// when the one before it is cleared. Pure, no client types (docs/CLASSIC-ADVENTURES.md).
public sealed class LegacyLocks
{
    // One row of the client's table: what a mission asks of a wing's progress, and the progress beating it gives.
    public readonly struct Mission
    {
        public readonly int Scenario, Wing, Needs, GrantsWing, Grants;
        public Mission(int scenario, int wing, int needs, int grantsWing, int grants)
        { Scenario = scenario; Wing = wing; Needs = needs; GrantsWing = grantsWing; Grants = grants; }
    }

    private readonly IReadOnlyList<int> wings;
    private readonly Dictionary<int, Mission> missions;
    private readonly Dictionary<int, int> cleared;

    public LegacyLocks(IReadOnlyList<int> wings, IEnumerable<Mission> missions)
    {
        this.wings = wings;
        this.missions = missions.ToDictionary(mission => mission.Scenario);
        cleared = wings.ToDictionary(wing => wing, wing => this.missions.Values.Where(mission => mission.GrantsWing == wing)
            .Select(mission => mission.Grants).DefaultIfEmpty(0).Max());
    }

    // The client's progress value of a wing: 0 while it is closed, 1 once open, and what the bosses beaten there gave.
    public int Progress(int wing, ICollection<int> beaten, bool unlocked)
    {
        int index = Index(wing);
        if (index < 0) return 0;
        int reached = Math.Max(1, Reached(wing, beaten));
        return unlocked || reached > 1 || index == 0 || Reached(wings[index - 1], beaten) >= cleared[wings[index - 1]] ? reached : 0;
    }

    public bool IsWingOpen(int wing, ICollection<int> beaten, bool unlocked) => Progress(wing, beaten, unlocked) > 0;

    // A mission the table does not name is open, as in the client.
    public bool CanPlay(int scenario, ICollection<int> beaten, bool unlocked) => unlocked || !missions.TryGetValue(scenario, out var mission)
        || Progress(mission.Wing, beaten, false) >= mission.Needs;

    private int Reached(int wing, ICollection<int> beaten) => missions.Values.Where(mission => mission.GrantsWing == wing && beaten.Contains(mission.Scenario))
        .Select(mission => mission.Grants).DefaultIfEmpty(0).Max();

    private int Index(int wing)
    {
        for (int i = 0; i < wings.Count; i++) if (wings[i] == wing) return i;
        return -1;
    }
}
