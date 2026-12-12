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

    internal ArenaStyle Secondary { get; private set; }

    internal ArenaPlay WithSecondary(ArenaStyle secondary)
    {
        if (secondary == Style || secondary == ArenaStyle.Neutral) return this;
        var copy = (ArenaPlay)MemberwiseClone();
        copy.Secondary = secondary;
        return copy;
    }

    // Only inspect cached line summaries, root hand and public action IDs.
    // The strongest grade requires an actual setup followed by its payoff.
    private double Bonus(TurnLine line, FairFacts facts)
    {
        int face = 0, trades = 0, spent = 0;
        bool setup = facts.Own.Board.Any(c => favored.Contains(c.CardId));
        bool supported = false, synergy = false;
        foreach (var action in line.Actions)
        {
            if (TurnLine.IsAttack(action))
            {
                if (action.Target == facts.Opponent.Hero.EntityId) face++;
                else if (facts.Opponent.Board.Any(c => c.EntityId == action.Target && c.Attack > 0)) trades++;
            }
            if (action.Type != PlayerTaskType.PLAY_CARD) continue;
            var card = facts.Own.Hand.FirstOrDefault(c => c.EntityId == action.Source);
            if (card == null) continue;
            spent += Math.Max(0, card.Cost);
            if (setup && payoffs.Contains(card.CardId)) synergy = true;
            if (favored.Contains(card.CardId)) { setup = true; supported = true; }
        }
        if (synergy) return 3;
        bool develop = line.BoardCount > facts.Own.Board.Count;
        bool reserve = line.HandIds.Length >= facts.Own.Hand.Count && line.BoardCount <= 3;
        bool tempo = face > 0 || develop && spent >= facts.Own.Mana;
        bool control = trades > 0 || reserve && face == 0;
        if (supported || Style == ArenaStyle.Tempo && tempo || Style == ArenaStyle.Control && control) return 1.5;
        if (Style == ArenaStyle.Tempo && develop || Style == ArenaStyle.Control && reserve ||
            Secondary == ArenaStyle.Tempo && tempo || Secondary == ArenaStyle.Control && control) return .5;
        return 0;
    }

    internal static bool Eligible(TurnLine line) => line != null && line.Completed && line.PublicBoardSafe &&
        !line.Survival.HasValue && !line.UnverifiedWin && !line.UncertifiedEndTurnWin && Math.Abs(line.Value) < 999000 &&
        line.Actions.Count > 0 && line.Actions[0].Type != PlayerTaskType.END_TURN;

    internal TurnLine Pick(TurnLine best, List<TurnLine> lines, FairFacts facts)
    {
        if (Style == ArenaStyle.Neutral || !Eligible(best)) return best;
        var chosen = best;
        double high = best.Value + Bonus(best, facts);
        foreach (var line in lines)
        {
            if (line == best || !Eligible(line) || line.Value < best.Value - 3) continue;
            double value = line.Value + Bonus(line, facts);
            if (value > high || (value == high && line.Value > chosen.Value))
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
