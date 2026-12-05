using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Adventure;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineGame = SabberStoneCore.Model.Game;

internal static partial class Program
{
    private static void HeistChapterAdmission(string id)
    {
        if (id.StartsWith("DALA_BOSS_75", StringComparison.Ordinal))
        {
            foreach (int first in new[] { 1, 2 }) BolanAdmission(id, first);
            return;
        }
        if (id == "DALA_BOSS_98h" || id == "DALA_BOSS_99h")
        {
            HeistTavernAdmission(id);
            return;
        }
        string twist = id switch {
            "DALA_829" or "DALA_829t" => "DALA_829",
            "DALA_832" or "DALA_832t" or "DALA_BOSS_48t" or "DALA_BOSS_48p" => "DALA_832",
            "DALA_833" or "DALA_833t" or "DALA_833t2" or "DALA_833t3" or "DALA_833t4" => "DALA_833",
            "DALA_831" or "DALA_831e" or "DALA_831e2" or "DALA_BOSS_30t" or "DALA_BOSS_30p" => "DALA_831",
            "DALA_830" or "DALA_BOSS_43p" or "DALA_BOSS_60p" or "DALA_BOSS_60px" or "DALA_504"
                or "DALA_BOSS_67p" or "DALA_BOSS_69p" or "DALA_BOSS_69px" => "DALA_830",
            _ => null
        };
        if (twist == null) return;
        if (id == "DALA_830")
        {
            HeistFinalistAdmission();
            return;
        }
        string power = id switch {
            "DALA_504" => "DALA_BOSS_60p",
            "DALA_BOSS_30t" => "DALA_BOSS_30p",
            "DALA_BOSS_48t" => "DALA_BOSS_48p",
            _ when id.StartsWith("DALA_BOSS_") => id,
            _ => null
        };
        foreach (int seat in new[] { 1, 2 })
        {
            var setup = new MatchSetup { PlotTwistCardId = twist };
            if (power == "DALA_BOSS_43p") setup.BossHeroPowerCardId = power;
            else if (seat == 1) setup.PlayerHeroPowerCardId = power;
            else setup.BossHeroPowerCardId = power;
            var (match, capture) = HeistAdmissionMatch(setup, seat, id);
            var actor = match.Game.CurrentPlayer;
            if (power != null) HeistBossPowerPackets(match, capture, actor, power);
            else if (twist == "DALA_829")
            {
                var cache = match.Game.Player2.BoardZone.Single();
                Check(cache.Card.Id == "DALA_829t" && HeistVisible(capture, cache.Id, cache.Card.Id), "bank creates a public enemy Cache");
                var before = new[] { match.Game.Player1, match.Game.Player2 }.Select(p => p.HandZone.Count(c => c.Card.Id == "GAME_005")).ToArray();
                HeistPlaySpell(match, actor, "CS2_029", cache);
                Check(new[] { match.Game.Player1, match.Game.Player2 }.Select((p, i) => p.HandZone.Count(c => c.Card.Id == "GAME_005") == before[i] + 2).All(v => v)
                    && History(capture, 0).Any(h => h.HasPowerStart && h.PowerStart.Source == cache.Id), "Cache Deathrattle sends two Coins to each hand");
            }
            else if (twist == "DALA_832")
            {
                var prison = match.Game.IdEntityDic.Values.OfType<Minion>().Single(m => m.Controller == actor &&
                    m[GameTag.ALTERNATE_MOUSE_OVER_CARD] > 0 && m[GameTag.CREATOR] != 0);
                string prisoner = Cards.FromAssetId(prison[GameTag.ALTERNATE_MOUSE_OVER_CARD]).Id;
                Check(HeistVisible(capture, prison.Id, "DALA_832t"), "prison is a public encounter summon");
                for (int turns = 0; prison.Card.Id == "DALA_832t" && turns < 32; turns++)
                    Check(match.Game.Process(EndTurnTask.Any(match.Game.CurrentPlayer)), "advance the prison timer");
                FlushFieldHistory(match);
                Check(prison.Card.Id == prisoner && History(capture, 0).Any(e => e.HasChangeEntity &&
                    e.ChangeEntity.Entity == prison.Id && e.ChangeEntity.Name == prisoner), "the same prison actor reveals the freed minion");
            }
            else if (twist == "DALA_833")
            {
                var carts = match.Game.Player1.BoardZone.Concat(match.Game.Player2.BoardZone).ToArray();
                Check(carts.Length == 6 && carts.Count(m => m.Controller == actor) == 3 &&
                    carts.All(m => m[GameTag.UNTOUCHABLE] != 0 && HeistVisible(capture, m.Id, m.Card.Id)), "both sides have three public dormant carts");
                for (int i = 0; i < 4; i++) LeaveBoardSummon(match, actor, "CS2_182");
                Check(actor.BoardZone.IsFull && actor.BoardZone.Count(m => m.Card.Id == "CS2_182") == 4, "the fourth minion fills the side");
            }
            else
            {
                var egg = (Minion)Generic.DrawCard(actor, Cards.FromId("FP1_007"));
                Check(egg.AttackDamage == 2 && egg.Health == 0 && egg.Zone == actor.HandZone, "Stench swaps the egg in hand");
                Check(match.Game.Process(PlayCardTask.Any(actor, egg)), "play the 2/0 egg");
                FlushFieldHistory(match);
                var hatchling = actor.BoardZone.Single(m => m.Card.Id == "FP1_007t");
                Check(egg.Zone == actor.GraveyardZone && HeistVisible(capture, hatchling.Id, hatchling.Card.Id), "one visible Nerubian hatches");
            }
            FlushFieldHistory(match);
            AdmitFixture("dalaran-chapter", id, seat, capture.HistorySnapshots(), match.Game);
        }
    }

