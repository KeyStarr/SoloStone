using System.Collections.Generic;

// The same entity, view and layer must remain tiny across consecutive idle samples.
// A late animation callback can overwrite the first correction. Allow two spaced
// retries, never continuously force a transform during play.
internal sealed class SettledScaleRules
{
    private Dictionary<(int,int,int),int> last = new Dictionary<(int,int,int),int>();
    private Dictionary<(int,int,int),int> current = new Dictionary<(int,int,int),int>();
    private string match;
    private double time;

    internal static bool Tiny(float actualSquared, float expectedSquared) =>
        expectedSquared > 0.000001f && actualSquared >= 0 && actualSquared < expectedSquared * .09f;

    // A copy effect writes (0.1, 0.1, 0.1) onto the *source* card. Do not
    // normalize arbitrary tween sizes or a freshly materialized hand/board view.
    internal static bool CopyFlash(float x, float y, float z, int age, float previous, float normal) =>
        age == 1 && normal > .25f && previous >= normal * .49f && previous <= normal * 1.45f
        && x >= .0999f && x <= .1001f && y >= .0999f && y <= .1001f && z >= .0999f && z <= .1001f;

    internal void Reset()
    {
        if (match == null) return;
        current.Clear(); last.Clear(); match = null;
    }

    internal void Begin(string id, double now)
    {
        if (match != id || now <= time || now - time > 1.25) Reset();
        match = id; time = now;
        var swap = last; last = current; current = swap; current.Clear();
    }

    internal bool Claim(int entity, int actor, int layer)
    {
        var key = (entity, actor, layer);
        if (current.ContainsKey(key)) return false;
        last.TryGetValue(key, out int count);
        if (count < 9) count++;
        current.Add(key, count);
        return count == 2 || count == 4 || count == 8;
    }
}
