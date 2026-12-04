using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using static Core2026Proof;
internal static class BashanaRunetotemProof
{
    internal static void Run() => Unpinned_ExactTwelveBySlots();
    private static void Unpinned_ExactTwelveBySlots() => StandardSetsProof.Case("MEND_046", (g, p, id) => {
        string[] fullRoll = null;
        for (int slots = 4; slots >= 0; slots--)
        {
            PoolPilotProof.EmptyHand(p);
            if (slots > 0) StandardSetsProof.ClearBoard(g, p);
            for (int i = 0; i < (slots == 0 ? 10 : 10 - slots); i++) Add(p, "CS2_120");
            g.SetRandomSeed(7);
            var beforeRoll = g.Random.CaptureState();
            if (slots > 0) Play(g, p, id);
            else
            {
                // A normal play frees a slot, so exercise the Battlecry itself on a full hand.
                var source = p.BoardZone.Single(m => m.Card.Id == id);
                g.TaskQueue.Execute(source.Power.PowerTask, p, source, null);
                g.ProcessTasks();
            }

            Core2026Proof.Check(!beforeRoll.Equals(g.Random.CaptureState()), "Bashana rolls even when no Treant fits");
            var treants = p.HandZone.Where(c => c.Card.Id == "MEND_046t").ToArray();
            var spells = treants.Select(t => PayloadRules.Entries(t, 1).Single().Card).ToArray();
            Core2026Proof.Check(treants.Length == Math.Min(3, slots) && treants.All(t => t.Cost == 1
                && ((Minion)t).AttackDamage == 2 && ((Minion)t).Health == 2), $"Bashana fills {slots} free slots");
            if (slots == 4)
            {
                Core2026Proof.Check(spells.Sum(c => c.Cost) == 12 && spells.All(c => c[GameTag.SPELL_SCHOOL] == 4),
                    "Bashana rolls three Nature spells totaling twelve");
                fullRoll = spells.Select(s => s.Id).ToArray();
                var original = treants[0];
                p.SetasideZone.Add(p.HandZone.Remove(p.HandZone.First(c => c.Card.Id != "MEND_046t")));
                var copy = Generic.Copy(p, p.Hero, original, Zone.HAND);
                g.AuraUpdate();
                Core2026Proof.Check(PayloadRules.Entries(copy, 1).Single().Id != PayloadRules.Entries(original, 1).Single().Id
                    && copy[GameTag.TAG_SCRIPT_DATA_NUM_1] == PayloadRules.Entries(copy, 1).Single().Id
                    && original[GameTag.TAG_SCRIPT_DATA_NUM_1] == PayloadRules.Entries(original, 1).Single().Id,
                    "carved spell copy independent; each Treant references its own carved entity");
            }
            else
                Core2026Proof.Check(spells.Select(s => s.Id).SequenceEqual(fullRoll.Take(slots)), "hand capacity truncates the same roll");
        }
        PoolPilotProof.EmptyHand(p);
        var token = Add(p, "MEND_046t"); PayloadRules.StoreCard(token, 1, Cards.FromId("CS2_005"));
        int armor = p.Hero.Armor; PlayEntity(g, p, token);
        Core2026Proof.Check(p.Hero.Armor == armor + 2, "carved token actually casts its stored Claw");
    });
}
