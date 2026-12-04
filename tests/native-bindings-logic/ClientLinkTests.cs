// #185: the real ClientBridge connection hooks, compiled from the plugin source against this file's
// boundary stubs. Menu idle must never flag the client offline through its own disconnect path, and a
// staged match's disconnect handling must not change.
namespace ClientLinkBoundary;

internal static partial class ClientLinkTests
{
    internal static bool localConnected, staged;
    internal sealed class Npc { public int Stops; public void StopNpc() { Stops++; } }
    internal static Npc match;
    internal sealed class Log { public readonly List<string> Warnings = new(); public void LogWarning(string line) { Warnings.Add(line); } }
    internal static readonly Log log = new();

    internal static void Run()
    {
        // The menu, no match ever staged: the client's idle timeout calls DisconnectFromGameServer.
        // SoloStone owns the link state entirely (there is no game server), so the original never runs.
        staged = false; localConnected = false; match = null; log.Warnings.Clear();
        bool ignored = false;
        bool original = Connected(ref ignored);
        Check(original, "with no staged match the connection query answers the client's own state");
        bool suppressed = !Disconnect(Network.DisconnectReason.Idle);
        Check(suppressed && !localConnected && match == null, "an idle menu disconnect never reaches the client's own state machine");
        Check(log.Warnings.Single().Contains("LOCAL_DISCONNECT") && log.Warnings.Single().Contains("no staged match"),
            "the suppressed idle disconnect is logged as such");

        // A staged local match: the link is ours while it runs, exactly as before.
        staged = true; localConnected = true; match = new Npc(); log.Warnings.Clear();
        bool answer = false;
        Check(!Connected(ref answer) && answer, "a staged local match answers connected to the game-server query");
        Check(!Disconnect(Network.DisconnectReason.Timeout) && !localConnected && match.Stops == 1,
            "a staged match's disconnect is suppressed, the link marked down and the NPC stopped");
        Check(log.Warnings.Single().Contains("LOCAL_DISCONNECT") && !log.Warnings.Single().Contains("no staged match"),
            "a staged disconnect keeps its log line");
        answer = false;
        Check(Connected(ref answer), "after the staged link ends the query answers the client's own state again");
    }
    private static void Check(bool value, string message) { if (!value) throw new Exception("client link: " + message); }
}
