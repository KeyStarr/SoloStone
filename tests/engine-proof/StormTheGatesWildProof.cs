using SabberStoneCore.CardSets.Client;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.RandomPools;
using static Core2026Proof;

// In a Wild-pool match the Storm the Gates candidates include Beasts printed without text, whose Card.Text is null.
internal static class StormTheGatesWildProof
{
    [GroupProof("storm-the-gates-wild")]
    internal static void Run()
    {
        int textlessParts = 0;
        for (int seed = 1; seed <= 12; seed++)
        {
            var game = WildGame(seed);
            var p = game.Player1;
            var textless = OfflineCardPools.Candidates(game, p.HeroClass, StormTheGatesPools.Beasts(PoolScope.Wild), 120648, controller: p)
                .Where(card => card.Text == null).Select(card => card.Id).ToHashSet();
            Core2026Proof.Check(textless.Count > 0, "premise: the Wild pool holds Beasts without text");
            if (seed == 1) Console.WriteLine("  Beasts without text: " + string.Join(",", textless.OrderBy(id => id, StringComparer.Ordinal)));

            var quest = (Spell)Play(game, p, "TLC_EVENT_400");
            for (int i = 0; i < 3; i++) Play(game, p, "CS2_172");
            Core2026Proof.Check(quest.QuestProgress == 3 && p.Choice?.SourceId == quest.Id && p.Choice.NextChoice?.SourceId == quest.Id,
                "the third Beast opens both crafting choices in a Wild-pool match");
            Core2026Proof.Check(textless.IsSubsetOf(BuildABeast.StormCandidates(game, p, PoolScope.Wild, false).Select(card => card.Id)),
                "Beasts without text can be offered as the second part");

            var first = game.IdEntityDic[p.Choice.Choices[0]].Card;
            PlayerDecisionProof.Answer(game, p.Choice.Choices[0]);
            int pick = p.Choice.Choices.OrderByDescending(id => textless.Contains(game.IdEntityDic[id].Card.Id)).First();
            var second = game.IdEntityDic[pick].Card;
            if (textless.Contains(second.Id)) textlessParts++;
            PlayerDecisionProof.Answer(game, pick);
            var beast = p.HandZone.SingleOrDefault(c => c.Card.Id == "ICC_828t");
            Core2026Proof.Check(p.Choice == null && beast != null && beast.Card.ATK == first.ATK + second.ATK
                && beast.Card.Health == first.Health + second.Health, "the crafted Zombeast reaches the hand with both parts' stats");
        }
        Core2026Proof.Check(textlessParts > 0, "premise: a Zombeast was crafted from a Beast without text");
        Console.WriteLine("PASS Storm the Gates crafts a Zombeast when the Wild pool holds Beasts without text");
    }

    private static Game WildGame(int seed)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig {
            RandomSeed = seed, StartPlayer = 1, Shuffle = false, SkipMulligan = true, Logging = false, History = true,
            FormatType = FormatType.FT_WILD, PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = CardClass.HUNTER, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = deck.ToList(), Player2Deck = deck.ToList() });
        game.StartGame();
        game.Player1.BaseMana = game.Player2.BaseMana = 10;
        foreach (var card in game.Player1.HandZone.ToArray()) game.Player1.GraveyardZone.Add(game.Player1.HandZone.Remove(card));
        return game;
    }
}
