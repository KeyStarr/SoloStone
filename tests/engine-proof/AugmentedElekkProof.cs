using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using L = LocationProofs;

// Augmented Elekk (BOT_559): "Whenever you shuffle a card into a deck, shuffle in an extra copy." The copy goes into the deck
// the card went into. Before the fix a Bomb shuffled into the opponent's deck put its copy into the Elekk owner's own deck.
internal static class AugmentedElekkProof
{
    const string Bomb = "BOT_511t";

    [GroupProof("augmented-elekk")]
    internal static void Run()
    {
        foreach (bool history in new[] { true, false })
        {
            // Clockwork Goblin (DAL_060): "Battlecry: Shuffle a Bomb into your opponent's deck."
            var g = L.Game(history: history); var p1 = g.Player1; var p2 = g.Player2;
            L.Minion(p1, "BOT_559");
            int own = p1.DeckZone.Count, theirs = p2.DeckZone.Count;
            Play(g, p1, "DAL_060");
            L.Check(Count(p2, Bomb) == 2 && p2.DeckZone.Count == theirs + 2, $"the Bomb and its copy are in the opponent's deck ({Count(p2, Bomb)})");
            L.Check(Count(p1, Bomb) == 0 && p1.DeckZone.Count == own, "none is in the Elekk owner's deck");

            // Two Elekks copy the Bomb once each: a copy made by an Elekk is not copied again.
            L.Minion(p1, "BOT_559");
            Play(g, p1, "DAL_060");
            L.Check(Count(p2, Bomb) == 5 && Count(p1, Bomb) == 0, $"two Elekks add two copies ({Count(p2, Bomb)})");

            // The opponent's shuffles are not mine to copy.
            L.End(g);
            Play(g, p2, "DAL_060");
            L.Check(Count(p1, Bomb) == 1 && Count(p2, Bomb) == 5, "the opponent's Bomb is not copied");

            // A card shuffled into my own deck keeps its copy there. Togwaggle's Scheme (DAL_010): "Choose a minion. Shuffle a
            // copy of it into your deck."
            var h = L.Game(history: history); var q1 = h.Player1; var q2 = h.Player2;
            L.Minion(q1, "BOT_559"); var enemy = L.Minion(q2, "CS2_231");
            int before = q2.DeckZone.Count, wisps = Count(q1, "CS2_231");
            Play(h, q1, "DAL_010", enemy);
            L.Check(Count(q1, "CS2_231") == wisps + 2 && q2.DeckZone.Count == before, $"both copies of the Wisp are in my deck ({Count(q1, "CS2_231") - wisps})");
        }
        Console.WriteLine("PASS Augmented Elekk copies into the deck the card was shuffled into");
    }

    static int Count(Controller c, string id) => c.DeckZone.Count(x => x.Card.Id == id);

    static void Play(Game g, Controller c, string id, ICharacter target = null)
    {
        c.BaseMana = 10; c.UsedMana = 0;
        var card = Entity.FromCard(c, Cards.FromId(id), zone: c.HandZone);
        L.Check(g.Process(PlayCardTask.Any(c, card, target)), "play " + id);
    }
}
