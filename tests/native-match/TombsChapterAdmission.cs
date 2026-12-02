using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Adventure;
using SabberStoneCore.CardSets.Completion;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineGame = SabberStoneCore.Model.Game;

internal static partial class Program
{
    private static void TombsChapterAdmission(string id)
    {
        if (AdmitPlagueLordPhase(id)) return;
        if (id == "ULDA_BOSS_99h")
        {
            BazaarBobWire(id, 3438);
            BazaarBobWire(id, 3439);
            return;
        }
        string twist = id switch {
            "ULDA_802" or "ULDA_802e" => "ULDA_802",
            "ULDA_803" or "ULDA_803e" or "ULDA_803e2" => "ULDA_803",
            "ULDA_804" or "ULDA_804t" => "ULDA_804",
            _ => null };
        if (twist != null)
        {
            foreach (int seat in new[] { 1, 2 }) TombsTwistWire(id, twist, seat);
            return;
        }
        if (id is "ULDA_Explorers" or "ULDA_BOSS_67d" or "ULDA_BOSS_67h")
        {
            TombsRelayWire(id, 3432);
            TombsRelayWire(id, 3437);
            return;
        }
        if (id is "ULDA_BOSS_67p1" or "ULDA_031" or "ULDA_032" or "ULDA_BOSS_67p2" or "ULDA_BOSS_67p2e"
            or "ULDA_BOSS_67p3" or "ULDA_BOSS_67t" or "ULDA_033" or "ULD_168e2" or "ULD_168e3")
            foreach (int seat in new[] { 1, 2 }) TombsSanctumWire(id, seat);
    }

    private static bool TombsWireTag(List<PowerHistoryData> history, int entity, GameTag tag, int value) =>
        history.Any(e => e.HasTagChange && e.TagChange.Entity == entity && e.TagChange.Tag == (int)tag && e.TagChange.Value == value
            || SnapshotEntity(e) == entity && SnapshotTag(e, tag) == value);

