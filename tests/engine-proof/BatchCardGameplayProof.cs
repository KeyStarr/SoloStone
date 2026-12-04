using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class BatchCardGameplayProof
{
    [GroupProof("batch-card-gameplay")]
    internal static void Run()
    {
        PoisonSeeds();
        DragonSoul();
        Amirdrassil();
        Soletos();
        Console.WriteLine("PASS Poison Seeds (3 board shapes), Dragon Soul (order and turn reset), Amirdrassil (3 charges), Sol'etos (one and both halves)");
    }

    private static void PoisonSeeds()
    {
        foreach (var (friendly, enemy) in new[] { (0, 3), (2, 0), (2, 3) })
        {
            var game = QuestLifecycleProof.Fixture();
            var p = game.Player1;
            for (int i = 0; i < friendly; i++) Summon(p, "CS2_182");
            for (int i = 0; i < enemy; i++) Summon(p.Opponent, "CS2_120");
            Play(game, p, "FP1_019");
            foreach (var (owner, count) in new[] { (p, friendly), (p.Opponent, enemy) })
                Core2026Proof.Check(owner.BoardZone.Count == count && owner.BoardZone.All(m =>
                    m.Card.Id == "FP1_019t" && m.AttackDamage == 2 && m.Health == 2),
                    $"Poison Seeds {friendly}/{enemy}: each side gets one Treant per destroyed minion");
        }
    }

    private static void DragonSoul()
    {
        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        var weapon = Play(game, p, "LOOT_209");
        var yeti = Summon(p, "CS2_182");
        Play(game, p, "CS2_008", p.Opponent.Hero);
        Play(game, p, "CS2_008", p.Opponent.Hero);
        Core2026Proof.Check(weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2 && p.BoardZone.Count == 1, "Dragon Soul waits for three spells");
        End(game);
        Core2026Proof.Check(weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0, "Dragon Soul resets at turn end");
        Play(game, p.Opponent, "CS2_008", p.Hero);
        Core2026Proof.Check(weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0, "Dragon Soul ignores opponent spells");
        End(game);

        for (int turn = 1; turn <= 2; turn++)
        {
            int before = p.BoardZone.Count;
            Play(game, p, "CS2_008", p.Opponent.Hero);
            Play(game, p, "CS2_008", p.Opponent.Hero);
            Core2026Proof.Check(p.BoardZone.Count == before, "Dragon Soul has no carry-over between turns");
            Play(game, p, "CFM_614");
            var dragon = p.BoardZone.Last();
            Core2026Proof.Check(p.BoardZone.Count == before + 1 && yeti.AttackDamage == 4 + turn && yeti.Health == 5 + turn
                && dragon.Card.Id == "LOOT_209t" && dragon.AttackDamage == 5 && dragon.Health == 5,
                "Dragon Soul summons a fresh 5/5 after the third spell buffs the existing board");
            End(game);
            End(game);
        }
    }

    private static void Amirdrassil()
    {
        var game = QuestLifecycleProof.Fixture();
        var p = game.Player1;
        var location = (BoardObject)Play(game, p, "FIR_907");
        Summon(p, "CS2_182");
        int locationSlot = location.ZonePosition;

        for (int use = 1; use <= 3; use++)
        {
            if (use == 2)
                while (!p.BoardZone.IsFull) Summon(p, "CS2_182");

            var existing = p.BoardZone.Select(m => m.Id).ToHashSet();
            p.UsedMana = 6;
            int hand = p.HandZone.Count;
            int armor = p.Hero.Armor;
            int durability = location.Durability;
            var option = p.Options().SingleOrDefault(t => t is ActivateLocationTask && t.Source.Id == location.Id);
            Core2026Proof.Check(option != null && game.Process(option), $"Amirdrassil use {use} is legal");
            var summons = p.BoardZone.Where(m => !existing.Contains(m.Id)).ToArray();
            Core2026Proof.Check(summons.Length == (use == 2 ? 0 : 1)
                && summons.All(m => m.Card.Cost == use && m.ZonePosition == locationSlot + (use == 3 ? 0 : 1)),
                $"Amirdrassil use {use}: summon fits beside location or in its final slot");
            Core2026Proof.Check(p.Hero.Armor == armor + use && p.HandZone.Count == hand + use && p.UsedMana == 6 - use,
                $"Amirdrassil use {use}: armor, draw and Mana refresh scale with uses");
            Core2026Proof.Check((use == 3 || location.Durability == durability - 1) && location.Location.UsesCompleted == use,
                "Amirdrassil spends charge and advances count");
            if (use == 3)
                Core2026Proof.Check(location.Zone == p.GraveyardZone && p.BoardZone.IsFull, "Amirdrassil frees its slot for the final full-board summon");
            else
            {
                Core2026Proof.Check(location[GameTag.LOCATION_ACTION_COOLDOWN] == 1 && !LocationRules.CanActivate(p, location, null),
                    "Amirdrassil enters cooldown even when summon can't fit");
                End(game); End(game);
                Core2026Proof.Check(!LocationRules.CanActivate(p, location, null), "Amirdrassil skips next turn");
                End(game); End(game);
            }
        }
    }

    private static void Soletos()
    {
        foreach (bool history in new[] { true, false })
        foreach (bool both in new[] { false, true })
        {
            var game = QuestLifecycleProof.Fixture(history);
            var p = game.Player1;
            Play(game, p, "TLC_817");
            var firstQuest = p.SecretZone.ModernQuests.Single(q => q.Card.Id == "TLC_817t");
            QuestRules.Advance(firstQuest, 4);
            var first = p.HandZone.Single();
            var health = Cards.FromId("TIME_447e2");
            var stats = Cards.FromId("JAIL_101e");
            Generic.AddEnchantmentBlock(game, health, p.Hero, first);
            Generic.AddEnchantmentBlock(game, health, p.Hero, first);
            Generic.AddEnchantmentBlock(game, stats, p.Hero, first, 3);
            int firstId = first.Id;

            game = Game.LoadSnapshot(game.SaveSnapshot());
            p = game.Player1;
            using (p.HandZone.DeferCardStateEntry())
            {
                QuestRules.Advance(p.SecretZone.ModernQuests.Single(), 4);
                if (both)
                {
                    var second = p.HandZone.Single(c => c.Id != firstId);
                    Generic.AddEnchantmentBlock(game, stats, p.Hero, second, 1, 2);
                }
            }

            var combined = (Minion)p.HandZone.Single();
            Core2026Proof.Check(combined.Card.Id == "TLC_817t5" && combined.AttackDamage == combined.Card.ATK + 3 + (both ? 1 : 0)
                && combined.Health == combined.Card.Health + 7 + (both ? 2 : 0),
                "Sol'etos carries additive stats from each half, including script values");
            Core2026Proof.Check(combined.AppliedEnchantments.Count == (both ? 4 : 3)
                && combined.AppliedEnchantments.All(e => e.Target == combined && e.Creator == p.Hero),
                "Sol'etos receives each buff once, bound to the combined card");
            Core2026Proof.Check(game.IdEntityDic[firstId].AppliedEnchantments.Count == 0, "consumed half releases its enchantments");
            PlayEntity(game, p, combined);
            Core2026Proof.Check(combined.AttackDamage == combined.Card.ATK + 3 + (both ? 1 : 0)
                && combined.Health == combined.Card.Health + 7 + (both ? 2 : 0), "Sol'etos keeps the buffs on play");
        }
    }
}
