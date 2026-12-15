using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldWarlockProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_160", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.Choice.Choices.Count == 3, "three options");
            CoreCostProof.Answer(g, p.Choice.Choices.First());
            Expect(p.HandZone.Single().Card[GameTag.MARK_OF_EVIL] == 1, "selected Lackey");
        });
        UldumProof.Case("ULD_161", (g, p, id) =>
        {
            var body = (Minion)Play(g, p, id);
            End(g); End(g);
            Attack(g, body, p.Opponent.Hero);
            Expect(p.Hero.Damage == 3, "self damage");
        });
        UldumProof.Case("ULD_162", (g, p, id) =>
        {
            var lackey = Summon(p, "DAL_614");
            Play(g, p, id, lackey);
            Expect(lackey.Zone == p.GraveyardZone && p.BoardZone.Any(m => m.Card.Id == "ULD_162t"), "sacrifice");
        });
        UldumProof.Case("ULD_163", (g, p, id) =>
        {
            Add(p, "CS2_120"); Add(p, "CS2_182");
            var body = (Minion)Play(g, p, id);
            Expect(p.HandZone.Single().Card.Id == "CS2_120", "discard highest");
            var restored = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
            Kill(restored, restored.Player1.BoardZone.Single());
            Kill(g, body);
            foreach (var owner in new[] { p, restored.Player1 })
                Expect(owner.HandZone.Count(x => x.Card.Id == "CS2_182") == 2, "payload restored");
        });
        UldumProof.Case("ULD_165", (g, p, id) =>
        {
            var victim = Summon(p.Opponent, "CS2_182");
            victim.Damage = 2; Play(g, p, id, victim);
            Expect(p.Hero.Damage == 3 && victim.Zone == p.Opponent.GraveyardZone, "current health");
        });
        UldumProof.Case("ULD_167", (g, p, id) =>
        {
            Play(g, p, id); Play(g, p, "EX1_319");
            Expect(p.BoardZone.Count == 3 && p.BoardZone.Any(m => m.Card.Cost == 3), "self damage summon");
        });
        UldumProof.Case("ULD_168", (g, p, id) =>
        {
            var first = Summon(p, "DAL_614");
            Kill(g, (Minion)Play(g, p, id));
            var later = Summon(p, "DAL_614");
            Expect(first.AttackDamage == 4 && later.Health == 4, "persistent Lackeys");
        });
        UldumProof.Case("ULD_324", (g, p, id) =>
        {
            var victim = Summon(p.Opponent, "CS2_182");
            Play(g, p, id, victim);
            Expect(victim.Zone == p.Opponent.GraveyardZone && p.DeckZone.Count(x => x.Card.Id == "ULD_324t") == 3, "three Imps");
        });
        UldumProof.Case("ULD_717", (g, p, id) =>
        {
            Summon(p, "ULD_174"); Summon(p, "CS2_120");
            for (int i = 0; i < 3; i++) Summon(p.Opponent, "CS2_182");
            Play(g, p, id);
            Expect(p.BoardZone.Single().Card.Id == "ULD_174t" && p.Opponent.BoardZone.Count == 1, "deathrattle not sacrificed");
        });
    }
}
