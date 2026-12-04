using SabberStoneCore.Actions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Snapshots;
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
        LocationDefinitionCompatibility();
        Soletos();
        Console.WriteLine("PASS Poison Seeds (3 board shapes and 2 Deathrattle orders), Dragon Soul (including full board), Amirdrassil (3 charges and definition compatibility), Sol'etos (one and both halves)");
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

        foreach (bool creeperFirst in new[] { false, true })
        {
            var game = QuestLifecycleProof.Fixture();
            var p = game.Player1;
            End(game);
            Play(game, p.Opponent, creeperFirst ? "FP1_002" : "GVG_076");
            Play(game, p.Opponent, creeperFirst ? "GVG_076" : "FP1_002");
            while (!p.Opponent.BoardZone.IsFull) Summon(p.Opponent, "CS2_182");
            End(game);
            Play(game, p, "FP1_019");
            Core2026Proof.Check(p.BoardZone.IsEmpty && p.Opponent.BoardZone.IsFull
                && p.Opponent.BoardZone.Count(m => m.Card.Id == "FP1_019t" && m.Health == 2) == (creeperFirst ? 7 : 5)
                && p.Opponent.BoardZone.Count(m => m.Card.Id == "FP1_002t" && m.Health == 1) == (creeperFirst ? 0 : 2),
                $"Poison Seeds: full enemy board, Creeper played first={creeperFirst}");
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

        while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
        for (int i = 0; i < 3; i++) Play(game, p, "CS2_008", p.Opponent.Hero);
        Core2026Proof.Check(weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && weapon[GameTag.CUSTOM_KEYWORD_EFFECT] == 0
            && p.BoardZone.Count(m => m.Card.Id == "LOOT_209t") == 2, "Dragon Soul resets both counters on a full board");
        Kill(game, yeti);
        for (int i = 0; i < 3; i++) Play(game, p, "CS2_008", p.Opponent.Hero);
        Core2026Proof.Check(p.BoardZone.IsFull && p.BoardZone.Last().Card.Id == "LOOT_209t"
            && p.BoardZone.Last().AttackDamage == 5 && p.BoardZone.Last().Health == 5
            && weapon[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && weapon[GameTag.CUSTOM_KEYWORD_EFFECT] == 0,
            "Dragon Soul summons a 5/5 after opening a slot and casting three more spells in the same turn");
    }

    private static void LocationDefinitionCompatibility()
    {
        var legacy = Cards.FromId("FIR_907").Clone();
        legacy.Power = new Power { LocationActivation = new LocationActivation {
            Task = legacy.Power.LocationActivation.Task,
            Target = LocationTargetKind.Minion,
            RequiresFreeSlot = true
        } };
        string legacyEncoded = SnapshotCodec.EncodeDefinition(legacy, detached: true);
        byte[] legacyRaw = Convert.FromBase64String(legacyEncoded);
        Core2026Proof.Check(!(legacyRaw.Length >= 3 && legacyRaw[0] == 255 && legacyRaw[1] == 255 && legacyRaw[2] == 8),
            "default ClearsSlotBeforeFinalEffect keeps pre-v8 definition wire format");
        var decodedLegacy = SnapshotCodec.DecodeDefinition(legacyEncoded);
        var legacyActivation = decodedLegacy.Power.LocationActivation;
        Core2026Proof.Check(decodedLegacy.Id == "FIR_907" && legacyActivation.Target == LocationTargetKind.Minion
            && legacyActivation.RequiresFreeSlot && legacyActivation.Task != null
            && !legacyActivation.ClearsSlotBeforeFinalEffect
            && SnapshotCodec.EncodeDefinition(decodedLegacy, detached: true) == legacyEncoded,
            "pre-v8 LocationActivation decodes Target/RequiresFreeSlot cleanly and defaults ClearsSlotBeforeFinalEffect to false");

        foreach (var loc in Cards.All.Where(c => c.Power?.LocationActivation != null
            && !c.Power.LocationActivation.ClearsSlotBeforeFinalEffect))
        {
            string encoded = SnapshotCodec.EncodeDefinition(loc, detached: true);
            byte[] raw = Convert.FromBase64String(encoded);
            Core2026Proof.Check(!(raw.Length >= 3 && raw[0] == 255 && raw[1] == 255 && raw[2] == 8),
                loc.Id + " stays on pre-v8 definition wire format");
            var roundTrip = SnapshotCodec.DecodeDefinition(encoded);
            Core2026Proof.Check(roundTrip.Power.LocationActivation.Target == loc.Power.LocationActivation.Target
                && roundTrip.Power.LocationActivation.RequiresFreeSlot == loc.Power.LocationActivation.RequiresFreeSlot
                && !roundTrip.Power.LocationActivation.ClearsSlotBeforeFinalEffect,
                loc.Id + " pre-v8 LocationActivation round-trips cleanly");
        }

        string current = SnapshotCodec.EncodeDefinition(Cards.FromId("FIR_907"), detached: true);
        var restored = SnapshotCodec.DecodeDefinition(current);
        Core2026Proof.Check(Convert.FromBase64String(current).Take(3).SequenceEqual(new byte[] { 255, 255, 8 })
            && restored.Power.LocationActivation.ClearsSlotBeforeFinalEffect
            && !restored.Power.LocationActivation.RequiresFreeSlot && SnapshotCodec.EncodeDefinition(restored) == current,
            "version 8 preserves Amirdrassil's new final-charge slot rule");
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
            Effects.SetCost(1).ApplyTo(first);
            Core2026Proof.Check(first.Cost == 1 && ((Minion)first).AttackDamage == first.Card.ATK + 3
                && ((Minion)first).Health == first.Card.Health + 7, "first half has stat and cost buffs before combining");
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
                    Effects.SetCost(2).ApplyTo(second);
                    Core2026Proof.Check(second.Cost == 2 && ((Minion)second).AttackDamage == second.Card.ATK + 1
                        && ((Minion)second).Health == second.Card.Health + 2, "second half has stat and cost buffs before combining");
                }
            }

            var combined = (Minion)p.HandZone.Single();
            Core2026Proof.Check(combined.Card.Id == "TLC_817t5" && combined.Cost == 5 && combined.AttackDamage == 8
                && combined.Health == 8 && (combined.AppliedEnchantments?.Count ?? 0) == 0,
                $"Sol'etos combines into a fresh 5-cost 8/8 (both halves buffed={both}, history={history})");
            PlayEntity(game, p, combined);
            Core2026Proof.Check(p.UsedMana == 5 && p.BoardZone.All(m => m.AttackDamage == 8 && m.Health == 8),
                "Sol'etos and its Battlecry copy enter as 8/8s after paying 5 mana");
        }
    }
}
