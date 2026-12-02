using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static class HeistGeneratedCardTests
{
    [CardTest("PRO_001", "PRO_001a", "PRO_001at", "PRO_001b", "PRO_001c")]
    private static void ChieftainGivesPowerChordsAndEachChordResolves()
    {
        var chordIds = new[] { "PRO_001a", "PRO_001b", "PRO_001c" };
        var warriors = new[] { "CS2_121", "EX1_021", "EX1_023", "EX1_110", "EX1_390", "CS2_179" };
        var received = new HashSet<string>();
        bool independent = false;
        for (int seed = 1; seed <= 30; seed++)
        {
            var game = H.NewGame(seed: seed);
            H.Play(game, "PRO_001");
            var mine = game.Player1.HandZone.Single();
            var theirs = game.Player2.HandZone.Single();
            H.Check(chordIds.Contains(mine.Card.Id) && chordIds.Contains(theirs.Card.Id), "both players gain a chord");
            received.Add(mine.Card.Id);
            independent |= mine.Card.Id != theirs.Card.Id;
        }
        H.Check(received.SetEquals(chordIds) && independent, "independent rolls across the three chords");

        var murlocs = H.NewGame();
        H.Play(murlocs, "PRO_001a");
        var board = murlocs.Player1.BoardZone;
        H.Check(board.Count >= 3 && board.Count <= 5 && board.All(m => m.Card.Id == "PRO_001at"
            && m.AttackDamage == 1 && m.Health == 1 && m.IsRace(Race.MURLOC)), "three to five 1/1 Murlocs");
        var damage = H.NewGame();
        H.Play(damage, "PRO_001b", damage.Player2.Hero);
        H.Eq(4, damage.Player2.Hero.Damage, "target takes four damage");
        H.Eq(1, damage.Player1.HandZone.Count, "caster draws");
        var horde = H.NewGame();
        H.Play(horde, "PRO_001c");
        H.Check(warriors.Contains(horde.Player1.BoardZone.Single().Card.Id), "the Horde minion comes from its entourage");
    }

    [CardTest("DAL_431", "DAL_431t")]
    private static void HagathaOffersTwoSpellsAndHorrorRetainsThem()
    {
        for (int seed = 1; seed <= 10; seed++)
        {
            var game = H.NewGame(p1: CardClass.SHAMAN, seed: seed);
            H.Play(game, "DAL_431");
            var first = Offers(game);
            H.Choose(game);
            game = game.CloneExact();
            var second = Offers(game);
            if (first[0].TargetingType != TargetingType.None)
                H.Check(second.All(c => c.TargetingType == TargetingType.None), "only one taught spell needs a target");
            H.Choose(game, 1);
            var horror = game.Player1.HandZone.Single();
            H.Eq("DAL_431t", horror.Card.Id, "generated Horror");
            H.Eq(first[0].AssetId, horror[GameTag.MODULAR_ENTITY_PART_1], "first spell survives cloning");
            H.Eq(second[1].AssetId, horror[GameTag.MODULAR_ENTITY_PART_2], "second spell");
        }
        var fight = H.NewGame(p1: CardClass.SHAMAN);
        var target = H.Summon(fight.Player2, "CS2_182");
        var taught = Entity.FromCard(fight.Player1, H.Card("DAL_431t"), new Dictionary<GameTag, int> {
            [GameTag.MODULAR_ENTITY_PART_1] = H.Card("EX1_238").AssetId,
            [GameTag.MODULAR_ENTITY_PART_2] = H.Card("EX1_248").AssetId
        }, fight.Player1.HandZone);
        H.Play(fight, taught, target);
        H.Eq(3, target.Damage, "Lightning Bolt hits the chosen target");
        H.Eq(2, fight.Player1.BoardZone.Count(m => m.HasTaunt && m.AttackDamage == 2 && m.Health == 3),
            "Feral Spirit summons both wolves");
        H.Eq(5, fight.Player1.RemainingMana, "only the Horror's cost is paid");
    }

    private static Card[] Offers(Game game)
    {
        var offers = game.Player1.Choice.Choices.Select(i => game.IdEntityDic[i].Card).ToArray();
        H.Check(offers.Length == 3 && offers.Distinct().Count() == 3
            && offers.All(c => c.Type == CardType.SPELL && c.Class == CardClass.SHAMAN), "three distinct Shaman spells");
        return offers;
    }
}
