using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class PoweredUpGlowTests
{
    // #366: the Beast-conditional classic cards (Kill Command, Druid of the Fang, Ram Wrangler, Fossilized Devilsaur) share
    // the Hatchet's ControlsBeast glow predicate: the cue follows a friendly Beast entering and leaving the board, an enemy
    // Beast never satisfies it, and each play outcome agrees with the pre-play glow.
    [GroupProof("powered-up-beast", ProofKind.PoweredUp)]
    private static void RunBeastConditions()
    {
        Scenario("EX1_539", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);   // River Crocolisk: an enemy Beast never satisfies
            if (met) f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.SpellTarget(f.Player, card, f.Game.Player2.Hero), (f, card) => {
            Check(f.Game.Player2.Hero.Damage == 3 || f.Game.Player2.Hero.Damage == 5, "Kill Command damage");
            return f.Game.Player2.Hero.Damage == 5;
        });

        Scenario("GVG_080", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);
            if (met) f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.Minion(f.Player, (Minion)card), (f, card) => {
            Check(card.Card.Id == "GVG_080t" || card.Card.Id == "GVG_080", "Druid of the Fang keeps a minion identity");
            return card.Card.Id == "GVG_080t";
        });

        Scenario("AT_010", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);
            if (met) f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.Minion(f.Player, (Minion)card), (f, card) => {
            int beasts = f.Player.BoardZone.Count(m => m != card && m.Card.IsRace(Race.BEAST));
            return beasts >= 2;   // itself plus a summoned random Beast
        });

        Scenario("LOE_073", (f, card, met) => {
            f.Summon("CS2_120", f.Game.Player2);
            if (met) f.Summon("CS2_120", f.Player);
        }, (f, card) => PlayCardTask.Minion(f.Player, (Minion)card), (f, card) => {
            Check(card is Minion && card.Zone?.Type == SabberStoneCore.Enums.Zone.PLAY, "Fossilized Devilsaur reaches the board");
            return ((Minion)card).HasTaunt;
        });

        // The cue must switch live as a friendly Beast enters and leaves the board (the Discord report: it never came on).
        var fixture = new Fixture();
        var cards = new[] { "EX1_539", "GVG_080", "AT_010", "LOE_073" }.Select(fixture.Draw).ToArray();
        fixture.Summon("CS2_120", fixture.Game.Player2);
        fixture.Flush();
        foreach (var card in cards) fixture.Expected(card, 0, card.Card.Id + " dark with only an enemy Beast");
        var friend = fixture.Summon("CS2_120", fixture.Player);
        fixture.Flush();
        foreach (var card in cards) fixture.Expected(card, 1, card.Card.Id + " glows with a friendly Beast");
        fixture.Player.SetasideZone.Add(fixture.Player.BoardZone.Remove(friend));
        fixture.Flush();
        foreach (var card in cards) fixture.Expected(card, 0, card.Card.Id + " goes dark when the friendly Beast leaves");
    }
}
