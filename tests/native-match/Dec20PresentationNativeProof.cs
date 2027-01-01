using System;
using System.Linq;
using System.Reflection;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    [GroupProof("dec20-draw-summon-native", ProofKind.Native)]
    private static void DrawSummonPresentation()
    {
        foreach (bool opponent in new[] { false, true })
        {
            var game = DrawFixture();
            var owner = opponent ? game.Player2 : game.Player1;
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
            var card = EngineEntity.FromCard(owner, Cards.FromId("EDR_260t"), zone: owner.DeckZone);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            game.PowerHistory.Last.Clear();
            int before = DrawRows(capture).Count();
            Generic.Draw(owner, card);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            var rows = DrawRows(capture).Skip(before).ToArray();
            Check(card.Zone == owner.BoardZone && rows.Any(row => row.PowerStart?.Source == card.Id
                && row.PowerStart.TriggerKeyword == 3128), "Summoned When Drawn uses its native trigger");
            Check(!rows.Any(row => row.TagChange?.Entity == card.Id && row.TagChange.Tag == (int)GameTag.ZONE
                && row.TagChange.Value == (int)EngineZone.HAND
                || row.ShowEntity?.Entity == card.Id && row.ShowEntity.Tags.Any(tag =>
                    tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.HAND)), "drawn summon bypasses the hand on the wire");
        }
    }

    [GroupProof("dec20-dirty-rat-native", ProofKind.Native)]
    private static void DirtyRatPresentation()
    {
        var game = DrawFixture();
        Check(game.Process(EndTurnTask.Any(game.Player1)), "pass to opponent");
        foreach (var card in game.Player1.HandZone.ToArray()) game.Player1.SetasideZone.Add(game.Player1.HandZone.Remove(card));
        var target = EngineEntity.FromCard(game.Player1, Cards.FromId("CS2_182"), zone: game.Player1.HandZone);
        var rat = EngineEntity.FromCard(game.Player2, Cards.FromId("CORE_CFM_790"), zone: game.Player2.HandZone);
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
        send.Invoke(match, new object[] { game.PowerHistory.Last });
        game.PowerHistory.Last.Clear();
        int before = DrawRows(capture).Count();
        Check(game.Process(PlayCardTask.Any(game.Player2, rat)), "opponent plays Dirty Rat");
        send.Invoke(match, new object[] { game.PowerHistory.Last });
        var rows = DrawRows(capture).Skip(before).ToArray();
        Check(target.Zone == game.Player1.BoardZone, "Dirty Rat pulls the same original");
        Check(!rows.Any(row => row.ShowEntity?.Entity == target.Id && row.ShowEntity.Tags.Any(tag =>
            tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.HAND)
            || row.TagChange?.Entity == target.Id && row.TagChange.Tag == (int)GameTag.ZONE
            && row.TagChange.Value == (int)EngineZone.SETASIDE), "Dirty Rat has no separate hand reveal or intermediate zone");
        Check(rows.Any(row => row.ShowEntity?.Entity == target.Id && row.ShowEntity.Tags.Any(tag =>
            tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.PLAY)), "Dirty Rat publishes one board-entry snapshot");
    }

    [GroupProof("hand-summon-transition-native", ProofKind.Native)]
    private static void HandSummonTransitionPresentation()
    {
        static void AssertSingleBoardEntry(PegasusGame.PowerHistoryData[] rows, int id, string label)
        {
            Check(!rows.Any(row => row.ShowEntity?.Entity == id && row.ShowEntity.Tags.Any(tag =>
                tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.HAND)),
                label + ": no separate hand reveal before moving to PLAY");
            Check(!rows.Any(row => row.TagChange?.Entity == id && row.TagChange.Tag == (int)GameTag.ZONE
                && row.TagChange.Value == (int)EngineZone.PLAY),
                label + ": no split TAG_CHANGE ZONE=PLAY separate from SHOW_ENTITY");
            Check(rows.Count(row => row.ShowEntity?.Entity == id && row.ShowEntity.Name.Length > 0
                && row.ShowEntity.Tags.Any(tag => tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.PLAY)) == 1,
                label + ": publishes exactly one PLAY SHOW_ENTITY transition");
        }

        // #865: LOOT_420 (Skull of the Man'ari), including Colossal Demon TSC_219 from hand.
        foreach (bool opponent in new[] { false, true })
        foreach (string demonId in new[] { "CS2_064", "TSC_219" })
        {
            var game = DrawFixture();
            var owner = opponent ? game.Player2 : game.Player1;
            if (opponent) Check(game.Process(EndTurnTask.Any(game.Player1)), "pass to opponent for Skull");
            owner.BaseMana = 10; owner.UsedMana = 0;
            foreach (var card in owner.HandZone.ToArray()) owner.SetasideZone.Add(owner.HandZone.Remove(card));
            var skull = EngineEntity.FromCard(owner, Cards.FromId("LOOT_420"), zone: owner.HandZone);
            Check(game.Process(PlayCardTask.Any(owner, skull)), "equip Skull of the Man'ari");
            var demon = EngineEntity.FromCard(owner, Cards.FromId(demonId), zone: owner.HandZone);
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            game.PowerHistory.Last.Clear();
            Check(game.Process(EndTurnTask.Any(owner)), "end owner turn");
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            game.PowerHistory.Last.Clear();
            int before = DrawRows(capture).Count();
            Check(game.Process(EndTurnTask.Any(owner.Opponent)), "start owner turn for Skull trigger");
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            var rows = DrawRows(capture).Skip(before).ToArray();
            Check(demon.Zone == owner.BoardZone, $"LOOT_420 ({demonId}, opp={opponent}) summons demon from hand");
            AssertSingleBoardEntry(rows, demon.Id, $"LOOT_420 ({demonId}, opp={opponent})");
        }

        // #865: CFM_750 (Krul the Unshackled) summoning multiple Demons from hand.
        foreach (bool opponent in new[] { false, true })
        {
            var game = DrawFixture();
            var owner = opponent ? game.Player2 : game.Player1;
            if (opponent) Check(game.Process(EndTurnTask.Any(game.Player1)), "pass to opponent for Krul");
            owner.BaseMana = 10; owner.UsedMana = 0;
            foreach (var card in owner.HandZone.ToArray()) owner.SetasideZone.Add(owner.HandZone.Remove(card));
            foreach (var card in owner.DeckZone.ToArray()) owner.SetasideZone.Add(owner.DeckZone.Remove(card));
            var d1 = EngineEntity.FromCard(owner, Cards.FromId("CS2_064"), zone: owner.HandZone);
            var d2 = EngineEntity.FromCard(owner, Cards.FromId("EX1_301"), zone: owner.HandZone);
            var krul = EngineEntity.FromCard(owner, Cards.FromId("CFM_750"), zone: owner.HandZone);
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            game.PowerHistory.Last.Clear();
            int before = DrawRows(capture).Count();
            Check(game.Process(PlayCardTask.Any(owner, krul)), "play Krul");
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            var rows = DrawRows(capture).Skip(before).ToArray();
            Check(d1.Zone == owner.BoardZone && d2.Zone == owner.BoardZone, $"CFM_750 (opp={opponent}) summons both demons");
            AssertSingleBoardEntry(rows, d1.Id, $"CFM_750 d1 (opp={opponent})");
            AssertSingleBoardEntry(rows, d2.Id, $"CFM_750 d2 (opp={opponent})");
        }

        // #865: SCH_181 (Archwitch Willow) summoning one Demon from hand and one from deck.
        foreach (bool opponent in new[] { false, true })
        {
            var game = DrawFixture();
            var owner = opponent ? game.Player2 : game.Player1;
            if (opponent) Check(game.Process(EndTurnTask.Any(game.Player1)), "pass to opponent for Willow");
            owner.BaseMana = 10; owner.UsedMana = 0;
            foreach (var card in owner.HandZone.ToArray()) owner.SetasideZone.Add(owner.HandZone.Remove(card));
            foreach (var card in owner.DeckZone.ToArray()) owner.SetasideZone.Add(owner.DeckZone.Remove(card));
            var handDemon = EngineEntity.FromCard(owner, Cards.FromId("CS2_064"), zone: owner.HandZone);
            var deckDemon = EngineEntity.FromCard(owner, Cards.FromId("CS2_065"), zone: owner.DeckZone);
            var willow = EngineEntity.FromCard(owner, Cards.FromId("SCH_181"), zone: owner.HandZone);
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            game.PowerHistory.Last.Clear();
            int before = DrawRows(capture).Count();
            Check(game.Process(PlayCardTask.Any(owner, willow)), "play Archwitch Willow");
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            var rows = DrawRows(capture).Skip(before).ToArray();
            Check(handDemon.Zone == owner.BoardZone && deckDemon.Zone == owner.BoardZone, $"SCH_181 (opp={opponent}) summons hand & deck demons");
            AssertSingleBoardEntry(rows, handDemon.Id, $"SCH_181 hand demon (opp={opponent})");
        }
    }
    [GroupProof("dec20-hero-death-native", ProofKind.Native)]
    private static void DefeatedHeroPresentation()
    {
        foreach (bool lethal in new[] { false, true })
        {
            var game = DrawFixture();
            var enemy = game.Player2;
            var fireball = Generic.DrawCard(game.Player1, Cards.FromId("CS2_029"));
            enemy.Hero.Damage = 29;
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            var send = typeof(NativeMatch).GetMethod("SendHistory", BindingFlags.Instance | BindingFlags.NonPublic);
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            game.PowerHistory.Last.Clear();
            int before = DrawRows(capture).Count();
            Check(game.Process(lethal ? PlayCardTask.Any(game.Player1, fireball, enemy.Hero) : ConcedeTask.Any(enemy)),
                "match settles from the requested ending");
            send.Invoke(match, new object[] { game.PowerHistory.Last });
            var rows = DrawRows(capture).Skip(before).ToList();
            int death = rows.FindIndex(row => row.TagChange?.Entity == enemy.Hero.Id && row.TagChange.Tag == (int)GameTag.ZONE
                && row.TagChange.Value == (int)EngineZone.GRAVEYARD);
            int result = rows.FindIndex(row => row.TagChange?.Entity == game.Player1.Id
                && row.TagChange.Tag == (int)GameTag.PLAYSTATE && row.TagChange.Value == (int)PlayState.WON);
            Check(result >= 0 && (lethal ? death >= 0 && death < result : death < 0),
                "only lethal damage sends the hero death transition before the winning result");
        }
    }
}
