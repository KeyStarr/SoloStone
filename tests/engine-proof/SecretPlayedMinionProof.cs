using SabberStoneCore.Config;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

internal static class SecretPlayedMinionProof
{
    [GroupProof("secret-played-minion")]
    internal static void Run()
    {
        foreach (var (id, hero) in new[] {
            ("EX1_294", CardClass.MAGE), ("EX1_609", CardClass.HUNTER), ("EX1_379", CardClass.PALADIN) })
        {
            var game = new Game(new GameConfig { RandomSeed = 3, StartPlayer = 1, Shuffle = false,
                SkipMulligan = true, Player1HeroClass = hero, Player2HeroClass = CardClass.WARRIOR });
            game.StartGame();
            var owner = game.Player1;
            var enemy = game.Player2;
            var secret = Play(game, owner, id);
            End(game);

            // Model a played minion whose death has resolved and whose pending-death flag has been cleared.
            var doomed = Cards.FromId("CS2_231").Clone();
            doomed.Tags[GameTag.BATTLECRY] = 1;
            doomed.Power = new Power { PowerTask = new CustomTask((g, _, source, _, _) =>
            {
                var minion = (Minion)source;
                minion.Destroy();
                g.DeathProcessingAndAuraUpdate();
                minion.ToBeDestroyed = false;
            }) };
            var victim = (Minion)Entity.FromCard(enemy, doomed, zone: enemy.HandZone);
            PlayEntity(game, enemy, victim);
            Core2026Proof.Check(victim.Zone == enemy.GraveyardZone && !victim.ToBeDestroyed,
                $"{id}: played minion finished dying (zone {victim.Zone.Type}, pending death {victim.ToBeDestroyed})");
            Core2026Proof.Check(secret.Zone == owner.SecretZone && owner.BoardZone.Count == 0,
                id + " stays hidden after the played minion dies");

            Play(game, enemy, "CORE_BT_156");
            Core2026Proof.Check(secret.Zone == owner.SecretZone, id + " stays hidden when the played minion is Untouchable");

            var live = (Minion)Play(game, enemy, "CS2_182");
            Core2026Proof.Check(secret.Zone != owner.SecretZone, id + " reveals on a surviving minion");
            Core2026Proof.Check(id switch {
                "EX1_294" => owner.BoardZone.Single().Card.Id == live.Card.Id,
                "EX1_609" => live.Damage == 4,
                _ => live.Health == 1
            }, id + " resolves on the surviving minion");
        }
        Console.WriteLine("PASS Mirror Entity, Snipe and Repentance wait for a surviving, touchable played minion");
    }
}