    private static (NativeMatch, Capture) HeistAdmissionMatch(MatchSetup setup, int first, string id, int initialSeed = 1337)
    {
        var fallback = Enumerable.Repeat("CS2_182", 30).ToArray();
        for (int seed = initialSeed; seed < initialSeed + 32; seed++)
        {
            var game = new EngineGame(new GameConfig { Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
                Player1HeroCard = setup.PlayerHeroCardId == null ? null : Cards.FromId(setup.PlayerHeroCardId),
                Player2HeroCard = setup.BossHeroCardId == null ? null : Cards.FromId(setup.BossHeroCardId),
                Player1Deck = (setup.PlayerDeck ?? fallback).Select(Cards.FromId).ToList(),
                Player2Deck = (setup.BossDeck ?? fallback).Select(Cards.FromId).ToList(),
                RandomSeed = seed, StartPlayer = first, History = true, Shuffle = false, SkipMulligan = true });
            AdventureScenario.Apply(game, setup);
            if (id.StartsWith("DALA_833t") && !game.Player1.BoardZone.Concat(game.Player2.BoardZone).Any(m => m.Card.Id == id)) continue;
            var capture = new Capture();
            var match = new NativeMatch(capture.Send) { Adventure = setup };
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            FlushFieldHistory(match);
            game.StartGame();
            if (!setup.IsTavern) game.CurrentPlayer.BaseMana = 10;
            FlushFieldHistory(match);
            return (match, capture);
        }
        throw new InvalidOperationException("No chapter opening summoned " + id);
    }

    private static void BolanAdmission(string id, int first)
    {
        var setup = new MatchSetup { Chapter = 5, ScenarioId = 3332, PlotTwistCardId = "DALA_830",
            BossHeroCardId = "DALA_BOSS_75h", BossHeroPowerCardId = "DALA_BOSS_75p", BossDeck = Array.Empty<string>() };
        for (int seed = 1; seed <= 64; seed++)
        {
            var (match, capture) = HeistAdmissionMatch(setup, first, id, seed);
            var boss = match.Game.Player2;
            Check(boss.Hero.IsImmune && HeistVisible(capture, boss.Hero.Id, boss.Hero.Card.Id), "Bolan's native hero appears");
            if (first == 1) Check(match.Game.Process(EndTurnTask.Any(match.Game.Player1)), "Bolan's turn starts");
            boss.BaseMana = 10;
            FlushFieldHistory(match);
            Check(match.Game.Process(HeroPowerTask.Any(boss)), "Bolan offers a quest");
            FlushFieldHistory(match);
            var quest = boss.Hero.AppliedEnchantments.Single(e => e.Card.Id.StartsWith("DALA_BOSS_75e"));
            if (id.StartsWith("DALA_BOSS_75e") && quest.Card.Id != id) continue;
            Check(HeistVisible(capture, quest.Id, quest.Card.Id) && quest[GameTag.TAG_SCRIPT_DATA_NUM_2] > 0
                && History(capture, 0).Any(h => h.HasPowerStart && h.PowerStart.Source == boss.Hero.HeroPower.Id),
                "hero power and its attached quest reach the client");
            if (quest.Card.Id == "DALA_BOSS_75e5")
            {
                Check(boss.BoardZone.Any(m => m.Card.Id == "NEW1_040t" && HeistVisible(capture, m.Id, m.Card.Id)),
                    "the gnoll appears when the Hogger quest is assigned");
                Check(match.Game.Process(EndTurnTask.Any(boss)) && match.Game.Process(EndTurnTask.Any(boss.Opponent)),
                    "the next Bolan turn starts");
                FlushFieldHistory(match);
            }
            var summons = boss.BoardZone.Concat(match.Game.Player1.BoardZone).Where(m => m.AppliedEnchantments?.Any(e => e.Card == quest.Card) == true).ToArray();
            Check(summons.Length > 0 && summons.All(m => HeistVisible(capture, m.Id, m.Card.Id)), "quest targets appear on their boards");
            AdmitFixture("dalaran-bolan-quest", id, first, capture.HistorySnapshots(), match.Game);
            return;
        }
        throw new InvalidOperationException("No Heroic Bolan encounter granted " + id);
    }

