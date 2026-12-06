using System;

internal static class NativeLocalReconnect
{
    internal const uint TimeoutSeconds = 120;

    internal static bool ShouldRunNativeReconnect(bool ownsMatch, ref float elapsed, out bool reachedTimeout, uint seconds = TimeoutSeconds)
    {
        reachedTimeout = ownsMatch && elapsed >= (seconds == 0 ? TimeoutSeconds : seconds);
        if (reachedTimeout) elapsed = 0;
        return !ownsMatch;
    }

    internal static bool ReleaseOrphanedHistory(PowerProcessor processor, bool hasHistoryOwner)
    {
        if (hasHistoryOwner || !processor.IsHistoryBlocking()) return false;
        processor.ForceStopHistoryBlocking();
        return true;
    }
}

internal sealed class NativeBigCardLoad
{
    private readonly WeakReference<object> history = new WeakReference<object>(null);
    private readonly WeakReference<object> entry = new WeakReference<object>(null);
    private string match;

    internal void Start(object owner, object pendingEntry, string matchId)
    {
        history.SetTarget(owner);
        entry.SetTarget(pendingEntry);
        match = matchId;
    }

    internal bool TryClaim(object owner, object callbackEntry, string matchId)
    {
        if (callbackEntry == null || match != matchId || !entry.TryGetTarget(out var startedEntry) || !ReferenceEquals(startedEntry, callbackEntry)
            || !history.TryGetTarget(out var startedOwner) || !ReferenceEquals(startedOwner, owner))
            return false;
        Start(null, null, null);
        return true;
    }
}
