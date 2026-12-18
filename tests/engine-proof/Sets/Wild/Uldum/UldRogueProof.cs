using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class UldRogueProof
{
    private static void Expect(bool value, string message) => Core2026Proof.Check(value, message);

    internal static void Run()
    {
        UldumProof.Case("ULD_186", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.HandZone.Single().Card[GameTag.REBORN] == 1, "Reborn pool");
        });
        UldumProof.Case("ULD_231", (g, p, id) =>
        {
            Play(g, p, id); Play(g, p, "ULD_285");
            Expect(p.HandZone.Single().Card[GameTag.COMBO] == 1, "Combo pool");
        });
        UldumProof.Case("ULD_280", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Kill(g, (Minion)Play(g, p, id));
            Expect(enemy.Zone == p.Opponent.HandZone, "return enemy");
        });
        UldumProof.Case("ULD_285", (g, p, id) =>
        {
            Play(g, p, id);
            Expect(p.Hero.Weapon.AttackDamage == 2, "first");
            Play(g, p, id);
            Expect(p.Hero.Weapon.AttackDamage == 4, "combo");
        });
        UldumProof.Case("ULD_286", (g, p, id) =>
        {
            var enemy = Summon(p.Opponent, "CS2_182");
            Play(g, p, id, enemy);
            Play(g, p, "EX1_246", enemy);
            var restored = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
            var display = restored.Player1.DeckZone.Where(x => x.Card.Id == "ULD_286t")
                .Select(x => x[GameTag.TAG_SCRIPT_DATA_NUM_1]).Distinct().Single();
            Expect(display != enemy.Id && restored.IdEntityDic[display].Card.Id == "CS2_182"
                && restored.Player1.Opponent.BoardZone.Single().Card.Id != "CS2_182", "frozen Shadow name after Hex and restore");
            var shadows = p.DeckZone.Where(x => x.Card.Id == "ULD_286t").ToArray();
            Expect(shadows.Length == 3, "shuffle three");
            foreach (var shadow in shadows) if (shadow.Zone == p.DeckZone) Generic.Draw(p, shadow);
            g.DeathProcessingAndAuraUpdate();
            Expect(p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 3 && p.HandZone.Count >= 1, "draw summons");
        });
        UldumProof.Case("ULD_288", (g, p, id) =>
        {
            var egg = (Minion)Add(p, "ULD_174");
            Play(g, p, id);
            Expect(egg.AttackDamage == 1 && egg.Health == 1 && egg.Cost == 1, "change Deathrattle");
        });
        foreach (var key in new[] { "ULD_327", "ULD_328" })
            UldumProof.Case(key, (g, p, id) =>
            {
                Play(g, p, id);
                Expect(p.HandZone.Count == (id == "ULD_327" ? 1 : 2) &&
                    p.HandZone.All(x => x.Card.Class != CardClass.NEUTRAL && !CardClassRules.IsClassCard(x.Card, p.HeroClass)), "off class");
            });
        UldumProof.Case("ULD_715", (g, p, id) =>
        {
            Play(g, p, id);
            foreach (var player in new[] { p, p.Opponent })
                Expect(player.Hero.Weapon.Card.Id == "ULD_715t" && player.Hero.Weapon[GameTag.POISONOUS] == 1, "two poisonous knives");
        });
    }
}
