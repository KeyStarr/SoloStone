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
        JasperSpellstoneProgress();
        RubySpellstoneProgress();
        OnyxSpellstoneProgress();
        SapphireSpellstoneProgress();
        Console.WriteLine("PASS Spellstone progress history: all 6 families (12 tiers), inline wire TAG_CHANGE, single upgrade TRIGGER, no duplicate TARGET metadata, valid native admission");
    }

    private static (NativeMatch Match, Capture Capture, IPlayable Stone, int StoneId) SetupSpellstone(string cardId)
    {
        var (match, capture) = AnimationMatch(botTurn: false);
        var game = match.Game;
        var owner = game.CurrentPlayer;
        foreach (var p in new[] { game.Player1, game.Player2 })
            foreach (var c in p.HandZone.ToArray()) p.SetasideZone.Add(p.HandZone.Remove(c));
        var stone = EngineEntity.FromCard(owner, Cards.FromId(cardId), zone: owner.HandZone);
        owner.BaseMana = 10;
        owner.UsedMana = 0;
        FlushFieldHistory(match);
        return (match, capture, stone, stone.Id);
    }

    private static void CheckInlineCharge(PowerHistoryData[] rows, IPlayable stone, int stoneId, int expectedCounter, string label)
    {
        Check(stone[GameTag.TAG_SCRIPT_DATA_NUM_1] == expectedCounter,
            $"{label}: engine counter expected {expectedCounter}, got {stone[GameTag.TAG_SCRIPT_DATA_NUM_1]}");
        Check(!rows.Any(r => r.HasPowerStart && r.PowerStart.Source == stoneId && r.PowerStart.Type == HistoryBlock.Type.TRIGGER),
            $"{label}: partial charge must not emit TRIGGER block");
        Check(rows.Any(r => r.HasTagChange && r.TagChange.Entity == stoneId
                && r.TagChange.Tag == (int)GameTag.TAG_SCRIPT_DATA_NUM_1 && r.TagChange.Value == expectedCounter),
            $"{label}: partial charge must retain wire TAG_CHANGE({stoneId}, TAG_SCRIPT_DATA_NUM_1, {expectedCounter})");
    }

    private static void CheckUpgradeTrigger(PowerHistoryData[] rows, IPlayable stone, int stoneId, string expectedNext, string label)
    {
        var triggers = rows.Where(r => r.HasPowerStart && r.PowerStart.Source == stoneId
            && r.PowerStart.Type == HistoryBlock.Type.TRIGGER).ToArray();
        Check(triggers.Length == 1, $"{label}: expected 1 TRIGGER block, got {triggers.Length}");
        int at = Array.IndexOf(rows, triggers[0]);
        var body = rows.Skip(at + 1).TakeWhile(r => !r.HasPowerEnd).ToArray();
        Check(body.Any(r => r.HasChangeEntity && r.ChangeEntity.Entity == stoneId && r.ChangeEntity.Name == expectedNext),
            $"{label}: expected CHANGE_ENTITY to {expectedNext}");
        Check(stone.Id == stoneId && stone.Card.Id == expectedNext && stone[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0,
            $"{label}: entity updated in place to {expectedNext}");
    }

    private static void FinishSpellstoneMatch(Capture capture, string label)
    {
        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(p => (IReadOnlyList<PowerHistoryData>)p.List)).Count == 0, $"{label}: native admission");
        capture.SerializeAll();
    }

    private static void DiamondSpellstoneProgress()
    {
        var (match, capture, stone, stoneId) = SetupSpellstone("LOOT_507");
        var owner = match.Game.CurrentPlayer;
        var dummy = (Minion)EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.BoardZone);
        var enemy = (Minion)EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_182"), zone: owner.Opponent.BoardZone);
        FlushFieldHistory(match);

        for (int stage = 0; stage < 2; stage++)
        {
            string expectedNext = stage == 0 ? "LOOT_507t" : "LOOT_507t2";
            for (int cast = 1; cast <= 3; cast++)
            {
                int cursor = capture.Packets.Count;
                if (stage == 0 && cast == 1)
                {
                    // Regression check (PowerHistory.UnwrapTagChangeOnlyBlock): unwrapping a nested
                    // partial Spellstone progress block must not set parent HasEffects and cause
                    // duplicate MetaDataType.TARGET entries in the enclosing targeted PLAY block.
                    var smite = EngineEntity.FromCard(owner, Cards.FromId("CS1_130"), zone: owner.HandZone);
                    InvokeProcess(match, PlayCardTask.Any(owner, smite, target: enemy));
                    FlushFieldHistory(match);
                    var smiteRows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray();
                    CheckInlineCharge(smiteRows, stone, stoneId, cast, $"diamond stage {stage} targeted cast {cast}");
                    var targetMeta = smiteRows.Where(r => r.HasMetaData && (int)r.MetaData.Type == (int)MetaDataType.TARGET).ToArray();
                    Check(targetMeta.Length == 1 && targetMeta[0].MetaData.Info.SequenceEqual(new[] { enemy.Id }),
                        $"diamond stage {stage} targeted cast: expected exactly 1 TARGET metadata for enemy {enemy.Id}, got {targetMeta.Length}");
                }
                else
                {
                    var coin = EngineEntity.FromCard(owner, Cards.FromId("GAME_005"), zone: owner.HandZone);
                    InvokeProcess(match, PlayCardTask.Any(owner, coin));
                    FlushFieldHistory(match);
                    var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray();
                    CheckInlineCharge(rows, stone, stoneId, cast, $"diamond stage {stage} cast {cast}");
                }
            }
            var upgradeCoin = EngineEntity.FromCard(owner, Cards.FromId("GAME_005"), zone: owner.HandZone);
            int upCursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(owner, upgradeCoin));
            FlushFieldHistory(match);
            var upRows = capture.HistorySnapshots(upCursor).SelectMany(p => p.List).ToArray();
            CheckUpgradeTrigger(upRows, stone, stoneId, expectedNext, $"diamond stage {stage} upgrade");
        }

        Check(dummy.Health > 0, "diamond test dummy untouched");
        FinishSpellstoneMatch(capture, "diamond");
    }

    private static void PearlSpellstoneProgress()
    {
        var (match, capture, stone, stoneId) = SetupSpellstone("LOOT_091");
        var owner = match.Game.CurrentPlayer;
        for (int stage = 0; stage < 2; stage++)
        {
            string expectedNext = stage == 0 ? "LOOT_091t1" : "LOOT_091t2";
            owner.Hero.Damage = 5;
            FlushFieldHistory(match);

            int cursor = capture.Packets.Count;
            HealingRules.Heal(owner.Hero, new[] { owner.Hero }, 2);
            FlushFieldHistory(match);
            CheckInlineCharge(capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray(),
                stone, stoneId, 2, $"pearl stage {stage} partial heal");

            int upCursor = capture.Packets.Count;
            HealingRules.Heal(owner.Hero, new[] { owner.Hero }, 1);
            FlushFieldHistory(match);
            CheckUpgradeTrigger(capture.HistorySnapshots(upCursor).SelectMany(p => p.List).ToArray(),
                stone, stoneId, expectedNext, $"pearl stage {stage} upgrade");
        }
        FinishSpellstoneMatch(capture, "pearl");
    }

    private static void JasperSpellstoneProgress()
    {
        var (match, capture, stone, stoneId) = SetupSpellstone("LOOT_051");
        var owner = match.Game.CurrentPlayer;
        for (int stage = 0; stage < 2; stage++)
        {
            string expectedNext = stage == 0 ? "LOOT_051t1" : "LOOT_051t2";
            int cursor = capture.Packets.Count;
            owner.Hero.GainArmor(owner.Hero, 2);
            FlushFieldHistory(match);
            CheckInlineCharge(capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray(),
                stone, stoneId, 2, $"jasper stage {stage} partial armor");

            int upCursor = capture.Packets.Count;
            owner.Hero.GainArmor(owner.Hero, 1);
            FlushFieldHistory(match);
            CheckUpgradeTrigger(capture.HistorySnapshots(upCursor).SelectMany(p => p.List).ToArray(),
                stone, stoneId, expectedNext, $"jasper stage {stage} upgrade");
        }
        FinishSpellstoneMatch(capture, "jasper");
    }

    private static void RubySpellstoneProgress()
    {
        var (match, capture, stone, stoneId) = SetupSpellstone("LOOT_103");
        var owner = match.Game.CurrentPlayer;
        for (int stage = 0; stage < 2; stage++)
        {
            string expectedNext = stage == 0 ? "LOOT_103t1" : "LOOT_103t2";
            var first = EngineEntity.FromCard(owner, Cards.FromId("UNG_809t1"), zone: owner.HandZone);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(owner, first, zonePosition: 0));
            FlushFieldHistory(match);
            CheckInlineCharge(capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray(),
                stone, stoneId, 1, $"ruby stage {stage} partial elemental");

            var second = EngineEntity.FromCard(owner, Cards.FromId("UNG_809t1"), zone: owner.HandZone);
            int upCursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(owner, second, zonePosition: 0));
            FlushFieldHistory(match);
            CheckUpgradeTrigger(capture.HistorySnapshots(upCursor).SelectMany(p => p.List).ToArray(),
                stone, stoneId, expectedNext, $"ruby stage {stage} upgrade");
        }
        FinishSpellstoneMatch(capture, "ruby");
    }

    private static void OnyxSpellstoneProgress()
    {
        var (match, capture, stone, stoneId) = SetupSpellstone("LOOT_503");
        var owner = match.Game.CurrentPlayer;
        for (int stage = 0; stage < 2; stage++)
        {
            string expectedNext = stage == 0 ? "LOOT_503t" : "LOOT_503t2";
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            for (int cast = 1; cast <= 2; cast++)
            {
                var dr = EngineEntity.FromCard(owner, Cards.FromId("EX1_096"), zone: owner.HandZone);
                int cursor = capture.Packets.Count;
                InvokeProcess(match, PlayCardTask.Any(owner, dr, zonePosition: 0));
                FlushFieldHistory(match);
                CheckInlineCharge(capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray(),
                    stone, stoneId, cast, $"onyx stage {stage} deathrattle {cast}");
            }
            var upDr = EngineEntity.FromCard(owner, Cards.FromId("EX1_096"), zone: owner.HandZone);
            int upCursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(owner, upDr, zonePosition: 0));
            FlushFieldHistory(match);
            CheckUpgradeTrigger(capture.HistorySnapshots(upCursor).SelectMany(p => p.List).ToArray(),
                stone, stoneId, expectedNext, $"onyx stage {stage} upgrade");
        }
        FinishSpellstoneMatch(capture, "onyx");
    }

    private static void SapphireSpellstoneProgress()
    {
        var (match, capture, stone, stoneId) = SetupSpellstone("LOOT_064");
        var owner = match.Game.CurrentPlayer;
        for (int stage = 0; stage < 2; stage++)
        {
            string expectedNext = stage == 0 ? "LOOT_064t1" : "LOOT_064t2";
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            owner.OverloadLocked = 0;
            owner.OverloadOwed = 0;
            for (int cast = 1; cast <= 2; cast++)
            {
                var bolt = EngineEntity.FromCard(owner, Cards.FromId("EX1_238"), zone: owner.HandZone);
                int cursor = capture.Packets.Count;
                InvokeProcess(match, PlayCardTask.Any(owner, bolt, target: owner.Opponent.Hero));
                FlushFieldHistory(match);
                CheckInlineCharge(capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray(),
                    stone, stoneId, cast, $"sapphire stage {stage} overload {cast}");
            }
            var upBolt = EngineEntity.FromCard(owner, Cards.FromId("EX1_238"), zone: owner.HandZone);
            int upCursor = capture.Packets.Count;
            InvokeProcess(match, PlayCardTask.Any(owner, upBolt, target: owner.Opponent.Hero));
            FlushFieldHistory(match);
            CheckUpgradeTrigger(capture.HistorySnapshots(upCursor).SelectMany(p => p.List).ToArray(),
                stone, stoneId, expectedNext, $"sapphire stage {stage} upgrade");
        }
        FinishSpellstoneMatch(capture, "sapphire");
    }
}
