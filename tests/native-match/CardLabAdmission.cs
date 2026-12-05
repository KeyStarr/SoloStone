using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Text.Json;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Decisions;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    private static void RegisterCardLabClientLibraries()
    {
        string managed = Environment.GetEnvironmentVariable("CARD_LAB_MANAGED");
        if (string.IsNullOrEmpty(managed)) return;
        AssemblyLoadContext.Default.Resolving += (context, name) => {
            if (name.Name.StartsWith("System") || name.Name.StartsWith("Microsoft") || name.Name == "mscorlib") return null;
            string file = Path.Combine(managed, name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };
    }

    private static void CardLabAdmission(string selection, string output)
    {
        NativeMatch.ClockFreeBot = true;
        NativeAdmissionControls();
        var rows = new List<object>();
        foreach (string id in File.ReadAllLines(selection))
        {
            admissionResults.Clear();
            string error = null;
            try
            {
                HeistChapterAdmission(id);
                if (id == "ULDA_801") MurlocPlagueAdmission(id);
                if (id == "ULDA_801t") SurpriseDrawAdmission(id);
                TombsChapterAdmission(id);

                if (admissionResults.Count == 0)
                    foreach (int seat in new[] { 1, 2 }) CardLabPlay(id, seat);
            }
            catch (Exception ex) { error = ex.GetBaseException().Message; }
            var fixtures = admissionResults.Select(r => new {
                family = r.Family, seat = r.Seat, faults = r.Faults.Select(f => f.ToString()).ToArray()
            }).ToArray();
            bool both = fixtures.Select(f => f.seat).Distinct().Order().SequenceEqual(new[] { 1, 2 });
            string status = error != null || fixtures.Any(f => f.faults.Length > 0) ? "fail" : both ? "pass" : "missing";
            rows.Add(new { id, status, fixtures, error });
        }
        File.WriteAllText(output, JsonSerializer.Serialize(rows));
    }

    private static void MurlocPlagueAdmission(string id)
    {
        foreach (int seat in new[] { 1, 2 })
        {
            var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 20).ToList();
            var game = new SabberStoneCore.Model.Game(new GameConfig { Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
                Player1Deck = deck.ToList(), Player2Deck = deck.ToList(), Shuffle = false, StartPlayer = seat,
                RandomSeed = 1337, SkipMulligan = false, History = true });
            SabberStoneCore.Adventure.AdventureScenario.Apply(game, new SabberStoneCore.Adventure.MatchSetup { Chapter = 1, PlotTwistCardId = id });
            game.StartGame();
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            FlushFieldHistory(match);
            foreach (var player in new[] { game.Player1, game.Player2 })
            {
                Check(!game.IdEntityDic.Values.Any(p => p.Card.Id == "ULDA_801t"), "no Surprises during mulligan");
                Check(game.Process(ChooseTask.Mulligan(player, new List<int>())), "exchange opening hand");
                FlushFieldHistory(match);
            }
            int cursor = capture.Packets.Count;
            game.MainBegin();
            FlushFieldHistory(match);
            var history = History(capture, cursor);
            foreach (var player in new[] { game.Player1, game.Player2 })
            {
                var surprise = game.IdEntityDic.Values.Single(p => p.Card.Id == "ULDA_801t" && p.Controller == player);
                Check(history.Any(e => e.HasPowerStart && e.PowerStart.Source == surprise[GameTag.CREATOR]),
                    "chapter spell is broadcast after both seats finish the mulligan");
            }
            AdmitFixture("chapter-mulligan", id, seat, capture.HistorySnapshots(), game);
        }
    }

    private static void SurpriseDrawAdmission(string id)
    {
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            var owner = match.Game.CurrentPlayer;
            var card = SabberStoneCore.Model.Entities.Entity.FromCard(owner, Cards.FromId(id), zone: owner.DeckZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            Generic.Draw(owner, card);
            FlushFieldHistory(match);
            var history = History(capture, cursor);
            var tinyfin = owner.BoardZone.Single(m => m[GameTag.CREATOR] == card.Id);
            Check(tinyfin.Card.Id == "LOEA10_3" && history.Any(e => SnapshotEntity(e) == tinyfin.Id && SnapshotName(e) == tinyfin.Card.Id),
                "first-round Surprise sends the visible Tinyfin to the board");
            Check(history.Any(e => e.HasPowerStart && e.PowerStart.Source == card.Id), "the drawn spell has its own trigger block");
            AdmitFixture("cast-when-drawn", id, owner.PlayerId, capture.HistorySnapshots(), match.Game);
        }
    }

    private static void CardLabPlay(string id, int seat)
    {
        var card = Cards.FromId(id);
        if (card == null || !card.Implemented || card.Type is not
            (CardType.MINION or CardType.SPELL or CardType.WEAPON or CardType.HERO or CardType.LOCATION)) return;
        var hero = card.Class is >= CardClass.DEATHKNIGHT and <= CardClass.WARRIOR || card.Class == CardClass.DEMONHUNTER
            ? card.Class : CardClass.MAGE;
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new SabberStoneCore.Model.Game(new GameConfig { Player1HeroClass = hero, Player2HeroClass = hero, Player1Deck = deck,
            Player2Deck = deck, StartPlayer = seat, RandomSeed = 1337, SkipMulligan = true, Shuffle = false,
            History = true, EnableCorpses = true, FormatType = FormatType.FT_WILD });
        game.StartGame();
        var owner = game.CurrentPlayer;
        ClearHand(owner);
        owner.BaseMana = 10;
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        FlushFieldHistory(match);
        foreach (var player in new[] { owner, owner.Opponent }) LeaveBoardSummon(match, player, "CS2_182");
        var source = Generic.DrawCard(owner, card);
        FlushFieldHistory(match);
        var option = owner.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == source);
        if (option == null) return;
        int before = capture.WirePackets.Count;
        Check(game.Process(option), "rejected play " + id);
        FlushFieldHistory(match);
        Check(capture.HistorySnapshots(before).Any(), "no outgoing play history " + id);
        for (int n = 0; owner.Choice != null || owner.Opponent.Choice != null; n++)
        {
            Check(n < 20, "unsettled choices " + id);
            var d = game.GetPendingDecisions().First(x => x.Kind != DecisionKind.Options);
            var picks = d.Options.Take(d.MinSelections).Select(o => o.OptionId).ToArray();
            Check(game.TryAnswer(new DecisionAnswer(d.Id, d.ControllerId, picks), out string reason), reason);
            FlushFieldHistory(match);
        }
        AdmitFixture("play", id, seat, capture.HistorySnapshots(), game);
    }
}
