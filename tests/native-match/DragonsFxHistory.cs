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
    private static void DragonsFxHistory()
    {
        GalakrondWireUpgradeAndPlay();
        RollingFireballWire();
        FlikSkyshivWire();
        SharpshooterSteadyShotWire();
        ChromaticEggAndChaosGazerWire();
        Console.WriteLine("PASS Dragons & Galakrond's Awakening native wire FX history");
    }

    private static string DragonsDeckForHero(string hero) =>
        LocalDecks.All.Concat(LocalDecks.PlayerStarterDecks).First(d => !d.IsClassic && d.Hero == hero).Id;

    private static void GalakrondWireUpgradeAndPlay()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, DragonsDeckForHero("HERO_01"), DragonsDeckForHero("HERO_08"), 771)
        {
            IsWild = true,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first\nhumanHand=DRG_650,DRG_242,DRG_242"),
            BotTrace = _ => { },
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var game = match.Game;
        var human = game.Player1;
        var gala = human.HandZone.First(e => e.Card.Id == "DRG_650");
        int galaId = gala.Id;

        int cursor = capture.Packets.Count;
        // Play both Shield of Galakrond cards through the real NativeMatch wire option path.
        for (int i = 0; i < 2; i++)
        {
            human.UsedMana = 0;
            typeof(NativeMatch).GetMethod("SendHumanOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
            var opts = capture.Last<AllOptions>(14);
            var shield = human.HandZone.First(e => e.Card.Id == "DRG_242");
            int idx = opts.Options.FindIndex(o => o.MainOption?.Id == shield.Id);
            Check(idx >= 0, "Shield of Galakrond playable option #" + (i + 1));
            match.SendOption(opts.Id, idx, 0, -1, 1);
        }

        var upgradeRows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray();
        int proxyId = human[GameTag.PROXY_GALAKROND];
        Check(proxyId > 0, "human Player entity sets PROXY_GALAKROND on Invoke");
        Check(upgradeRows.Any(r => r.HasFullEntity && r.FullEntity.Entity == proxyId && r.FullEntity.Name == "DRG_650"),
            "wire publishes named FULL_ENTITY for PROXY_GALAKROND");
        Check(upgradeRows.Any(r => r.HasTagChange && r.TagChange.Entity == human.Id
            && r.TagChange.Tag == (int)GameTag.PROXY_GALAKROND && r.TagChange.Value == proxyId),
            "wire publishes PROXY_GALAKROND tag on human Player entity");
        Check(upgradeRows.Any(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.TRIGGER
            && r.PowerStart.Source == proxyId && r.PowerStart.EffectIndex == 0),
            "wire publishes TRIGGER block sourced from PROXY_GALAKROND for RitualTriggerSpell");
        Check(upgradeRows.Any(r => r.HasChangeEntity && r.ChangeEntity.Entity == proxyId && r.ChangeEntity.Name == "DRG_650t2"),
            "wire publishes CHANGE_ENTITY upgrading PROXY_GALAKROND -> DRG_650t2");
        Check(upgradeRows.Any(r => r.HasChangeEntity && r.ChangeEntity.Entity == galaId && r.ChangeEntity.Name == "DRG_650t2"),
            "wire emits CHANGE_ENTITY upgrading DRG_650 -> DRG_650t2 preserving entity id");

        human.UsedMana = 0;
        typeof(NativeMatch).GetMethod("SendHumanOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
        var playOpts = capture.Last<AllOptions>(14);
        int galaIdx = playOpts.Options.FindIndex(o => o.MainOption?.Id == galaId);
        Check(galaIdx >= 0, "upgraded Galakrond playable via AllOptions");
        match.SendOption(playOpts.Id, galaIdx, 0, -1, 0);

        Check(human.Hero.Card.Id == "DRG_650t2", "Warrior hero became DRG_650t2");
        Check(human.Hero.HeroPower.Card.Id == "DRG_238p", "Hero Power swapped to Galakrond's Might (DRG_238p)");
        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(p => (IReadOnlyList<PowerHistoryData>)p.List)).Count == 0, "Galakrond wire passes R1-R7 admission");
        if (System.IO.File.Exists(ClientTestInputs.CardDatabase)) capture.SerializeAll();
    }

    private static void RollingFireballWire()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, DragonsDeckForHero("HERO_08"), DragonsDeckForHero("HERO_01"), 774)
        {
            IsWild = true,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first\nhumanHand=DRG_321\nnpcBoard=CS2_120,CS2_120,CS2_182"),
            BotTrace = _ => { },
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var m1 = match.Game.Player2.BoardZone[0];
        var m2 = match.Game.Player2.BoardZone[1];
        var m3 = match.Game.Player2.BoardZone[2];
        var rf = human.HandZone.First(e => e.Card.Id == "DRG_321");

        int cursor = capture.Packets.Count;
        var opts = capture.Last<AllOptions>(14);
        int idx = opts.Options.FindIndex(o => o.MainOption?.Id == rf.Id);
        Check(idx >= 0, "Rolling Fireball playable");
        match.SendOption(opts.Id, idx, m1.Id, -1, 0);

        var subs = capture.HistorySnapshots(cursor).SelectMany(p => p.List)
            .Where(r => r.HasSubSpellStart).Select(r => r.SubSpellStart).ToArray();
        Check(subs.Length == 3, "Rolling Fireball wire emits 3 SUB_SPELL_START rows, got " + subs.Length);
        Check(subs[0].SpellPrefabGuid.Contains("e356cb4871f4bc1408c3106661e79b65")
            && subs[0].SourceEntityId == human.Hero.Id && subs[0].TargetEntityIds.SequenceEqual(new[] { m1.Id }),
            "Wire intro sub-spell targets m1 from hero");
        Check(subs[1].SpellPrefabGuid.Contains("161d5760bd9de1e41baf4c5611e61eed")
            && subs[1].SourceEntityId == m1.Id && subs[1].TargetEntityIds.SequenceEqual(new[] { m2.Id }),
            "Wire roll hop 1 targets m2 from m1");
        Check(subs[2].SpellPrefabGuid.Contains("161d5760bd9de1e41baf4c5611e61eed")
            && subs[2].SourceEntityId == m2.Id && subs[2].TargetEntityIds.SequenceEqual(new[] { m3.Id }),
            "Wire roll hop 2 targets m3 from m2");
        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(p => (IReadOnlyList<PowerHistoryData>)p.List)).Count == 0, "Rolling Fireball wire passes R1-R7 admission");
        if (System.IO.File.Exists(ClientTestInputs.CardDatabase)) capture.SerializeAll();
    }

    private static void FlikSkyshivWire()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, DragonsDeckForHero("HERO_03"), DragonsDeckForHero("HERO_01"), 775)
        {
            IsWild = true,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first\nhumanHand=DRG_037,CS2_120\nnpcBoard=CS2_120,CS2_120\nnpcHand=CS2_120"),
            BotTrace = _ => { },
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var primary = match.Game.Player2.BoardZone[0];
        var otherBoard = match.Game.Player2.BoardZone[1];
        var humanHandCopy = human.HandZone.First(e => e.Card.Id == "CS2_120");
        var flik = human.HandZone.First(e => e.Card.Id == "DRG_037");

        int cursor = capture.Packets.Count;
        var opts = capture.Last<AllOptions>(14);
        int idx = opts.Options.FindIndex(o => o.MainOption?.Id == flik.Id);
        Check(idx >= 0, "Flik Skyshiv playable");
        match.SendOption(opts.Id, idx, primary.Id, -1, 1);

        var subs = capture.HistorySnapshots(cursor).SelectMany(p => p.List)
            .Where(r => r.HasSubSpellStart).Select(r => r.SubSpellStart).ToArray();
        // Opponent's hidden hand copy sub-spell is privacy-filtered, while primary + board copy + human hand copy stay visible.
        Check(subs.Length == 3, "Flik Skyshiv wire emits 3 visible SUB_SPELL_START rows (primary, board copy, human hand copy), got " + subs.Length);
        Check(subs[0].SpellPrefabGuid.Contains("de2d29bd758679f40ad4e4fdab58f9eb")
            && subs[0].SourceEntityId == flik.Id && subs[0].TargetEntityIds.SequenceEqual(new[] { primary.Id }),
            "Wire primary sub-spell from Flik to primary");
        Check(subs[1].SpellPrefabGuid.Contains("5a7a446b3bd89494cae17a13e21630fe")
            && subs[1].SourceEntityId == primary.Id && subs[1].TargetEntityIds.SequenceEqual(new[] { otherBoard.Id }),
            "Wire secondary sub-spell from primary to other board copy");
        Check(subs[2].SpellPrefabGuid.Contains("5a7a446b3bd89494cae17a13e21630fe")
            && subs[2].SourceEntityId == primary.Id && subs[2].TargetEntityIds.SequenceEqual(new[] { humanHandCopy.Id }),
            "Wire secondary sub-spell from primary to human hand copy");
        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(p => (IReadOnlyList<PowerHistoryData>)p.List)).Count == 0, "Flik Skyshiv wire passes R1-R7 admission");
        if (System.IO.File.Exists(ClientTestInputs.CardDatabase)) capture.SerializeAll();
    }

    private static void SharpshooterSteadyShotWire()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, DragonsDeckForHero("HERO_05"), DragonsDeckForHero("HERO_08"), 772)
        {
            IsWild = true,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first\nhumanHand=DRG_253\nnpcBoard=CS2_182"),
            BotTrace = _ => { },
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var enemy = match.Game.Player2.BoardZone[0];
        var ss = human.HandZone.First(e => e.Card.Id == "DRG_253");

        int cursor = capture.Packets.Count;
        var opts = capture.Last<AllOptions>(14);
        int ssIdx = opts.Options.FindIndex(o => o.MainOption?.Id == ss.Id);
        Check(ssIdx >= 0, "Dwarven Sharpshooter playable");
        match.SendOption(opts.Id, ssIdx, 0, -1, 1);

        var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToArray();
        Check(rows.Any(r => r.HasTagChange && r.TagChange.Entity == human.Id
            && r.TagChange.Tag == (int)GameTag.STEADY_SHOT_CAN_TARGET && r.TagChange.Value == 1),
            "wire publishes STEADY_SHOT_CAN_TARGET=1 on human Player entity");

        var hpOpts = capture.Last<AllOptions>(14);
        int hpIdx = hpOpts.Options.FindIndex(o => o.MainOption?.Id == human.Hero.HeroPower.Id);
        Check(hpIdx >= 0 && hpOpts.Options[hpIdx].MainOption.Targets.Any(t => t.Id == enemy.Id),
            "Steady Shot wire AllOptions includes enemy minion target");
        match.SendOption(hpOpts.Id, hpIdx, enemy.Id, -1, 0);
        Check(enemy.Damage == 2, "Steady Shot damaged targeted enemy minion over the wire");
        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(p => (IReadOnlyList<PowerHistoryData>)p.List)).Count == 0, "Sharpshooter wire passes R1-R7 admission");
        if (System.IO.File.Exists(ClientTestInputs.CardDatabase)) capture.SerializeAll();
    }

    private static void ChromaticEggAndChaosGazerWire()
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, DragonsDeckForHero("HERO_07"), DragonsDeckForHero("HERO_08"), 773)
        {
            IsWild = true,
            DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first\nhumanHand=DRG_086,YOD_027"),
            BotTrace = _ => { },
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        var human = match.Game.Player1;
        var egg = human.HandZone.First(e => e.Card.Id == "DRG_086");

        var opts = capture.Last<AllOptions>(14);
        int eggIdx = opts.Options.FindIndex(o => o.MainOption?.Id == egg.Id);
        Check(eggIdx >= 0, "Chromatic Egg playable");
        match.SendOption(opts.Id, eggIdx, 0, -1, 1);
        var choices = capture.Last<EntityChoices>(17);
        Check(choices.Entities.Count > 0, "Chromatic Egg presents Discover choices over the wire");
        match.SendChoices(choices.Id, new List<int> { choices.Entities[0] });

        var gazer = human.HandZone.First(e => e.Card.Id == "YOD_027");
        opts = capture.Last<AllOptions>(14);
        int gazerIdx = opts.Options.FindIndex(o => o.MainOption?.Id == gazer.Id);
        Check(gazerIdx >= 0, "Chaos Gazer playable");
        match.SendOption(opts.Id, gazerIdx, 0, -1, 1);

        Check(NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(p => (IReadOnlyList<PowerHistoryData>)p.List)).Count == 0, "Egg and Chaos Gazer wire passes R1-R7 admission");
        if (System.IO.File.Exists(ClientTestInputs.CardDatabase)) capture.SerializeAll();
    }
}