    private static bool HeistVisible(Capture capture, int entity, string card) =>
        History(capture, 0).Any(e => SnapshotEntity(e) == entity && SnapshotName(e) == card);

    private static void HeistPlaySpell(NativeMatch match, Controller actor, string cardId, ICharacter target)
    {
        var spell = Generic.DrawCard(actor, Cards.FromId(cardId));
        Check(match.Game.Process(PlayCardTask.Any(actor, spell, target)), "cast " + cardId);
        FlushFieldHistory(match);
    }

    private static void HeistBossPowerPackets(NativeMatch match, Capture capture, Controller actor, string power)
    {
        if (power == "DALA_BOSS_43p")
        {
            var human = match.Game.Player1;
            if (match.Game.CurrentPlayer != human) Check(match.Game.Process(EndTurnTask.Any(actor)), "complete Norroa's first turn");
            match.PlayerTurnTimerEnabled = true;
            match.NativeHumanInputReady = () => true;
            match.TickTurnTimer(0);
            match.TickTurnTimer(5000);
            Check(human.Opponent.TimeOut == 75 && human.TimeOut == 30 &&
                capture.Last<PegasusGame.TurnTimer>(9).Seconds == 20 &&
                History(capture, 0).Any(e => e.HasTagChange && e.TagChange.Entity == human.Id &&
                    e.TagChange.Tag == (int)GameTag.TIMEOUT && e.TagChange.Value == 30), "Norroa publishes the other seat's shortened timer");
            return;
        }
        var hp = actor.Hero.HeroPower;
        if (power == "DALA_BOSS_48p")
        {
            var chow = LeaveBoardSummon(match, actor.Opponent, "FP1_001");
            actor.Hero.Damage = 10;
            Check(match.Game.Process(HeroPowerTask.Any(actor, chow)), "banish an enemy Zombie Chow");
            FlushFieldHistory(match);
            Check(chow[GameTag.ZONE] == (int)SabberStoneCore.Enums.Zone.REMOVEDFROMGAME && actor.Hero.Damage == 10,
                "banishing a minion leaves its Deathrattle unspent");
            HeistPlaySpell(match, actor, "DALA_BOSS_48t", null);
            var returned = actor.Opponent.BoardZone.Single(m => m.Card.Id == "FP1_001");
            Check(returned.Id != chow.Id && HeistVisible(capture, returned.Id, returned.Card.Id), "Void Shift summons a fresh actor on the original side");
            return;
        }
        Check(match.Game.Process(HeroPowerTask.Any(actor)), "activate " + power);
        FlushFieldHistory(match);
        Check(History(capture, 0).Any(e => e.HasPowerStart && e.PowerStart.Source == hp.Id), "hero power is the packet source");
        if (power == "DALA_BOSS_30p")
        {
            var rat = actor.BoardZone.Single(m => m.Card.Id == "DALA_BOSS_30t");
            Check(HeistVisible(capture, rat.Id, rat.Card.Id) && rat.Health == 10, "rat inherits swapped body");
            rat.Damage = 3;
            actor.Hero.Damage = actor.Hero.BaseHealth - 1;
            HeistPlaySpell(match, actor, "CS2_008", actor.Hero);
            Check(actor.Hero.Health == 7 && !actor.BoardZone.Contains(rat), "rat leaves play when it succeeds the hero");
        }
        else if (power == "DALA_BOSS_67p")
        {
            Check(actor.HandZone.Any(p => p[GameTag.CREATOR] == hp.Id && p.Card.Type == CardType.SPELL), "Vargoth generates an Arcane spell");
        }
        else
        {
            if (power.StartsWith("DALA_BOSS_60"))
            {
                var elemental = actor.BoardZone.Single(m => m.Card.Id == "DALA_504");
                Check(HeistVisible(capture, elemental.Id, elemental.Card.Id), "Khadgar's elemental appears on the wire");
            }
            else Check(actor.Hero[GameTag.SPELLPOWER] == 1, "Kalec gains Spell Damage");
            int health = actor.Opponent.Hero.Health;
            HeistPlaySpell(match, actor, "CS2_008", actor.Opponent.Hero);
            Check(actor.Opponent.Hero.Health == health - 2, "the hero power changes the next spell's damage");
        }
    }

