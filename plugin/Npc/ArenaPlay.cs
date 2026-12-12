using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Tasks.PlayerTasks;

internal enum ArenaStyle { Neutral, Tempo, Control, Tribal, Discover, Brewer }

// Immutable, encounter-local hints. Only root hand and public action IDs are consulted.
internal sealed class ArenaPlay
{
    internal ArenaStyle Style { get; }
    private readonly HashSet<string> favored;

    internal ArenaPlay(ArenaStyle style, IEnumerable<string> cards)
    {
        Style = style;
        favored = new HashSet<string>(cards, StringComparer.Ordinal);
    }

    private int Preference(TurnLine line, FairFacts facts)
    {
        int face = line.Actions.Count(a => TurnLine.IsAttack(a) && a.Target == facts.Opponent.Hero.EntityId);
        switch (Style)
        {
            case ArenaStyle.Tempo: return 2 * face + line.BoardCount;
            case ArenaStyle.Control: return line.HandIds.Length - face;
            default:
                return line.Actions.Count(a => a.Type == PlayerTaskType.PLAY_CARD &&
                    facts.Own.Hand.Any(c => c.EntityId == a.Source && favored.Contains(c.CardId)));
        }
    }

    internal static bool Eligible(TurnLine line) => line != null && line.Completed && line.PublicBoardSafe &&
        !line.Survival.HasValue && !line.UnverifiedWin && !line.UncertifiedEndTurnWin && Math.Abs(line.Value) < 999000 &&
        line.Actions.Count > 0 && line.Actions[0].Type != PlayerTaskType.END_TURN;

    internal TurnLine Pick(TurnLine best, List<TurnLine> lines, FairFacts facts)
    {
        if (Style == ArenaStyle.Neutral || !Eligible(best)) return best;
        var chosen = best;
        int high = Preference(best, facts);
        foreach (var line in lines)
        {
            if (line == best || !Eligible(line) || line.Value < best.Value - 3) continue;
            int value = Preference(line, facts);
            if (value > high || (chosen != best && value == high && line.Value > chosen.Value))
            {
                high = value;
                chosen = line;
            }
        }
        // Never turn a validated pass into a play, or choose a line worse than passing.
        if (chosen != best && lines.Any(l => l.Actions.Count == 0 && l.Value >= chosen.Value)) return best;
        return chosen;
    }
}
