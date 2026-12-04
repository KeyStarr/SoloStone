extern alias TransportFixtures;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;
using TransportFixtures::TransportInvariants;

internal static partial class Program
{
    [GroupProof("after-play-board-actors", ProofKind.Native)]
    private static void AfterPlayBoardActors()
    {
        foreach (string id in new[] { "EX1_008", "CS2_127" })
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.HUNTER);
            var owner = match.Game.Player1;
            var niri = LeaveBoardSummon(match, owner, "TLC_836");
            var minion = (Minion)Generic.DrawCard(owner, Cards.FromId(id));
            if (id == "CS2_127") Generic.AddEnchantmentBlock(match.Game, Cards.FromId("LOOT_204e"), owner.Hero, minion);
            Check(minion.Cost == 1, id + " enters play at cost 1");
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            SendBoardTransportOption(match, capture, minion, 1);
            CheckDroppedBoardActor(capture, cursor, minion, 1);
            Check(minion.AttackDamage == 2 * minion.Card.ATK && minion.BaseHealth == 2 * minion.Card.Health,
                id + " doubles stats at the paid cost of 1");
            Check(History(capture, cursor).Any(row => row.HasPowerStart && row.PowerStart.Source == niri.Id &&
                row.PowerStart.Type == HistoryBlock.Type.TRIGGER), id + " gets Niri's nested trigger");
            AdvanceBoardTransportTurn(match);
            Check(minion.CanAttack && HasHeroAttackTarget(match, capture, minion), id + " can attack on the next turn");
            CheckPlayAdmission(capture, id + " Niri");
        }

        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.WARRIOR);
            var owner = match.Game.Player1;
            LeaveBoardSummon(match, owner, "CS2_182");
            var maiev = (Minion)Generic.DrawCard(owner, Cards.FromId("JAIL_850"));
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            SendBoardTransportOption(match, capture, maiev, 2);
            CheckDroppedBoardActor(capture, cursor, maiev, 2);
            var minion = (Minion)Generic.DrawCard(owner, Cards.FromId("EX1_008"));
            FlushFieldHistory(match);
            cursor = capture.Packets.Count;
            SendBoardTransportOption(match, capture, minion, 2);
            CheckDroppedBoardActor(capture, cursor, minion, 2);
            Check(minion.IsDormant && minion.AttackDamage == 4 && minion.BaseHealth == 4, "Maiev buffs and puts the played minion to sleep");
            AdvanceBoardTransportTurn(match);
            Check(maiev.CanAttack && HasHeroAttackTarget(match, capture, maiev) && !minion.IsDormant,
                "Maiev can attack and her target awakens");
            AdvanceBoardTransportTurn(match);
            Check(minion.CanAttack && HasHeroAttackTarget(match, capture, minion),
                "Maiev's target can attack once its awakening turn ends");
            CheckPlayAdmission(capture, "Maiev");
        }
        Console.WriteLine("PASS after-play board actors: Niri ordinary/discounted, Maiev and awakened minion, R7");
    }

    [GroupProof("weapon-retirement-drag", ProofKind.Native)]
    private static void WeaponRetirementDrag()
    {
        var (capture, match) = ChoiceRetirementMatch(CardClass.ROGUE);
        var owner = match.Game.Player1;
        InvokeProcess(match, HeroPowerTask.Any(owner));
        FlushFieldHistory(match);
        var dagger = owner.Hero.Weapon;
        Check(dagger?.Card.Id == "CS2_082", "Dagger Mastery equips Wicked Knife");
        var blade = (Weapon)EngineEntity.FromCard(owner, Cards.FromId("CS2_080"), zone: owner.HandZone);
        FlushFieldHistory(match);
        var drag = new DragClient(owner, blade.Id);
        int cursor = capture.Packets.Count;
        SendBoardTransportOption(match, capture, blade, 0);
        drag.Apply(capture.HistorySnapshots(cursor));
        Check(drag.IgnoredLists == 1 && drag.CardZone[dagger.Id] == (int)EngineZone.GRAVEYARD
            && dagger.Zone == owner.GraveyardZone && owner.Hero.Weapon == blade && drag.CardZone[blade.Id] == (int)EngineZone.PLAY,
            "replacement retires the Wicked Knife actor even when the equip list is predicted");

        cursor = capture.Packets.Count;
        InvokeProcess(match, EndTurnTask.Any(owner));
        FlushFieldHistory(match);
        var foe = owner.Opponent;
        foe.BaseMana = 10;
        var ooze = EngineEntity.FromCard(foe, Cards.FromId("EX1_066"), zone: foe.HandZone);
        FlushFieldHistory(match);
        InvokeProcess(match, foe.Options().Single(task => task.PlayerTaskType == PlayerTaskType.PLAY_CARD && task.Source?.Id == ooze.Id));
        FlushFieldHistory(match);
        InvokeProcess(match, EndTurnTask.Any(foe));
        FlushFieldHistory(match);
        drag.Apply(capture.HistorySnapshots(cursor));
        Check(new[] { dagger, blade }.All(weapon => weapon.Zone == owner.GraveyardZone
                && drag.CardZone[weapon.Id] == (int)EngineZone.GRAVEYARD)
            && owner.Hero.Weapon == null && !owner.Options().Any(task => task.PlayerTaskType == PlayerTaskType.HERO_ATTACK)
            && ReplayNativeEntityTags(NativeHistory(capture), owner.Hero.Id).GetValueOrDefault((int)GameTag.WEAPON) == 0,
            "Ooze leaves the Rogue weapon slot empty and the hero cannot attack");
        CheckPlayAdmission(capture, "Wicked Knife, Assassin's Blade and Ooze");
        Console.WriteLine("PASS weapon retirement: predicted Blade equip, Ooze empties slot, R7");
    }

    [GroupProof("pyros-printed-cost", ProofKind.Native)]
    private static void PyrosPrintedCost()
    {
        foreach (bool cheatDeath in new[] { false, true })
        {
            var (capture, match) = ChoiceRetirementMatch(CardClass.MAGE);
            var owner = match.Game.Player1;
            if (cheatDeath)
            {
                var secret = EngineEntity.FromCard(owner, Cards.FromId("LOOT_204"), zone: owner.HandZone);
                FlushFieldHistory(match);
                SendBoardTransportOption(match, capture, secret, 0);
                match.Game.PowerHistory.Last.Clear();
            }
            var original = LeaveBoardSummon(match, owner, "UNG_027");
            var plain = EngineEntity.FromCard(owner, Cards.FromId("UNG_027t2"), zone: owner.HandZone);
            FlushFieldHistory(match);
            InvokeProcess(match, EndTurnTask.Any(owner));
            FlushFieldHistory(match);
            original.ToBeDestroyed = true;
            match.Game.DeathProcessingAndAuraUpdate();
            FlushFieldHistory(match);
            var returned = owner.HandZone.Single(card => card.Card.Id == plain.Card.Id && card != plain);
            Check(original.Zone?.Type == (cheatDeath ? EngineZone.HAND : EngineZone.SETASIDE)
                && (!cheatDeath || original.Cost == 0), "Cheat Death=" + cheatDeath
                + " original 2/2 zone=" + original.Zone?.Type + ", cost=" + original.Cost);
            foreach (var form in new[] { plain, returned })
            {
                var rows = NativeHistory(capture);
                var definitions = rows
                    .Select(row => row.FullEntity ?? row.ShowEntity ?? row.ChangeEntity)
                    .Where(entity => entity?.Entity == form.Id && entity.Name == "UNG_027t2").ToList();
                Check(form.Cost == 6 && ReplayNativeEntityTags(rows, form.Id).GetValueOrDefault((int)GameTag.COST) == 6
                    && definitions.Count != 0 && definitions.All(entity => entity.DefTags.Any(tag =>
                        tag.Name == (int)GameTag.COST && tag.Value == 6)),
                    "plain and returned 6/6 both have printed and effective cost 6");
            }
            InvokeProcess(match, EndTurnTask.Any(owner.Opponent));
            owner.BaseMana = 10;
            FlushFieldHistory(match);
            int mana = owner.UsedMana;
            SendBoardTransportOption(match, capture, returned, 1);
            Check(owner.UsedMana == mana + 6, "returned Pyros charges six mana");
            CheckPlayAdmission(capture, "Pyros");
        }
        Console.WriteLine("PASS Pyros: printed and effective cost 6, control, payment, with/without Cheat Death");
    }

    private static void SendBoardTransportOption(NativeMatch match, Capture capture, IPlayable card, int slot)
    {
        var options = BoardTransportOptions(match, capture);
        int index = options.Options.FindIndex(option => option.MainOption?.Id == match.WireReturnId(card.Id)
            && option.MainOption.PowerKeyword == 0);
        Check(index >= 0, card.Card.Id + " native play option");
        match.SendOption(options.Id, index, 0, -1, slot);
    }

    private static bool HasHeroAttackTarget(NativeMatch match, Capture capture, Minion minion) =>
        BoardTransportOptions(match, capture).Options.Any(option => option.MainOption?.Id == match.WireReturnId(minion.Id)
            && option.MainOption.Targets.Any(target => target.Id == match.WireReturnId(minion.Controller.Opponent.Hero.Id)));

    private static AllOptions BoardTransportOptions(NativeMatch match, Capture capture)
    {
        typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
        return capture.Last<AllOptions>(14);
    }

    private static void CheckDroppedBoardActor(Capture capture, int cursor, Minion minion, int slot)
    {
        var before = capture.Packets.Take(cursor).Where(packet => packet.Id == 19).Select(packet => (PowerHistory)packet.Message);
        var view = BoardActorInvariant.DroppedCard(before, minion.Id, slot, 1, capture.HistorySnapshots(cursor));
        var actorFaults = BoardActorInvariant.Validate(capture.HistorySnapshots());
        Check(view.Resolved && view.Zone == (int)EngineZone.PLAY && view.Controller == 1
            && view.Board1.SequenceEqual(minion.Controller.BoardZone.Select(card => card.Id)) && actorFaults.Count == 0,
            minion.Card.Id + " has a named actor in the correct board slot and resolves the local prediction: "
            + string.Join(", ", actorFaults));
    }

    private static void AdvanceBoardTransportTurn(NativeMatch match)
    {
        for (int i = 0; i < 2; i++)
        {
            InvokeProcess(match, EndTurnTask.Any(match.Game.CurrentPlayer));
            FlushFieldHistory(match);
        }
    }
}