    private sealed class HeistAdmissionStore : IRunStore, IAdventureClientData
    {
        private string state;
        private readonly string starter;
        public HeistAdmissionStore(string starter = "CS2_182", int seed = 1337)
        {
            this.starter = starter;
            state = "{\"Version\":1,\"Seed\":" + seed + ",\"Modes\":[]}";
        }
        public string Load() => state;
        public void Save(string value) => state = value;
        public IReadOnlyList<long> DeckCards(int deckId) => deckId == 1966
            ? Enumerable.Repeat((long)Cards.FromId(starter).AssetId, 10).ToArray() : null;
    }

    private static DungeonRunService HeistAdmissionRun(HeistAdmissionStore store, int scenario)
    {
        var run = new DungeonRunService(store, store, AppContext.BaseDirectory);
        foreach (var (key, value) in new[] { (238, scenario), (239, 4), (236, 807), (237, 1966), (246, 0) })
            run.ClientWrote(55, key, new long[] { value });
        return run;
    }

    private static void HeistTavernAdmission(string id)
    {
        // This seeded Mech deck qualifies for Bartendotron's 1-in-20 tavern visit.
        var store = id == "DALA_BOSS_98h" ? new HeistAdmissionStore("GVG_085", 2) : new HeistAdmissionStore("CS2_182", 0);
        var run = HeistAdmissionRun(store, 3005);
        for (int level = 1; level <= 3; level++)
        {
            Check(run.PrepareMatch(55, 3005) != null, "open Dalaran Bank encounter " + level);
            run.Settle(55, "boss-" + level, new MatchResult { Outcome = MatchOutcomeKind.Won });
        }
        var tavern = run.PrepareMatch(55, 3236).Setup;
        Check(tavern?.BossHeroCardId == id && tavern.IsTavern, "the run selects the requested tavern host");
        foreach (int seat in new[] { 1, 2 })
        {
            var (match, capture) = HeistAdmissionMatch(tavern, seat, id);
            var human = match.Game.Player1;
            var host = match.Game.Player2;
            Check(match.Game.CurrentPlayer == human && human.BaseMana == 2 && human.HandZone.Count == 5 &&
                human.HeroPowerDisabled && host.HeroPowerDisabled && HeistVisible(capture, host.Hero.Id, id), "host opens a friendly encounter");
            Check(host.BoardZone.Count == 4 && host.BoardZone.All(m => HeistVisible(capture, m.Id, m.Card.Id) &&
                (id != "DALA_BOSS_98h" || m.IsRace(Race.MECHANICAL))), "the host's four recruitment offers arrive as public actors");
            Check(match.Game.Process(EndTurnTask.Any(human)), "leave the tavern");
            FlushFieldHistory(match);
            Check(human.PlayState == PlayState.WON && match.Game[GameTag.MISSION_EVENT] == 102, "express departure and win without fighting the host");
            AdmitFixture("dalaran-tavern", id, seat, capture.HistorySnapshots(), match.Game);
        }
    }

    private static void HeistFinalistAdmission()
    {
        var run = HeistAdmissionRun(new HeistAdmissionStore(), 3191);
        var finalists = new[] { "DALA_BOSS_43h", "DALA_BOSS_67h", "DALA_BOSS_69h", "DALA_BOSS_60h" };
        var win = new MatchResult { Outcome = MatchOutcomeKind.Won };
        for (int stage = 1; stage <= 12; stage++)
        {
            var encounter = run.PrepareMatch(55, 3191).Setup;
            if (stage >= 9)
            {
                Check(encounter.PlotTwistCardId == "DALA_830" && encounter.BossHeroCardId == finalists[stage - 9],
                    "finale encounter " + stage + " from the run service");
                foreach (int seat in new[] { 1, 2 })
                {
                    var (match, capture) = HeistAdmissionMatch(encounter, seat, "DALA_830");
                    var boss = match.Game.Player2.Hero;
                    Check(boss.Health == encounter.BossHealth && HeistVisible(capture, boss.Id, encounter.BossHeroCardId), "the finalist appears in encounter " + stage);
                    AdmitFixture("dalaran-finalist-" + stage, "DALA_830", seat, capture.HistorySnapshots(), match.Game);
                }
            }
            run.Settle(55, "encounter-" + stage, win);
            if (stage == 3 || stage == 5)
            {
                Check(run.PrepareMatch(55, 3236).Setup.IsTavern, "visit Bob between encounters");
                run.Settle(55, "tavern-" + stage, win);
            }
        }
    }
}
