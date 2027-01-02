#if ENGINE_SOURCE
using System.Linq;
using SabberStoneCore.Model;
using EngineGame = SabberStoneCore.Model.Game;

internal sealed partial class OwnDeckLedger
{
    // The AI helper reads each decision's position afresh, so the same history arrives as new objects. Null when this memory
    // does not belong to that history (another match, or a rewind behind its last fact): the same cases Observe drops it in.
    internal OwnDeckLedger Rebase(EngineGame game)
    {
        if (last == null) return null;
        var facts = game.HistoryFacts.Query.Events<HistoryFact>().ToArray();
        var newLast = facts.FirstOrDefault(f => f.Sequence == last.Sequence);
        if (newLast == null || !Same(facts[0], first) || !Same(newLast, last)) return null;
        return new OwnDeckLedger(facts[0], newLast, owner, definitions, moveDefinitions, neutralTransforms);
    }
    private static bool Same(HistoryFact a, HistoryFact b) => a.GetType() == b.GetType() && a.Sequence == b.Sequence && a.Turn == b.Turn
        && a.ControllerId == b.ControllerId && a.ActiveControllerId == b.ActiveControllerId;
}
#endif
