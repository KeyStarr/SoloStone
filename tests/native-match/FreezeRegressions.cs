extern alias TransportFixtures;
using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.SimpleTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void CompleteNpcTurn(NativeMatch match, Capture capture)
    {
        int turn = match.Game.Turn;
        double now = match.NpcClock();
        match.NpcClock = () => now;
        match.SynchronousNpc = true;
        var options = capture.Last<AllOptions>(14);
        SendEndTurn(match, capture);
        for (int i = 0; i < 1000 && match.Game.CurrentPlayer == match.Game.Player2; i++)
        {
            now += 100;
            match.TickNpc();
        }
        Check(match.Game.Turn == turn + 2 && match.Game.CurrentPlayer == match.Game.Player1
            && capture.Last<AllOptions>(14).Id != options.Id, "NPC finished its turn and human options resumed");
    }

    private static void RunJaraxxusPlay()
    {
        foreach (string id in new[] { "EX1_323", "CORE_EX1_323" })
        {
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
                Encounter = new EncounterSpec { PlayerHero = "HERO_07", PlayerDeck = MageRunDeck.Split(',').Append(id).ToArray(),
                    PlayerLoadout = new[] { "LOOTA_846", "LOOTA_803" },
                    NpcHero = "LOOTA_BOSS_18h", NpcDeck = GiantRatDeck.Split(','), FirstPlayer = 1, MissionId = 2663 },
                DebugScenario = DebugScenario.Parse("humanMana=10\nhumanSeat=first")
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            var p = match.Game.Player1;
            var source = p.HandZone.SingleOrDefault(c => c.Card.Id == id) ?? Generic.Draw(p, p.DeckZone.Single(c => c.Card.Id == id));
            var options = PublishOptions(match, capture);
            var visible = DeckDiscoverWireState(History(capture, 0))[source.Id];
            Check(visible.Card == (source is Minion ? "VAN_EX1_323" : "CORE_EX1_323")
                && p.ExtraBattlecry && (source is not Minion || source.Cost == 5), $"{id} run actor {visible} totem={p.ExtraBattlecry} cost={source.Cost} type={source.Card.Type}");
            match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == source.Id), 0, -1, source is Minion ? 1 : 0);
            Check(!p.BoardZone.Any(m => m.Id == source.Id) && p.Hero.Card.Id == (source is Minion ? "EX1_323h" : id)
                && p.Hero.HeroPower.Card.Id == "EX1_tk33" && p.Hero.Weapon.Card.Id == "EX1_323w", id + " run hero replacement");
            if (source is Hero)
                Check(History(capture, 0).Count(row => row.HasFullEntity && row.FullEntity.Name == "EX1_323w") == 2,
                    "Battle Totem equips both copies of Blood Fury");
            CompleteNpcTurn(match, capture);
            AdmitFixture("run-jaraxxus", id, p.PlayerId, capture.HistorySnapshots(), match.Game);
            Check(admissionResults.Last().Faults.Count == 0, id + " Dungeon Run native admission");
        }
    }

    private static void AttendantAfterTrade()
    {
        var (capture, match) = ChoiceRetirementMatch(CardClass.DEATHKNIGHT);
        var game = match.Game; var p = game.Player1;
        var attendant = (Minion)EngineEntity.FromCard(p, Cards.FromId("TIME_100"), zone: p.BoardZone);
        var sidekick = (Minion)EngineEntity.FromCard(p, Cards.FromId("RLK_958"), zone: p.BoardZone);
        sidekick.IsExhausted = false;
        var rook = EngineEntity.FromCard(p.Opponent, Cards.FromId("TIME_217"), zone: p.Opponent.BoardZone);
        var held = (Minion)Generic.DrawCard(p, Cards.FromId("CS2_182"));
        var spell = Generic.DrawCard(p, Cards.FromId("CATA_471"));
        var options = PublishOptions(match, capture);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == spell.Id), 0, -1, 0);
        game.SetRandomSeed(162); // Talanji's four-cost Deathrattle summons Ancient Pterrordax.
        options = capture.Last<AllOptions>(14);
        match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == sidekick.Id), rook.Id, -1, 0);
        Check(p.BoardZone.Any(m => m.Card.Id == "TLC_246") && sidekick.Zone == p.GraveyardZone && p.Choice == null,
            "Sidekick trade summons Pterrordax without opening a Battlecry choice");
        int cursor = capture.Packets.Count;
        CompleteNpcTurn(match, capture);
        Check(held.AttackDamage == 5 && held.Health == 6 && History(capture, cursor).Any(r => r.HasShowEntity
            && r.ShowEntity.Name == "TIME_100e" && SnapshotTag(r, GameTag.ATTACHED) == held.Id),
            "Hourglass Attendant hand buff reaches client during turn transition");
    }

    private static void RewindAfterPowerChange()
    {
        foreach (bool imbue in new[] { true, false })
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.ROGUE);
            var game = match.Game; var p = game.Player1; var old = p.Hero.HeroPower;
            if (imbue) ImbueRules.Imbue(p, p.Hero);
            else new ReplaceHeroPower(Cards.FromId("AT_132_ROGUE")).Process(game, p, p.Hero, null);
            var power = p.Hero.HeroPower;
            var source = imbue ? (IPlayable)power : Generic.DrawCard(p, Cards.FromId("TIME_003"));
            var options = PublishOptions(match, capture);
            match.SendOption(options.Id, options.Options.FindIndex(o => o.MainOption?.Id == source.Id), 0, -1, source is Minion ? 1 : 0);
            var choice = capture.Last<EntityChoices>(17);
            int cursor = capture.Packets.Count;
            match.SendChoices(choice.Id, new List<int> { game.Rewind.RewindEntityId });
            p = game.Player1;
            var rows = History(capture, cursor);
            Check(game.Rewind == null && p.Choice == null && p.Hero.HeroPower.Id == power.Id
                && p.Hero.HeroPower.Card.Id == (imbue ? "END_000p" : "AT_132_ROGUE")
                && rows.Any(r => r.HasFullEntity && r.FullEntity.Entity == power.Id && SnapshotTag(r, GameTag.ZONE) == (int)SabberStoneCore.Enums.Zone.PLAY)
                && game.IdEntityDic[old.Id].Zone == p.SetasideZone, "Rewind restores active and retired power slots");
            Check(!TransportFixtures::TransportInvariants.HeroPowerSlotInvariant.Validate(capture.HistorySnapshots()).Any(), "one active power per slot");
            CompleteNpcTurn(match, capture);
        }
    }

    private static void FreezeRegressions()
    {
        RunJaraxxusPlay();
        AttendantAfterTrade();
        RewindAfterPowerChange();
        Console.WriteLine("PASS Jaraxxus run, Arena trade and Rewind power replacement, including subsequent NPC turns");
    }
}
