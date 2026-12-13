using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class RexxarZombeastProof
{
    [GroupProof("rexxar-zombeast")]
    internal static void Run()
    {
        foreach (bool history in new[] { true, false })
        {
            var game = Fixture(history);
            var p = game.Player1;
            var power = p.Hero.HeroPower;
            Core2026Proof.Check(power.Card.Id == "ICC_828p" && game.Process(HeroPowerTask.Any(p)), "Rexxar installs and uses Build-A-Beast");

            var first = p.Choice.Choices.Select(id => game.IdEntityDic[id]).Single(e => e.Card.Id == "TRL_348");
            var second = p.Choice.NextChoice.Choices.Select(id => game.IdEntityDic[id]).Single(e => e.Card.Id == "LOOT_125");
            PlayerDecisionProof.Answer(game, first.Id);
            PlayerDecisionProof.Answer(game, second.Id);

            var crafted = p.HandZone.OfType<Minion>().Single();
            Core2026Proof.Check(crafted.Card.Id == "ICC_828t" && crafted.Card.Rush && crafted.Card.DivineShield && crafted.Card.Poisonous
                && crafted[GameTag.BATTLECRY] == 1, "Zombeast inherits Springpaw's Rush and Battlecry plus Basilisk's Divine Shield and Poisonous");
            Core2026Proof.Check(crafted[GameTag.MODULAR_ENTITY_PART_1] == first.Card.AssetId && crafted[GameTag.MODULAR_ENTITY_PART_2] == second.Card.AssetId
                && crafted[GameTag.DISPLAYED_CREATOR] == power.Id && crafted.Cost == first.Card.Cost + second.Card.Cost,
                "Build-A-Beast keeps both parts, hero power credit and full combined cost");

            if (history) game = Game.LoadSnapshot(game.SaveSnapshot());
            p = game.Player1;
            var beast = (Minion)game.IdEntityDic[crafted.Id];
            var enemy = Summon(p.Opponent, "CS2_200");
            PlayEntity(game, p, beast);
            Core2026Proof.Check(p.HandZone.Single().Card.Id == "TRL_348t", "inherited Springpaw Battlecry adds a Lynx");
            Core2026Proof.Check(beast.HasDivineShield && beast.AttackDamage < enemy.Health, "Zombeast has a shield before combat and needs Poisonous");
            var attacks = p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source.Id == beast.Id).ToArray();
            Core2026Proof.Check(attacks.Length == 1 && attacks[0].Target.Id == enemy.Id && game.Process(attacks[0]),
                "newly played Zombeast can Rush the enemy minion");
            Core2026Proof.Check(enemy.Zone == p.Opponent.GraveyardZone && beast.Zone == p.BoardZone && beast.Damage == 0 && !beast.HasDivineShield,
                "Poisonous kills the target while Divine Shield absorbs retaliation");
        }
        Console.WriteLine("PASS #478 Rexxar Build-A-Beast: Rush, Battlecry, Divine Shield and Poisonous after snapshot and without history");
    }

    private static Game Fixture(bool history)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_231"), 30).ToList();
        var game = new Game(new GameConfig { RandomSeed = 307, StartPlayer = 1, Shuffle = false,
            SkipMulligan = true, Player1HeroClass = CardClass.HUNTER, History = history, Logging = false,
            Player1Deck = deck, Player2Deck = deck.ToList(), FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild });
        game.StartGame();
        PoolPilotProof.EmptyHand(game.Player1);
        Play(game, game.Player1, "ICC_828");
        game.Player1.UsedMana = 0;
        return game;
    }
}
