using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldNeutralSpecialProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_209", (g, p, id) =>
        {
            Play(g, p, id);
            var choice = p.Choice.Choices.Single(i => g.IdEntityDic[i].Card.Id == "ULD_209t");
            Expect(p.Choice.Choices.Count == 4, "four options");
            CoreCostProof.Answer(g, choice);
            Expect(p.HandZone.Single() is Spell && p.HandZone.Single().Card.Id != "ULD_209t", "mystery spell");
        });
        UldumProof.Case("ULD_209", (g, p, id) =>
        {
            var quest = (Spell)Play(g, p, "TLC_460");
            Play(g, p, "ULD_309");
            Play(g, p, id);
            int choice = p.Choice.Choices.First(i => g.IdEntityDic[i].Card.Id != "ULD_209t");
            CoreCostProof.Answer(g, choice);
            var spell = p.HandZone.Single();
            Expect(spell.Id == choice && spell.Cost == Math.Max(0, spell.Card.Cost - 1), "discount Vulpera's chosen spell");
            Expect(quest.QuestProgress == 1 && g.HistoryFacts.Query.Discoveries().Count() == 1, "Vulpera discovers once");
        });
        UldumProof.Case("ULD_229", (g, p, id) =>
        {
            var a = p.DeckZone.Last();
            var b = p.Opponent.DeckZone.Last();
            Play(g, p, id);
            Expect(p.DeckZone.Last() == b && p.Opponent.DeckZone.Last() == a &&
                a.Controller == p.Opponent && b.Controller == p, "swap top entities");
        });
        UldumProof.Case("ULD_304", (g, p, id) =>
        {
            Add(p, "CS2_023"); Add(p, "CS2_029");
            Play(g, p, id);
            Expect(p.BoardZone.Count == 3 && p.BoardZone.Any(m => m.Card.Cost == 3) &&
                p.BoardZone.Any(m => m.Card.Cost == 4), "spell cost buckets");
        });
        UldumProof.Case("ULD_309", (g, p, id) =>
        {
            Play(g, p, id);
            Play(g, p, "ULD_188");
            CoreCostProof.Answer(g, p.Choice.Choices.First());
            Expect(p.HandZone.Single().Cost == 3, "discount after Discover");
        });
        UldumProof.Case("ULD_705", (g, p, id) =>
        {
            Play(g, p, id);
            for (int i = 0; i < 5; i++) Summon(p, id);
            Play(g, p, id);
            Expect(p.BoardZone.Single().Card.Id == "ULD_705t", "sacrifice seven");
            End(g);
            Expect(p.Opponent.Hero.Damage == 20, "Ra");
        });
        UldumProof.Case("ULD_727", (g, p, id) =>
        {
            var quest = (Spell)Play(g, p, "TLC_460");
            Expect(Cards.FromId(id).ConsumesHistory, "enrolls history consumer");
            Kill(g, Summon(p, "CS2_120"));
            Play(g, p, id);
            if (p.Choice != null) CoreCostProof.Answer(g, p.Choice.Choices.First());
            Expect(quest.QuestProgress == 1 && g.HistoryFacts.Query.Discoveries().Count() == 1, "Body Wrapper discovers once");
            Expect(p.DeckZone.Count(x => x.Card.Id == "CS2_120") == 1 && p.HandZone.Count == 0, "return to deck");
        });
    }
}
