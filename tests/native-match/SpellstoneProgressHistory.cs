using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    // Spellstones progress in hand via TAG_SCRIPT_DATA_NUM_1 inline; emitting BlockType.TRIGGER on
    // non-upgrading charges caused the native client to play (and re-enter) the upgrade spell early,
    // deadlocking TriggerSpellController on rapid casts (0.9.0-playtest report SR-20261228-123528-fd3c28-cee1).
    private static void SpellstoneProgressHistory()
    {
        DiamondSpellstoneProgress();
        PearlSpellstoneProgress();
        Console.WriteLine("PASS Spellstone progress history: inline charges, single upgrade TRIGGER, valid native admission");
    }

    private static void DiamondSpellstoneProgress()
    {
        var (match, capture) = AnimationMatch(botTurn: false);
        var game = match.Game;
        var owner = game.CurrentPlayer;
        foreach (var p in new[] { game.Player1, game.Player2 })
            foreach (var c in p.HandZone.ToArray()) p.SetasideZone.Add(p.HandZone.Remove(c));
        var stone = EngineEntity.FromCard(owner, Cards.FromId("LOOT_507"), zone: owner.HandZone);
        int stoneId = stone.Id;
        var dummy = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.BoardZone);
        owner.MaxMana = 10;
        owner.UsedMana = 0;
        FlushFieldHistory(match);

        for (int stage = 0; stage < 2; stage++)
        {
            string expectedNext = stage == 0 ? "LOOT_507t" : "LOOT_507t2";
            for (int cast = 1; cast <= 3; cast++)
            {
                var coin = EngineEntity.FromCard(owner, Cards.FromId("GAME_005"), zone: owner.HandZone);
                int cursor = capture.Packets.Count;
                InvokeProcess(match, PlayCardTask.Any(owner, coin));
                FlushFieldHistory(match);
                var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray();
                Check(stone[GameTag.TAG_SCRIPT_DATA_NUM_1] == cast,
                    $"diamond stage {stage} cast {cast}: counter={stone[GameTag.TAG_SCRIPT_DATA_NUM_1]}");
                Check(!rows.Any(r => r.HasPowerStart && r.PowerStart.Source == stoneId && r.PowerStart.Type == HistoryBlock.Type.TRIGGER),
                    $"diamond stage {stage} cast {cast}: partial charge must not emit TRIGGER block");
            }
            var upgradeCoin = EngineEntity.FromCard(owner, Cards.FromId("GAME_005"), zone: owner.HandZone);
            int upCursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(owner, upgradeCoin));
            FlushFieldHistory(match);
            var upRows = capture.HistorySnapshots(upCursor).SelectMany(p => p.List).ToArray();
            var triggers = upRows.Where(r => r.HasPowerStart && r.PowerStart.Source == stoneId
                && r.PowerStart.Type == HistoryBlock.Type.TRIGGER).ToArray();
            Check(triggers.Length == 1, $"diamond stage {stage} upgrade: expected 1 TRIGGER block, got {triggers.Length}");
            int at = Array.IndexOf(upRows, triggers[0]);
            var body = upRows.Skip(at + 1).TakeWhile(r => !r.HasPowerEnd).ToArray();
            Check(body.Any(r => r.HasChangeEntity && r.ChangeEntity.Entity == stoneId && r.ChangeEntity.Name == expectedNext),
                $"diamond stage {stage} upgrade: expected CHANGE_ENTITY to {expectedNext}");
            Check(stone.Id == stoneId && stone.Card.Id == expectedNext && stone[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0,
                $"diamond stage {stage} upgrade: entity updated in place to {expectedNext}");
        }

        Check(dummy.Health > 0, "diamond test dummy untouched");
        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(p => (IReadOnlyList<PowerHistoryData>)p.List)).Count == 0, "diamond native admission");
        capture.SerializeAll();
    }

    private static void PearlSpellstoneProgress()
    {
        var (match, capture) = AnimationMatch(botTurn: false);
        var game = match.Game;
        var owner = game.CurrentPlayer;
        foreach (var p in new[] { game.Player1, game.Player2 })
            foreach (var c in p.HandZone.ToArray()) p.SetasideZone.Add(p.HandZone.Remove(c));
        var stone = EngineEntity.FromCard(owner, Cards.FromId("LOOT_091"), zone: owner.HandZone);
        int stoneId = stone.Id;
        owner.Hero.Damage = 5;
        FlushFieldHistory(match);

        int cursor = capture.Packets.Count;
        HealingRules.Heal(owner.Hero, new[] { owner.Hero }, 2);
        FlushFieldHistory(match);
        var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray();
        Check(stone[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2,
            $"pearl partial heal: expected counter 2, got {stone[GameTag.TAG_SCRIPT_DATA_NUM_1]}");
        Check(!rows.Any(r => r.HasPowerStart && r.PowerStart.Source == stoneId && r.PowerStart.Type == HistoryBlock.Type.TRIGGER),
            "pearl partial heal must not emit TRIGGER block");

        int upCursor = capture.Packets.Count;
        HealingRules.Heal(owner.Hero, new[] { owner.Hero }, 1);
        FlushFieldHistory(match);
        var upRows = capture.HistorySnapshots(upCursor).SelectMany(p => p.List).ToArray();
        var triggers = upRows.Where(r => r.HasPowerStart && r.PowerStart.Source == stoneId
            && r.PowerStart.Type == HistoryBlock.Type.TRIGGER).ToArray();
        Check(triggers.Length == 1, $"pearl upgrade: expected 1 TRIGGER block, got {triggers.Length}");
        int at = Array.IndexOf(upRows, triggers[0]);
        var body = upRows.Skip(at + 1).TakeWhile(r => !r.HasPowerEnd).ToArray();
        Check(body.Any(r => r.HasChangeEntity && r.ChangeEntity.Entity == stoneId && r.ChangeEntity.Name == "LOOT_091t1"),
            "pearl upgrade: expected CHANGE_ENTITY to LOOT_091t1");
        Check(stone.Id == stoneId && stone.Card.Id == "LOOT_091t1" && stone[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0,
            "pearl upgrade: entity updated in place to LOOT_091t1");

        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(p => (IReadOnlyList<PowerHistoryData>)p.List)).Count == 0, "pearl native admission");
        capture.SerializeAll();
    }
}
