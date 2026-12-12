using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Tasks.PlayerTasks;

internal enum ArenaStyle { Neutral, Tempo, Control, Tribal, Discover, Brewer }

// Immutable, encounter-local hints. Only root hand and public action IDs are consulted.
internal sealed class ArenaPlay
{
    internal ArenaStyle Style { get; }
    private readonly HashSet<string> favored, payoffs;
    private readonly Func<string, double> offer;

    internal ArenaPlay(ArenaStyle style, IEnumerable<string> cards, IEnumerable<string> rewards = null,
        Func<string, double> offer = null)
    {
        Style = style;
        favored = new HashSet<string>(cards, StringComparer.Ordinal);
        payoffs = new HashSet<string>(rewards ?? Array.Empty<string>(), StringComparer.Ordinal);
        this.offer = offer;
    }

    internal double DiscoverBonus(string id, string source) =>
        offer != null && favored.Contains(source) ? offer(id) : 0;

    private int Preference(TurnLine line, FairFacts facts)
    {
        int face = line.Actions.Count(a => TurnLine.IsAttack(a) && a.Target == facts.Opponent.Hero.EntityId);
        switch (Style)
        {
            case ArenaStyle.Tempo: return 2 * face + line.BoardCount;
            case ArenaStyle.Control: return line.HandIds.Length - face;
            default:
                bool enabled = facts.Own.Board.Any(c => favored.Contains(c.CardId));
                int priority = 0;
                foreach (var action in line.Actions)
                {
                    if (action.Type != PlayerTaskType.PLAY_CARD) continue;
                    var card = facts.Own.Hand.FirstOrDefault(c => c.EntityId == action.Source);
                    if (card == null) continue;
                    if (enabled && payoffs.Contains(card.CardId)) priority += 2;
                    if (favored.Contains(card.CardId)) { enabled = true; priority++; }
                }
                return priority;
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
