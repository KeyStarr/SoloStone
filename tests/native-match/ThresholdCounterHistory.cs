using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;

internal static partial class Program
{
    private static void ThresholdCounterHistory()
    {
        // VAC_945 Party Planner Vona projects TAG_SCRIPT_DATA_NUM_1 progress (0 -> 3) onto the wire.
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.WARLOCK);
            var game = match.Game;
            var player = game.Player1;
            var vona = Generic.DrawCard(player, Cards.FromId("VAC_945"));
            var imp = Generic.DrawCard(player, Cards.FromId("EX1_319"));
            FlushFieldHistory(match);
            var beforeTags = ReplayNativeEntityTags(NativeHistory(capture), vona.Id);
            int before = beforeTags.GetValueOrDefault((int)GameTag.TAG_SCRIPT_DATA_NUM_1);
            Check(before == 0, "VAC_945 starts on the wire with TAG_SCRIPT_DATA_NUM_1=0, got " + before);
            int playStart = capture.Packets.Count;
            ChoiceRetirementPlayNoChoice(match, capture, imp, 1);
            var afterTags = ReplayNativeEntityTags(NativeHistory(capture), vona.Id);
            int got = afterTags.GetValueOrDefault((int)GameTag.TAG_SCRIPT_DATA_NUM_1);
            Check(got == 3, "VAC_945 updates TAG_SCRIPT_DATA_NUM_1 to 3 after Flame Imp, got " + got);
            var playHistory = DeckDiscoverWireHistory(capture, playStart);
            Check(playHistory.Any(e => e.HasTagChange && e.TagChange.Entity == vona.Id
                && e.TagChange.Tag == (int)GameTag.TAG_SCRIPT_DATA_NUM_1 && e.TagChange.Value == 3),
                "VAC_945 emits TAG_SCRIPT_DATA_NUM_1=3 tag change on the wire");
            capture.SerializeAll();
            Console.WriteLine("CHECK threshold history: VAC_945 projects 0 -> 3");
        }

        // Player threshold cards (1115) project controller tags (412/958/1025/1780/1828) on HumanSeat.Id
        // and mirror progress into TAG_SCRIPT_DATA_NUM_1 on each card.
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.WARRIOR);
            var game = match.Game;
            var player = game.Player1;
            var cards = new[] { "AV_145", "BAR_547", "TRL_316", "DAL_799", "TRL_545", "DMF_004" }
                .ToDictionary(id => id, id => Generic.DrawCard(player, Cards.FromId(id)));
            FlushFieldHistory(match);
            // Use Armor Up! hero power so HistoryFacts records real armor gain.
            typeof(NativeMatch).GetMethod("SendHumanOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
            var hpOpts = capture.Last<AllOptions>(14);
            int hpIdx = hpOpts.Options.FindIndex(o => o.MainOption?.Id == match.WireReturnId(player.Hero.HeroPower.Id));
            Check(hpIdx >= 0, "Warrior Armor Up! hero power option");
            match.SendOption(hpOpts.Id, hpIdx, 0, -1, 0);
            player.NumHeroPowerDamageThisGame = 4;
            // Real healing including overheal: hero (2 armor) takes 5 damage (3 HP lost), then heals for 5 (Flash Heal); only 3 restored counts.
            player.Hero.TakeDamage(player.Hero, 5);
            var flashHeal = Generic.DrawCard(player, Cards.FromId("AT_055"));
            typeof(NativeMatch).GetMethod("SendHumanOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
            var healOpts = capture.Last<AllOptions>(14);
            int healIdx = healOpts.Options.FindIndex(o => o.MainOption?.Id == match.WireReturnId(flashHeal.Id) && o.MainOption.PowerKeyword == 0);
            Check(healIdx >= 0, "AT_055 Flash Heal native play option");
            match.SendOption(healOpts.Id, healIdx, player.Hero.Id, -1, 0);
            var coin = Generic.DrawCard(player, Cards.FromId("GAME_005"));
            ChoiceRetirementPlayNoChoice(match, capture, coin, 0);
            FlushFieldHistory(match);
            var history = NativeHistory(capture).ToList();
            var playerTags = ReplayNativeEntityTags(history, player.Id);
            Check(playerTags.TryGetValue(1828, out int armor) && armor == 2,
                "HumanSeat projects tag 1828 (armor gained) = 2, got " + armor);
            Check(playerTags.TryGetValue(1025, out int hpDmg) && hpDmg == 4,
                "HumanSeat projects tag 1025 (hero power damage) = 4, got " + hpDmg);
            Check(playerTags.TryGetValue(958, out int healed) && healed == 3,
                "HumanSeat projects tag 958 (amount healed) = 3, got " + healed);
            Check(playerTags.TryGetValue(1780, out int spells) && spells >= 1,
                "HumanSeat projects tag 1780 (spells cast) >= 1, got " + spells);
            Check(playerTags.ContainsKey(412),
                "HumanSeat projects tag 412 (friendly deaths)");

            int CardNum1(string id) => ReplayNativeEntityTags(history, cards[id].Id).GetValueOrDefault((int)GameTag.TAG_SCRIPT_DATA_NUM_1);
            Check(CardNum1("AV_145") == 2, "AV_145 mirrors armor gained=2, got " + CardNum1("AV_145"));
            Check(CardNum1("BAR_547") == 4, "BAR_547 mirrors hp damage=4, got " + CardNum1("BAR_547"));
            Check(CardNum1("TRL_316") == 4, "TRL_316 mirrors hp damage=4, got " + CardNum1("TRL_316"));
            Check(CardNum1("DAL_799") == 3, "DAL_799 mirrors healed=3, got " + CardNum1("DAL_799"));
            Check(CardNum1("TRL_545") == 3, "TRL_545 mirrors healed=3, got " + CardNum1("TRL_545"));
            Check(CardNum1("DMF_004") == spells, "DMF_004 mirrors spells cast=" + spells + ", got " + CardNum1("DMF_004"));
            capture.SerializeAll();
            Console.WriteLine("CHECK threshold history: 1115 player threshold cards mirror tags 412/958/1025/1780/1828");
        }
    }

    private static void ChoiceRetirementPlayNoChoice(NativeMatch match, Capture capture, IPlayable source, int position)
    {
        typeof(NativeMatch).GetMethod("SendHumanOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
        var options = capture.Last<AllOptions>(14);
        int play = options.Options.FindIndex(o => o.MainOption?.Id == match.WireReturnId(source.Id) && o.MainOption.PowerKeyword == 0);
        Check(play >= 0, source.Card.Id + " native play option");
        match.SendOption(options.Id, play, 0, -1, position);
    }
}
