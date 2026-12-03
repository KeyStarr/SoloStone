using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    private static AllOptions PublishOptions(NativeMatch match, Capture capture)
    {
        FlushFieldHistory(match);
        typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
        return capture.Last<AllOptions>(14);
    }

    // A valid engine pick has to refer to a created, named client actor before packet 17.
    // Deck Discover can present a different actor from the entity the engine will move.
    private static void AdmitGeneralChoice(NativeMatch match, Capture capture, EntityChoices choice)
    {
        if (choice.ChoiceType != (int)ChoiceType.GENERAL) return;
        var engine = match.Game.Player1.Choice;
        var offered = engine.Choices.Select(id => match.ValidateRecoveryChoice(choice.Id, new[] { id }).Single()).ToArray();
        Check(choice.CountMin == 1 && choice.CountMax == 1 && offered.SequenceEqual(choice.Entities)
            && offered.Distinct().Count() == offered.Length, "choice membership, cardinality and proxy mapping");
        var rows = capture.HistorySnapshots().SelectMany(packet => packet.List).ToList();
        var created = rows.Where(r => r.HasFullEntity).Select(r => r.FullEntity.Entity).ToHashSet();
        var state = DeckDiscoverWireState(rows);
        foreach (int id in offered)
            Check(created.Contains(id) && state.TryGetValue(id, out var actor) && PinnedClientIds.Value.Contains(actor.Card)
                && actor.Zone != (int)EngineZone.INVALID && actor.Zone != (int)EngineZone.REMOVEDFROMGAME,
                $"choice {choice.Id} from {engine.SourceId}: unavailable offer {id}");
    }

    private static void AssembleAdmission()
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText("data/runs/loot-v1.json"));
        var boss = catalog.RootElement.GetProperty("bosses").EnumerateArray().Single(row => row.GetProperty("id").GetString() == "the-darkness");
        var encounter = new EncounterSpec {
            PlayerHero = "HERO_08", PlayerDeck = MageRunDeck.Split(',').Append("BE_257").ToArray(), FirstPlayer = 1,
            NpcHero = boss.GetProperty("hero").GetString(),
            NpcDeck = boss.GetProperty("deck").EnumerateArray().SelectMany(row =>
                Enumerable.Repeat(row.GetProperty("id").GetString(), row.GetProperty("count").GetInt32())).ToArray(),
            PlayerHand = boss.GetProperty("playerHand").EnumerateArray().Select(row => row.GetString()).ToArray(),
            MissionId = catalog.RootElement.GetProperty("client").GetProperty("scenario").GetInt32()
        };
        for (int donor = 0; donor < 2; donor++)
        {
            int halves = 1;
            for (int half = 0; half < halves; half++)
            {
                var capture = new Capture();
                var match = new NativeMatch(capture.Send, "mage", "mage", 1337) { Encounter = encounter };
                match.Start();
                match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
                var game = match.Game; var p = game.Player1;
                p.BaseMana = 10;
                var source = p.HandZone.SingleOrDefault(c => c.Card.Id == "BE_257") ?? Generic.Draw(p, p.DeckZone.Single(c => c.Card.Id == "BE_257"));
                game.SetRandomSeed(58); // Archmage Kalec, followed by Mother Duck and Curious Cumulus.
                FlushFieldHistory(match);
                var choice = ChoiceRetirementPlay(match, capture, source, 0);
                AdmitGeneralChoice(match, capture, choice);
                Check(choice.HideChosen && choice.Entities.Select(i => game.IdEntityDic[i].Card.Name)
                    .SequenceEqual(new[] { "Mother Duck", "Curious Cumulus" }), "Thaw donor previews");
                int selected = choice.Entities[donor], cursor = capture.Packets.Count;
                match.SendChoices(choice.Id, new List<int> { selected });
                var next = capture.Last<EntityChoices>(17);
                halves = next.Entities.Count;
                Check(next.Id != choice.Id && next.HideChosen && halves == donor + 1
                    && next.Entities.All(i => game.IdEntityDic[i].Card.Id == "CATA_458"), "Thaw composite previews");
                int ackIndex = capture.Packets.FindIndex(cursor, packet => packet.Message is EntitiesChosen ack && ack.ChooseEntities.Id == choice.Id);
                Check(ackIndex >= cursor && ackIndex < capture.Packets.IndexOf((17, next)) && !History(capture, cursor).Any(r => IsZone(r, selected, EngineZone.REMOVEDFROMGAME)),
                    "Thaw acknowledges donor and keeps its actor alive during concealment");
                AdmitGeneralChoice(match, capture, next);
                int preview = next.Entities[half];
                var definition = game.IdEntityDic[preview].Card;
                Check(capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).Any(row => SnapshotEntity(row) == preview
                    && SnapshotTag(row, AssembleRules.FirstHalf) == definition[AssembleRules.FirstHalf]
                    && SnapshotTag(row, AssembleRules.SecondHalf) == definition[AssembleRules.SecondHalf]),
                    "Kalec preview publishes the selected component identities");
                match.SendChoices(next.Id, new List<int> { next.Entities[half] });
                Check(p.Choice == null && !game.Resolution.HasSuspendedEffect && p.HandZone.Any(c => c.Card.Id == "CATA_458"
                    && c.Card[AssembleRules.FirstHalf] == definition[AssembleRules.FirstHalf]
                    && c.Card[AssembleRules.SecondHalf] == definition[AssembleRules.SecondHalf])
                    && capture.Last<AllOptions>(14).Id == match.HumanOptionsId, "Thaw completes and republishes options");
            }
        }
        for (int pick = 0; pick < 3; pick++)
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.DRUID);
            var p = match.Game.Player1;
            var scarab = Generic.DrawCard(p, Cards.FromId("LOE_029"));
            FlushFieldHistory(match);
            var choice = ChoiceRetirementPlay(match, capture, scarab, 1);
            AdmitGeneralChoice(match, capture, choice);
            Check(choice.Entities.Count == 3 && !choice.HideChosen, "Discover-to-hand keeps fly-to-hand actor");
            int id = choice.Entities[pick];
            match.SendChoices(choice.Id, new List<int> { id });
            Check(p.HandZone.Any(c => c.Id == id) && p.Choice == null && match.HumanOptionsId >= 0, "Discover click delivers card");
        }
    }

    private static void TransformedKun()
    {
        foreach (int branch in new[] { 0, 1 })
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.DRUID);
            var p = match.Game.Player1;
            var old = Generic.DrawCard(p, Cards.FromId("EX1_166"));
            FlushFieldHistory(match);
            var oldBranches = old.ChooseOnePlayables;
            int cursor = capture.Packets.Count;
            var firstKun = Generic.ChangeEntityBlock(p, old, Cards.FromId("CFM_308"), true);
            var firstKunBranches = firstKun.ChooseOnePlayables;
            var vanilla = Generic.ChangeEntityBlock(p, firstKun, Cards.FromId("CS2_182"), true);
            Check(vanilla.ChooseOnePlayables == null, "transform to a card without Choose One clears the branch array");
            var kun = Generic.ChangeEntityBlock(p, vanilla, Cards.FromId("CFM_308"), true);
            var activeIds = kun.ChooseOnePlayables.Select(c => c.Id).ToArray();
            var clone = match.Game.CloneExact(history: false);
            var clonedKun = clone.IdEntityDic[kun.Id];
            Check(clonedKun.ChooseOnePlayables.SequenceEqual(activeIds.Select(id => clone.IdEntityDic[id])),
                "clone binds only the active Kun branches");
            var silentKun = Generic.ChangeEntityBlock(clone.Player1, clonedKun, kun.Card, true);
            var rebuiltKun = EngineEntity.FromCard(clone.Player1, kun.Card, id: kun.Id);
            Check(rebuiltKun.ChooseOnePlayables.SequenceEqual(silentKun.ChooseOnePlayables),
                "explicit-ID factory uses the current branches even when created without history links");
            var options = PublishOptions(match, capture);
            int index = options.Options.FindIndex(o => o.MainOption?.Id == kun.Id);
            var offered = options.Options[index].SubOptions.Select(s => s.Id);
            var rows = History(capture, cursor);
            Check(oldBranches.Concat(firstKunBranches).All(actor => actor[GameTag.PARENT_CARD] == kun.Id
                    && rows.Any(r => r.HasTagChange && r.TagChange.Entity == actor.Id
                    && r.TagChange.Tag == (int)GameTag.PARENT_CARD && r.TagChange.Value == 0))
                && offered.SequenceEqual(activeIds)
                && kun.ChooseOnePlayables.All(c => c[GameTag.ENTITY_ID] == c.Id),
                "transformed Kun presents exactly its current branch actors");
            match.SendOption(options.Id, index, 0, branch, 1);
            Check(kun.Zone == p.BoardZone && (branch == 0 ? p.Hero.Armor == 10 : p.UsedMana == 0),
                "transformed Kun accepts the displayed branch");
        }
    }

    private static void ChoiceAdmission()
    {
        AssembleAdmission();
        int cards = 0, clicks = 0;
        TransformedKun();
        foreach (var card in Cards.All.Where(c => c.Implemented && c.ChooseOne && c.Type is CardType.MINION or CardType.SPELL)
            .OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            cards++;
            int branches = 1;
            for (int branch = 1; branch <= branches; branch++)
            {
                var capture = new Capture();
                var match = new NativeMatch(capture.Send, "mage", "mage", 1337) {
                    Encounter = new EncounterSpec { PlayerHero = "HERO_06", PlayerDeck = Enumerable.Repeat("CS2_182", 29).Append(card.Id).ToArray(),
                        NpcHero = "LOOTA_BOSS_18h", NpcDeck = GiantRatDeck.Split(','), FirstPlayer = 1, MissionId = 2663 }
                };
                match.Start();
                match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
                var p = match.Game.Player1;
                p.BaseMana = 10; p.UsedMana = 0;
                CorpseRules.Gain(p, 5);
                foreach (var side in new[] { p, p.Opponent })
                {
                    EngineEntity.FromCard(side, Cards.FromId("CS2_168"), zone: side.BoardZone);
                    ((Minion)EngineEntity.FromCard(side, Cards.FromId("CS2_182"), zone: side.BoardZone)).Damage = 1;
                }
                EngineEntity.FromCard(p.Opponent, Cards.FromId("JAIL_877"), zone: p.Opponent.BoardZone);
                var source = p.HandZone.FirstOrDefault(c => c.Card == card) ?? Generic.Draw(p, p.DeckZone.Single(c => c.Card == card));
                branches = source.ChooseOnePlayables.Length;
                var options = PublishOptions(match, capture);
                var legal = p.Options().OfType<PlayCardTask>().Where(t => t.Source == source && t.ChooseOne == branch).ToArray();
                Check(legal.Length > 0, card.Id + " fixture needs a legal branch " + branch);
                var index = options.Options.FindIndex(o => o.MainOption?.Id == source.Id && o.MainOption.PowerKeyword == 0);
                var subs = options.Options[index].SubOptions;
                var actor = source.ChooseOnePlayables[branch - 1];
                int sub = subs.FindIndex(s => s.Id == actor.Id && s.PlayError == 0);
                Check(sub >= 0, card.Id + " missing branch " + branch);
                var rows = capture.HistorySnapshots().SelectMany(packet => packet.List).ToList();
                Check(rows.Any(r => r.HasFullEntity && r.FullEntity.Entity == actor.Id), card.Id + " branch actor was never created");
                var state = DeckDiscoverWireState(rows);
                Check(state.TryGetValue(actor.Id, out var shown) && shown.Card == actor.Card.Id && PinnedClientIds.Value.Contains(shown.Card) && shown.Zone == (int)EngineZone.SETASIDE,
                    card.Id + " branch " + branch + " actor " + actor.Id + " " + shown);
                Check(rows.Any(r => SnapshotEntity(r) == actor.Id && SnapshotTag(r, GameTag.PARENT_CARD) == source.Id)
                    || rows.Any(r => r.HasTagChange && r.TagChange.Entity == actor.Id && r.TagChange.Tag == (int)GameTag.PARENT_CARD && r.TagChange.Value == source.Id),
                    card.Id + " branch actor attached to parent");
                Check(subs[sub].Targets.All(t => t.PlayError == 0) && subs[sub].Targets.Select(t => t.Id).ToHashSet()
                    .SetEquals(legal.Where(t => t.ActionTarget != null).Select(t => t.ActionTarget.Id)), card.Id + " branch targets");
                foreach (var task in legal)
                    Check(match.ValidateOption(options.Id, index, task.ActionTarget?.Id ?? 0, sub, task.ZonePosition + 1).ChooseOne == branch,
                        card.Id + " resolves advertised click");
                var play = legal.First();
                match.SendOption(options.Id, index, play.ActionTarget?.Id ?? 0, sub, play.ZonePosition + 1);
                clicks++;
                Check(source.Zone != p.HandZone, card.Id + " selected branch played");
                if (card.Id == "CFM_308")
                    Check(p.Hero.Armor == (branch == 1 ? 10 : 0) && p.UsedMana == (branch == 1 ? 10 : 0), "Kun branch outcome");
            }
        }
        Console.WriteLine($"PASS choice admission: {cards} Choose One cards, {clicks} branches, transformed Kun, Discover and chained Assemble");
    }
}
