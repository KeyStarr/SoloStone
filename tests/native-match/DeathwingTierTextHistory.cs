using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    // #278: Deathwing, Worldbreaker (CATA_190h) carries the same three "@" upgrade texts as the Herald Soldiers, so its 955 text
    // variant must follow the controller's live Herald count on the shared tier-text path (#262): while held, after it becomes
    // the hero, and when later Heralds raise the count. The hero scales no printed stats, and its play keeps R7 admission.
    private static void DeathwingTierTextHistory()
    {
        var (capture, match) = ChoiceRetirementMatch(CardClass.WARRIOR);
        var game = match.Game; var owner = game.Player1;
        var held = EngineEntity.FromCard(owner, Cards.FromId("CATA_190h"), zone: owner.HandZone);
        FlushFieldHistory(match);
        var seen = new List<int>();
        for (int count = 0; count <= 5; count++)
        {
            owner[HeraldRules.Progress] = count;
            game.DeathProcessingAndAuraUpdate();
            FlushFieldHistory(match);
            var rows = capture.HistorySnapshots().SelectMany(packet => packet.List).ToList();
            seen.Add(Math.Max(0, LastVariant(rows, held.Id)));
        }
        Check(seen.SequenceEqual(new[] { 0, 1, 0, 1, 2, 2 }),
            "#278 held Deathwing text variants follow the Herald count: " + string.Join(",", seen));
        // The hero's text follows the same count progression after play.
        owner[HeraldRules.Progress] = 0;
        FlushFieldHistory(match);
        int cursor = capture.Packets.Count;
        SendBoardTransportOption(match, capture, held, 0);
        while (owner.Choice != null)
        {
            var choice = capture.Last<EntityChoices>(17);
            match.SendChoices(choice.Id, new List<int> { choice.Entities[0] });
        }
        var packets = capture.HistorySnapshots(cursor).ToList();
        var played = packets.SelectMany(packet => packet.List).ToList();
        Check(owner.Hero.Card.Id == "CATA_190h" && Math.Max(0, LastVariant(played, owner.Hero.Id)) == 0,
            "the played Deathwing hero carries text variant 0 at count 0");
        Check(played.All(row => !row.HasTagChange || !row.TagChange.ChangeDef || row.TagChange.Entity != owner.Hero.Id),
            "the tiered hero never receives stat definition changes");
        CheckPlayAdmission(capture, "Deathwing");
        game.PowerHistory.Last.Clear();
        foreach (int variant in new[] { 1, 0, 1, 2 })
        {
            cursor = capture.Packets.Count;
            new SabberStoneCore.EffectSystem.EffectContext(game, owner.Id, owner.Hero.Id).Herald();
            game.DeathProcessingAndAuraUpdate();
            FlushFieldHistory(match);
            Check(LastVariant(History(capture, cursor), owner.Hero.Id) == variant,
                "#278 the in-play hero updates to variant " + variant);
        }
        capture.SerializeAll();
        Console.WriteLine("PASS Deathwing tier text: 955 variant follows the Herald count held and in play, R7 holds");
    }
}