    private static void BazaarBobWire(string id, int scenario)
    {
        var setup = new MatchSetup { ScenarioId = scenario, IsTavern = true, Chapter = 2, BossesDefeated = 3,
            PlayerHeroCardId = "ULDA_Finley", PlayerHeroPowerCardId = "ULDA_Finley_HP1", PlayerStartHealth = 30,
            PlayerDeck = Enumerable.Repeat("CS2_182", 10).ToArray(), BossHeroCardId = id, BossHealth = 40, BossDeck = Array.Empty<string>() };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "paladin", "mage", 1337) { Adventure = setup, Encounter = AdventureEncounter.For(setup, "Bazaar Bob") };
        match.Start();
        var game = match.Game;
        var host = game.Player2;
        var player = game.Player1;
        var opening = History(capture, 0);
        Check(host.Hero.Card.Id == id && host.HeroPowerDisabled && host.BoardZone.Count == 4 && host.BoardZone.All(m =>
            opening.Any(e => SnapshotEntity(e) == m.Id && SnapshotName(e) == m.Card.Id)), "Bob's seat offers four visible guests at the bazaar");
        AdmitFixture("tombs-bazaar-host", id, 2, capture.HistorySnapshots(), game);
        Check(player.HeroPowerDisabled && player.BoardZone.Count == 4 && player.HandZone.Count == 5 && player.BaseMana == 2,
            "Finley starts with two gold and five tavern spells");
        int cursor = capture.Packets.Count;
        SendEndTurn(match, capture);
        Check(game.State == State.COMPLETE && player.PlayState == PlayState.WON && TombsWireTag(History(capture, cursor), player.Id,
            GameTag.PLAYSTATE, (int)PlayState.WON), "leaving through the client's end-turn option records the explorer's win");
        AdmitFixture("tombs-bazaar-visitor", id, 1, capture.HistorySnapshots(), game);
    }

    private static void TombsTwistWire(string id, string twist, int seat)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 20).ToList();
        var game = new EngineGame(new GameConfig { Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.MAGE,
            Player1Deck = deck, Player2Deck = deck.ToList(), Shuffle = false, SkipMulligan = true, StartPlayer = seat, History = true, RandomSeed = 1337 });
        AdventureScenario.Apply(game, new MatchSetup { PlotTwistCardId = twist, Chapter = twist == "ULDA_802" ? 2 : twist == "ULDA_804" ? 3 : 4 });
        game.StartGame();
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        FlushFieldHistory(match);
        var owner = game.CurrentPlayer;
        if (twist == "ULDA_802")
        {
            LeaveBoardSummon(match, owner, "CS2_182");
            var last = LeaveBoardSummon(match, owner, "CS2_231");
            int health = owner.Opponent.Hero.Health, cursor = capture.Packets.Count;
            Check(game.Process(EndTurnTask.Any(owner)), "the attacking seat ends its turn");
            FlushFieldHistory(match);
            var rows = History(capture, cursor);
            Check(owner.Opponent.Hero.Health == health - last.AttackDamage &&
                rows.Any(e => e.HasPowerStart && e.PowerStart.Source == last.Id) &&
                TombsWireTag(rows, owner.Opponent.Hero.Id, GameTag.DAMAGE, owner.Opponent.Hero.Damage), "rightmost minion's attack and damage reach the wire");
        }
        else if (twist == "ULDA_803")
        {
            var target = LeaveBoardSummon(match, owner, "CS2_182");
            int cursor = capture.Packets.Count;
            Generic.DamageCharFunc(owner.Opponent.Hero, target, 1, false);
            game.DeathProcessingAndAuraUpdate();
            FlushFieldHistory(match);
            Check(target.AttackDamage == 5 && TombsWireTag(History(capture, cursor), target.Id, GameTag.ATK, 5), "damage on this seat sends the wrath attack bonus");
        }
        else
        {
            var tomb = owner.BoardZone.Single(m => m.Card.Id == "ULDA_804t");
            var enemyTomb = owner.Opponent.BoardZone.Single(m => m.Card.Id == "ULDA_804t");
            int before = tomb[GameTag.TAG_SCRIPT_DATA_NUM_1], enemyBefore = enemyTomb[GameTag.TAG_SCRIPT_DATA_NUM_1];
            var promised = Cards.FromAssetId(tomb[GameTag.ALTERNATE_MOUSE_OVER_CARD]);
            Check(before == promised.Cost && promised[GameTag.DEATHRATTLE] != 0, "a Deathrattle card appears on the tomb");
            int cursor = capture.Packets.Count;
            for (int i = 0; i < before; i++)
            {
                var sacrifice = LeaveBoardSummon(match, owner, "CS2_231");
                Generic.DamageCharFunc(owner.Opponent.Hero, sacrifice, 1, false);
                game.DeathProcessingAndAuraUpdate();
                FlushFieldHistory(match);
            }
            var raised = owner.BoardZone.Single(m => m.Card == promised);
            Check(enemyBefore == enemyTomb[GameTag.TAG_SCRIPT_DATA_NUM_1] &&
                History(capture, cursor).Any(e => SnapshotEntity(e) == raised.Id && SnapshotName(e) == promised.Id),
                "the player's tomb publicly releases the promised minion after friendly deaths");
        }
        AdmitFixture("tombs-chapter", id, owner.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void TombsSanctumWire(string id, int seat)
    {
        var (match, capture) = AnimationMatch(botTurn: seat == 2);
        var game = match.Game;
        var owner = game.CurrentPlayer;
        int cursor = capture.Packets.Count;
        void UsePower(string power, Minion target)
        {
            HeistRules.ReplaceHeroPower(owner, owner.Hero, Cards.FromId(power));
            FlushFieldHistory(match);
            var option = owner.Options().OfType<HeroPowerTask>().Single(o => o.Target == target);
            Check(game.Process(option), "use the selected Sanctum hero power");
            FlushFieldHistory(match);
        }
        void Play(string cardId)
        {
            var card = Generic.DrawCard(owner, Cards.FromId(cardId));
            FlushFieldHistory(match);
            Check(game.Process(owner.Options().OfType<PlayCardTask>().First(o => o.Source == card)), "play " + cardId);
            FlushFieldHistory(match);
        }
        if (id is "ULDA_BOSS_67p1" or "ULDA_031" or "ULDA_032")
        {
            UsePower("ULDA_BOSS_67p1", LeaveBoardSummon(match, owner, "ULDA_031"));
            var ignited = owner.BoardZone.Single(m => m.Card.Id == "ULDA_032");
            var other = LeaveBoardSummon(match, owner.Opponent, "CS2_182");
            Generic.DamageCharFunc(owner.Hero, ignited, 6, false);
            game.DeathProcessingAndAuraUpdate();
            FlushFieldHistory(match);
            var golem = owner.BoardZone.Single(m => m.Card.Id == "ULDA_031");
            Check(other.Damage == 3 && History(capture, cursor).Any(e => SnapshotEntity(e) == golem.Id && SnapshotName(e) == golem.Card.Id),
                "the ignited golem deals three damage and summons a visible replacement");
        }
        else if (id is "ULDA_BOSS_67p2" or "ULDA_BOSS_67p2e")
        {
            UsePower("ULDA_BOSS_67p2", LeaveBoardSummon(match, owner.Opponent, "CS2_182"));
            int health = owner.Hero.Health;
            Check(game.Process(EndTurnTask.Any(owner)), "end the caster's turn");
            Check(owner.Hero.Health == health && game.Process(EndTurnTask.Any(owner.Opponent)), "the opponent has time to remove the curse");
            FlushFieldHistory(match);
            Check(owner.Hero.Health == health - 5 &&
                TombsWireTag(History(capture, cursor), owner.Hero.Id, GameTag.DAMAGE, owner.Hero.Damage), "the delayed curse hits and projects");
        }
        else if (id == "ULDA_BOSS_67p3")
        {
            HeistRules.ReplaceHeroPower(owner, owner.Hero, Cards.FromId(id));
            int health = owner.Hero.Health;
            Play("CS2_182");
            Check(owner.Hero.Health == health - 4 && TombsWireTag(History(capture, cursor), owner.Hero.Id, GameTag.DAMAGE, owner.Hero.Damage),
                "Soul Pyre sends the cost as damage to the acting seat");
        }
        else if (id == "ULDA_BOSS_67t")
        {
            Play(id);
            foreach (var god in new[] { "OG_042", "OG_133", "OG_134", "OG_280" })
            {
                var risen = owner.BoardZone.Single(m => m.Card.Id == god);
                Check(History(capture, cursor).Any(e => SnapshotEntity(e) == risen.Id && SnapshotName(e) == god), "visible Old God " + god);
            }
        }
        else
        {
            var lackey = LeaveBoardSummon(match, owner, "DAL_614");
            Play("ULDA_033");
            Check(lackey.Health == 4 && lackey.AttackDamage == 4 && TombsWireTag(History(capture, cursor), lackey.Id, GameTag.ATK, 4),
                "Rakanishu projects the empowered friendly Lackey");
        }
        AdmitFixture("tombs-sanctum", id, owner.PlayerId, capture.HistorySnapshots(), game);
    }

    private static void TombsRelayWire(string id, int scenario)
    {
        var commons = Enumerable.Repeat("CS2_182", 16).ToArray();
        var setup = new MatchSetup { ScenarioId = scenario, Chapter = 5, PlayerHeroCardId = "ULDA_Explorers", PlayerHeroPowerCardId = "ULDA_Reno_HP1",
            PlayerDeck = Array.Empty<string>(), PlayerStartHealth = 200, BossHeroCardId = "ULDA_BOSS_67h", BossHeroPowerCardId = "ULDA_BOSS_67p1",
            BossDeck = commons, BossHealth = 300,
            TombsFinaleParty = new[] { "ULDA_Reno", "ULDA_Elise", "ULDA_Brann", "ULDA_Finley" }.Select(hero => new TombsFinaleExplorer {
                Hero = hero, Powers = new[] { hero + "_HP1", hero + "_HP2" }, Deck = commons }).ToArray() };
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "mage", "mage", 1337) { Adventure = setup, Encounter = AdventureEncounter.For(setup, "Tekahn") };
        match.Start();
        void Pick(string cardId, int offerCount)
        {
            var shown = capture.Last<EntityChoices>(17);
            Check(shown.PlayerId == 1 && shown.Entities.Count == offerCount, "the client receives a selection of " + offerCount);
            var picked = shown.Entities.Single(entity => match.Game.IdEntityDic[entity].Card.Id == cardId);
            int cursor = capture.Packets.Count;
            match.SendChoices(shown.Id, new List<int> { picked });
            Check(capture.Packets.Skip(cursor).Any(e => e.Id == 13 && ((EntitiesChosen)e.Message).ChooseEntities.Entities.Contains(picked)),
                "the native client receives its selection acknowledgement for " + cardId);
        }
        Pick("ULDA_Reno", 4);
        Pick("ULDA_Reno_HP2", 2);
        var game = match.Game;
        Check(game.Player2.Hero.HeroPower.Cost == (scenario == 3437 ? 0 : 2), "Tekahn's initial Hero Power has the scenario's cost");
        Check(game.Player1.Hero.Card.Id == "ULDA_Reno" && game.Player1.Hero.HeroPower.Card.Id == "ULDA_Reno_HP2" && game.Player1.Hero.Health == 50 && game.Player1.HandZone.Count == 4,
            "the explorer's seat receives its chosen hero, power, health and opening cards");
        AdmitFixture("tombs-relay-player-choice", id, 1, capture.HistorySnapshots(), game);
        int bossCursor = capture.Packets.Count;
        Check(game.Process(EndTurnTask.Any(game.Player1)), "the boss's seat gets the turn");
        Generic.DamageCharFunc(game.Player2.Hero, game.Player1.Hero, 60, false);
        game.DeathProcessingAndAuraUpdate();
        FlushFieldHistory(match);
        Check(game.Player2.Hero.Card.Id == "ULDA_BOSS_67h" && game.Player1.Hero.IsImmune &&
            TombsWireTag(History(capture, bossCursor), game.Player1.Hero.Id, GameTag.IMMUNE, 1), "a lethal hit from Tekahn's seat announces the relay");
        int kept = game.Player1.HandZone.Count;
        Check(game.Process(EndTurnTask.Any(game.Player2)), "Tekahn ends his turn");
        FlushFieldHistory(match);
        typeof(NativeMatch).GetMethod("DriveUntilHumanInput", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
        Pick("ULDA_Elise", 3);
        Pick("ULDA_Elise_HP1", 2);
        Check(game.Player1.Hero.Card.Id == "ULDA_Elise" && game.Player1.Hero.Health == 50 && game.Player1.HandZone.Count == kept + 1,
            "the player's chosen successor takes over with the retained hand and draws from her own deck");
        AdmitFixture("tombs-relay-boss-lethal", id, 2, capture.HistorySnapshots(), game);
    }
}
