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
