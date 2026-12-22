// Regression tests for the BOARD_ACTOR_INVARIANT tracker (Bug #5): actor absence must end when the actors are seen
// live, even while presentation is busy, stale ':missing' must not be re-emitted once visible, and per-match
// counters/maxima reset when the matchId changes.
internal static class BoardActorFaultTests
{
    internal static void Run()
    {
        int checks = 0;
        void Check(bool ok, string name) { if (!ok) throw new Exception("board actor fault: " + name); checks++; }
        const string missing25 = "player0:boardActor:25:missing";
        bool actor25Visible(int _, string reason) => reason == "missing";

        // Frame A: a drained missing verdict opens the episode. Frame B: presentation busy but the actor is already
        // live and shown, so the absence ends there. Frame C: the board finally drains; the drained settlement is
        // reported as before, but actor absence stops at B.
        var tracker = new BoardActorFaultTracker();
        var failed = tracker.Observe("m1", true, false, missing25, 100, 0f);
        Check(failed.Status == "failed" && failed.Match == "m1" && failed.Faults == missing25
            && failed.Seconds == 0f && failed.ActorSeconds == 0f, "failed opens the episode");
        var quiet = tracker.Observe("m1", false, false, null, 160, 1f, actor25Visible);
        Check(quiet == null, "busy sample with the actor live emits nothing");
        var blocked = tracker.Observe("m1", false, false, null, 460, 6f, actor25Visible);
        Check(blocked == null && tracker.Persisting == 0, "long busy cascade after the actor appeared emits no persisting");
        var recovered = tracker.Observe("m1", true, false, null, 500, 8f);
        Check(recovered.Status == "recovered" && recovered.Seconds == 8f && recovered.ActorSeconds == 1f,
            "actor absence ends at B (1 s) while drained settlement stays 8 s");
        Check(tracker.Episodes == 1 && tracker.Recovered == 1 && tracker.Persisting == 0
            && tracker.LongestRecoveredSeconds == 8f && tracker.LongestActorAbsenceSeconds == 1f,
            "per-match maxima separate settlement from absence");
        Check(tracker.Summary(500, 8f).Contains("longestActorAbsenceSeconds=1.0") && !tracker.Active,
            "summary reports the absence maximum additively");

        // Without live-actor information the old contract holds: absence runs to the confirming drained sample.
        var blind = new BoardActorFaultTracker();
        blind.Observe("m1", true, false, missing25, 100, 0f);
        blind.Observe("m1", false, false, null, 460, 6f);
        var blindRecovered = blind.Observe("m1", true, false, null, 500, 8f);
        Check(blindRecovered.ActorSeconds == 8f && blind.Persisting == 1, "no visibility info keeps the old behaviour");

        // A busy persisting line drops absence reasons whose actor is visible and keeps the rest verbatim.
        var mixed = new BoardActorFaultTracker();
        const string mixedFaults = "player0:boardActor:25:missing|player0:boardActor:30:position:2!=1";
        mixed.Observe("m1", true, false, mixedFaults, 100, 0f);
        var persisting = mixed.Observe("m1", false, false, null, 460, 6f,
            (id, reason) => id == 25 && reason == "missing");
        Check(persisting.Status == "persisting" && persisting.Faults == "player0:boardActor:30:position:2!=1",
            "persisting keeps the real mismatch and stops re-emitting the stale ':missing'");
        var stale = new BoardActorFaultTracker();
        stale.Observe("m1", true, false, missing25, 100, 0f);
        var stalePersisting = stale.Observe("m1", false, false, null, 460, 6f);
        Check(stalePersisting.Faults == missing25, "an actor never seen live keeps the drained fault string");

        // A different fault set restarts the absence measurement for the newly flagged entities.
        var changed = new BoardActorFaultTracker();
        changed.Observe("m1", true, false, missing25, 100, 0f);
        changed.Observe("m1", false, false, null, 160, 1f, actor25Visible);
        var changedEvent = changed.Observe("m1", true, false, "player0:boardActor:30:missing", 200, 2f);
        Check(changedEvent.Status == "changed" && changed.Changes == 1 && changedEvent.ActorSeconds == 0f,
            "a changed fault set opens a fresh absence");

        // Match transition: the active episode ends unrecovered (still reported) and the per-match scoreboard resets,
        // so maxima and totals from the previous match cannot leak into the next one.
        var perMatch = new BoardActorFaultTracker();
        perMatch.Observe("m1", true, false, missing25, 100, 0f);
        perMatch.Observe("m1", true, false, null, 300, 3f);
        perMatch.Observe("m1", true, false, missing25, 400, 5f);
        var ended = perMatch.Observe("m2", true, false, null, 500, 6f);
        Check(ended.Status == "ended-unrecovered" && ended.Match == "m1", "match change reports ended-unrecovered once");
        Check(perMatch.Episodes == 0 && perMatch.Recovered == 0 && perMatch.Unrecovered == 0 && perMatch.Persisting == 0
            && perMatch.Changes == 0 && perMatch.LongestRecoveredSeconds == 0f && perMatch.LongestActorAbsenceSeconds == 0f
            && !perMatch.Active, "counters and maxima reset on the matchId change");
        var fresh = perMatch.Observe("m2", true, false, missing25, 600, 7f);
        Check(fresh.Status == "failed" && perMatch.Episodes == 1, "the next match counts from zero");

        Console.WriteLine($"PASS {checks} board actor fault tracker checks");
    }
}
