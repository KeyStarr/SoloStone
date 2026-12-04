using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;

internal static class CardPowerWiringProof
{
    [GroupProof("card-power-wiring")]
    internal static void Run()
    {
        // These Battlecries install their Deathrattle only after they capture a target or payload.
        var attachments = new Dictionary<string, string> {
            ["CATA_563"] = "CATA_563e2",
            ["CATA_897"] = "CATA_897e3",
            ["GIL_614"] = "GIL_614e2",
            ["JAIL_303"] = "JAIL_303e",
            ["LOOT_161"] = "LOOT_161e",
            ["TLC_603"] = "TLC_603e",
            ["TRL_409"] = "TRL_409e"
        };
        var cards = Cards.All.ToArray();
        foreach (var (cardId, attachmentId) in attachments)
        {
            Core2026Proof.Check(Cards.FromId(cardId)[GameTag.BATTLECRY] == 1
                && Cards.FromId(attachmentId).Power?.DeathrattleTask != null, cardId + " has a payload Deathrattle");
        }
        var mismatches = cards.Where(card => card[GameTag.DEATHRATTLE] == 1 && card.Power?.PowerTask != null
                && card.Power.DeathrattleTask == null && !attachments.ContainsKey(card.Id)
            || card[GameTag.BATTLECRY] == 1 && card.Power?.DeathrattleTask != null && card.Power.PowerTask == null)
            .Select(card => card.Id).OrderBy(id => id).ToArray();
        Core2026Proof.Check(mismatches.Length == 0, "Miswired Deathrattle or Battlecry: " + string.Join(", ", mismatches));

        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        int deckSize = p.DeckZone.Count;
        var malorne = (Minion)Play(game, p, "GVG_035");
        Core2026Proof.Check(p.DeckZone.Count == deckSize, "Malorne does not shuffle on play");
        Kill(game, malorne);
        Core2026Proof.Check(p.DeckZone.Count == deckSize + 1 && p.DeckZone.Contains(malorne), "Malorne shuffles itself on death");

        var hero = p.Hero;
        var executus = (Minion)Play(game, p, "BRM_027");
        Core2026Proof.Check(p.Hero == hero, "Majordomo Executus leaves the hero intact on play");
        Kill(game, executus);
        Core2026Proof.Check(p.Hero.Card.Id == "BRM_027h" && p.Hero.HeroPower.Card.Id == "BRM_027p" && p.Hero.Health == 8,
            "Majordomo Executus replaces the hero on death");
        Console.WriteLine($"PASS card power wiring: {cards.Length} cards swept, {attachments.Count} payload Deathrattles and 2 play/death proofs");
    }
}
