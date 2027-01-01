using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    private static void WirePresentationNativeHistory()
    {
        NativeTitanPipBlockAdmission();
        NativeCthunOldGodPipAdmission();
        NativeXaviusSweetDreamsAdmission();
        NativeBrannXaviusSweetDreamsFirstPickAdmission();
        NativeKiljaedenPortalAdmission();
        NativeRazzleDazzlerCounterAdmission();
        NativeSancAzelAttackAndTransformAdmission();
        Console.WriteLine("PASS native-wire-presentation (#986 Titan/C'Thun pips, #984 Xavius/Brann Sweet Dreams, #972 Kil'jaeden hot-seat, #971 Razzle-Dazzler, #980 Sanc'Azel) with R1-R7 admission");
    }

    private static (NativeMatch Match, Capture Capture) NewWildHotSeatMatch(string hero1, string hero2, int seed)
    {
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, hero1, hero2, seed)
        {
            DebugScenario = DebugScenario.Parse("hotSeat=1\nhumanSeat=first"),
            StartingPlayer = 1
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        return (match, capture);
    }

    private static void RefreshHumanOpts(NativeMatch match)
    {
        FlushFieldHistory(match);
        typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(match, null);
    }

    private static IPlayable DragPlayCard(NativeMatch match, Capture capture, Controller owner, string cardId, int targetId = 0, int position = 1)
    {
        owner.BaseMana = 10;
        owner.UsedMana = 0;
        while (owner.HandZone.Count >= 8) owner.SetasideZone.Add(owner.HandZone.Remove(owner.HandZone.First()));
        var card = Generic.DrawCard(owner, Cards.FromId(cardId));
        RefreshHumanOpts(match);
        var options = capture.Last<AllOptions>(14);
        int idx = options.Options.FindIndex(o => o.MainOption?.Id == card.Id && o.MainOption.PowerKeyword == 0);
        Check(idx >= 0, $"missing play option for {cardId}");
        match.SendOption(options.Id, idx, targetId, -1, position);
        return card;
    }

    private static void AssertNativeAdmissionClean(Capture capture, string label)
    {
        var faults = NativeAdmission.ValidatePackets(
            capture.HistorySnapshots().Select(p => (IReadOnlyList<PowerHistoryData>)p.List));
        Check(faults.Count == 0, $"{label}: NativeAdmission R1-R7 faults: " + string.Join("; ", faults.Take(5)));
        capture.SerializeAll();
    }

    // #986: Drag-played Titan + same-turn ability click emits SpentTag inside POWER block and passes R1-R7.
    private static void NativeTitanPipBlockAdmission()
    {
        var (match, capture) = NewWildHotSeatMatch("paladin", "mage", 9860);
        var p1 = match.Game.Player1;
        var titan = (Minion)DragPlayCard(match, capture, p1, "TTN_858", position: 1);

        RefreshHumanOpts(match);
        var opts = capture.Last<AllOptions>(14);
        int optIdx = opts.Options.FindIndex(o => o.MainOption?.Id == titan.Id);
        Check(optIdx >= 0 && opts.Options[optIdx].SubOptions.Count == 3, "Titan ability sub-options offered");

        int cursor = capture.WirePackets.Count;
        match.SendOption(opts.Id, optIdx, 0, 1, 0); // Ability 2 (sub-option index 1)
        var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();
        int pStart = rows.FindIndex(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.POWER);
        int spent = rows.FindIndex(r => r.HasTagChange && r.TagChange.Entity == titan.Id
            && r.TagChange.Tag == (int)GameTag.TITAN_ABILITY_USED_2 && r.TagChange.Value == 1);
        int pEnd = rows.FindLastIndex(r => r.HasPowerEnd);
        Check(pStart >= 0 && spent > pStart && spent < pEnd,
            "native Titan activation emits TITAN_ABILITY_USED_2=1 inside POWER block");
        AssertNativeAdmissionClean(capture, "TitanPipBlock");
    }

    // Pass 1 Finding #3: Native C'Thun (BE_013) emits spent-pip tags inside POWER block across targeted Glare (BE_013t3)
    // and fourth ability (BE_013t4) and passes R1-R7 admission.
    private static void NativeCthunOldGodPipAdmission()
    {
        var (match, capture) = NewWildHotSeatMatch("warrior", "mage", 9861);
        var g = match.Game;
        var p1 = g.Player1;
        var p2 = g.Player2;
        var enemyMinion = (Minion)EngineEntity.FromCard(p2, Cards.FromId("CS2_182"), zone: p2.BoardZone);
        var cthun = (Minion)EngineEntity.FromCard(p1, Cards.FromId("BE_013"), zone: p1.BoardZone);
        FlushFieldHistory(match);

        // 1. Targeted Glare (BE_013t6 -> TITAN_ABILITY_USED_3): click BE_013 -> pick BE_013t6 -> pick enemyMinion.
        RefreshHumanOpts(match);
        var opts1 = capture.Last<AllOptions>(14);
        int actIdx1 = opts1.Options.FindIndex(o => o.MainOption?.Id == cthun.Id);
        Check(actIdx1 >= 0, "BE_013 activation option present");
        match.SendOption(opts1.Id, actIdx1, 0, -1, 0);

        var choices1 = capture.Last<EntityChoices>(17);
        int glareIdx = p1.Choice.Choices.FindIndex(id => g.IdEntityDic[id].Card.Id == "BE_013t6");
        Check(glareIdx >= 0, "BE_013t6 Glare offered");
        int glareCursor = capture.WirePackets.Count;
        match.SendChoices(choices1.Id, new List<int> { choices1.Entities[glareIdx] });

        var targetChoices = capture.Last<EntityChoices>(17);
        Check(targetChoices.Entities.Contains(enemyMinion.Id), "BE_013t6 Glare enemy minion target choice offered");
        match.SendChoices(targetChoices.Id, new List<int> { enemyMinion.Id });

        var glareRows = capture.HistorySnapshots(glareCursor).SelectMany(p => p.List).ToList();
        int glarePowerStart = glareRows.FindIndex(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.POWER);
        int glarePip = glareRows.FindIndex(r => r.HasTagChange && r.TagChange.Entity == cthun.Id
            && r.TagChange.Tag == (int)GameTag.TITAN_ABILITY_USED_3 && r.TagChange.Value == 1);
        int glarePowerEnd = glareRows.FindLastIndex(r => r.HasPowerEnd);
        Check(glarePowerStart >= 0 && glarePip > glarePowerStart && glarePip < glarePowerEnd,
            "native BE_013t6 Glare emits TITAN_ABILITY_USED_3=1 inside POWER block");

        // Swap round back to Seat 1 and test 4th ability (BE_013t4 -> 4790=1).
        SendEndTurn(match, capture);
        SendEndTurn(match, capture);
        RefreshHumanOpts(match);
        var opts2 = capture.Last<AllOptions>(14);
        int actIdx2 = opts2.Options.FindIndex(o => o.MainOption?.Id == cthun.Id);
        Check(actIdx2 >= 0, "BE_013 second-turn activation option present");
        match.SendOption(opts2.Id, actIdx2, 0, -1, 0);

        var choices2 = capture.Last<EntityChoices>(17);
        int fourthIdx = p1.Choice.Choices.FindIndex(id => g.IdEntityDic[id].Card.Id == "BE_013t4");
        Check(fourthIdx >= 0, "BE_013t4 fourth ability offered");
        int fourthCursor = capture.WirePackets.Count;
        match.SendChoices(choices2.Id, new List<int> { choices2.Entities[fourthIdx] });

        var fourthRows = capture.HistorySnapshots(fourthCursor).SelectMany(p => p.List).ToList();
        int fourthPowerStart = fourthRows.FindIndex(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.POWER);
        int fourthPip = fourthRows.FindIndex(r => r.HasTagChange && r.TagChange.Entity == cthun.Id
            && r.TagChange.Tag == 4790 && r.TagChange.Value == 1);
        int fourthPowerEnd = fourthRows.FindLastIndex(r => r.HasPowerEnd);
        Check(fourthPowerStart >= 0 && fourthPip > fourthPowerStart && fourthPip < fourthPowerEnd,
            "native BE_013t4 fourth ability emits tag 4790=1 inside POWER block");

        AssertNativeAdmissionClean(capture, "CthunOldGodPips");
    }

    // #984: Drag-played Xavius (EDR_856) + SendChoices picking Sweet Dreams keeps PLAY open across choice,
    // closes PLAY while revealed in HAND, then runs TRIGGER(HAND->DECK + HIDE) and passes R1-R7.
    private static void NativeXaviusSweetDreamsAdmission()
    {
        var (match, capture) = NewWildHotSeatMatch("warrior", "mage", 9840);
        var g = match.Game;
        var p1 = g.Player1;
        // Put 3 deterministic minions in deck so Xavius discovers them.
        while (p1.DeckZone.Count > 0) p1.SetasideZone.Add(p1.DeckZone.Remove(p1.DeckZone[0]));
        EngineEntity.FromCard(p1, Cards.FromId("JAIL_122"), zone: p1.DeckZone);
        EngineEntity.FromCard(p1, Cards.FromId("CS2_182"), zone: p1.DeckZone);
        EngineEntity.FromCard(p1, Cards.FromId("EX1_028"), zone: p1.DeckZone);
        FlushFieldHistory(match);

        p1.BaseMana = 10; p1.UsedMana = 0;
        while (p1.HandZone.Count >= 8) p1.SetasideZone.Add(p1.HandZone.Remove(p1.HandZone[0]));
        var xavius = Generic.DrawCard(p1, Cards.FromId("EDR_856"));
        RefreshHumanOpts(match);
        var opts = capture.Last<AllOptions>(14);
        int idx = opts.Options.FindIndex(o => o.MainOption?.Id == xavius.Id && o.MainOption.PowerKeyword == 0);
        Check(idx >= 0, "Xavius play option present");

        int playCursor = capture.WirePackets.Count;
        g.SetRandomSeed(22); // Seed 22 assigns EDR_100t8 Sweet Dreams to offer 0.
        match.SendOption(opts.Id, idx, 0, -1, 1);

        var choices = capture.Last<EntityChoices>(17);
        int proxyPick = choices.Entities[0];
        int deckPick = p1.Choice.Choices[0];
        Check(g.IdEntityDic[g.IdEntityDic[deckPick][GameTag.DARK_GIFT_ENTITY]].Card.Id == "EDR_100t8",
            "dragged Xavius offer 0 carries Sweet Dreams");

        int chooseCursor = capture.WirePackets.Count;
        match.SendChoices(choices.Id, new List<int> { proxyPick });

        var chooseRows = capture.HistorySnapshots(chooseCursor).SelectMany(p => p.List).ToList();
        int showHand = chooseRows.FindIndex(r => r.HasShowEntity && r.ShowEntity.Entity == deckPick
            && r.ShowEntity.Tags.Any(t => t.Name == (int)GameTag.ZONE && t.Value == (int)SabberStoneCore.Enums.Zone.HAND));
        int depth = 0, playEnd = -1;
        for (int i = 0; i < chooseRows.Count; i++)
        {
            if (chooseRows[i].HasPowerStart) depth++;
            else if (chooseRows[i].HasPowerEnd)
            {
                depth--;
                if (depth == -1) { playEnd = i; break; }
            }
        }
        int triggerReloc = chooseRows.FindIndex(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.TRIGGER);
        int deckMove = chooseRows.FindIndex(r => r.HasTagChange && r.TagChange.Entity == deckPick
            && r.TagChange.Tag == (int)GameTag.ZONE && r.TagChange.Value == (int)SabberStoneCore.Enums.Zone.DECK);
        int hideDeck = chooseRows.FindIndex(r => r.HasHideEntity && r.HideEntity.Entity == deckPick);
        Check(showHand >= 0 && playEnd > showHand && triggerReloc > playEnd && deckMove > triggerReloc && hideDeck >= deckMove,
            "dragged Xavius + Sweet Dreams reveals card in PLAY, closes PLAY for history tile, then runs TRIGGER(HAND->DECK + HIDE)");

        AssertNativeAdmissionClean(capture, "XaviusSweetDreams");
    }

    // Pass 1 Finding #5: Drag-played Xavius (EDR_856) with Brann on board and Sweet Dreams on the 1st pick keeps PLAY open
    // across both choices, defers HIDE_ENTITY of pick 1 until closing PLAY after pick 2 (preserving history reveal and deck order),
    // and passes R1-R7 admission.
    private static void NativeBrannXaviusSweetDreamsFirstPickAdmission()
    {
        var (match, capture) = NewWildHotSeatMatch("warrior", "mage", 9845);
        var g = match.Game;
        var p1 = g.Player1;
        while (p1.DeckZone.Count > 0) p1.SetasideZone.Add(p1.DeckZone.Remove(p1.DeckZone[0]));
        EngineEntity.FromCard(p1, Cards.FromId("JAIL_122"), zone: p1.DeckZone);
        EngineEntity.FromCard(p1, Cards.FromId("CS2_182"), zone: p1.DeckZone);
        EngineEntity.FromCard(p1, Cards.FromId("EX1_028"), zone: p1.DeckZone);
        EngineEntity.FromCard(p1, Cards.FromId("CS2_182"), zone: p1.DeckZone); // 3 distinct IDs -> SampleDeckOffers consumes 0 RNG for seed 22
        EngineEntity.FromCard(p1, Cards.FromId("LOE_077"), zone: p1.BoardZone); // Brann Bronzebeard
        FlushFieldHistory(match);

        p1.BaseMana = 10; p1.UsedMana = 0;
        while (p1.HandZone.Count >= 8) p1.SetasideZone.Add(p1.HandZone.Remove(p1.HandZone[0]));
        var xavius = Generic.DrawCard(p1, Cards.FromId("EDR_856"));
        RefreshHumanOpts(match);
        var opts = capture.Last<AllOptions>(14);
        int idx = opts.Options.FindIndex(o => o.MainOption?.Id == xavius.Id && o.MainOption.PowerKeyword == 0);
        Check(idx >= 0, "Xavius play option present with Brann");

        g.SetRandomSeed(22); // Offer 0 gets Sweet Dreams (EDR_100t8).
        match.SendOption(opts.Id, idx, 0, -1, 2);

        var choices1 = capture.Last<EntityChoices>(17);
        int pick1 = p1.Choice.Choices[0];
        Check(g.IdEntityDic[g.IdEntityDic[pick1][GameTag.DARK_GIFT_ENTITY]].Card.Id == "EDR_100t8",
            "Brann + Xavius 1st pick carries Sweet Dreams");

        int pick1Cursor = capture.WirePackets.Count;
        match.SendChoices(choices1.Id, new List<int> { choices1.Entities[0] });
        var pick1Rows = capture.HistorySnapshots(pick1Cursor).SelectMany(p => p.List).ToList();
        Check(pick1Rows.Any(r => r.HasShowEntity && r.ShowEntity.Entity == pick1 && !string.IsNullOrEmpty(r.ShowEntity.Name))
            && pick1Rows.Any(r => r.HasTagChange && r.TagChange.Entity == pick1 && r.TagChange.Tag == (int)GameTag.ZONE && r.TagChange.Value == (int)SabberStoneCore.Enums.Zone.DECK)
            && !pick1Rows.Any(r => r.HasHideEntity && r.HideEntity.Entity == pick1),
            "intermediate Brann choice packet moves pick1 to DECK without premature HIDE_ENTITY while PLAY stays open");

        // Submit 2nd choice (pick an offer distinct from pick1 so pick1 stays on top of deck).
        var choices2 = capture.Last<EntityChoices>(17);
        int secondChoiceIdx = p1.Choice.Choices.FindIndex(id => id != pick1);
        Check(secondChoiceIdx >= 0, "2nd Brann Dark Gift choice offers distinct minion");
        int pick2 = p1.Choice.Choices[secondChoiceIdx];
        bool pick2IsSweetDreams = g.IdEntityDic[g.IdEntityDic[pick2][GameTag.DARK_GIFT_ENTITY]].Card.Id == "EDR_100t8";

        int pick2Cursor = capture.WirePackets.Count;
        match.SendChoices(choices2.Id, new List<int> { choices2.Entities[secondChoiceIdx] });
        var pick2Rows = capture.HistorySnapshots(pick2Cursor).SelectMany(p => p.List).ToList();

        int depth = 0, playEnd = -1;
        for (int i = 0; i < pick2Rows.Count; i++)
        {
            if (pick2Rows[i].HasPowerStart) depth++;
            else if (pick2Rows[i].HasPowerEnd)
            {
                depth--;
                if (depth == -1) { playEnd = i; break; }
            }
        }
        int hidePick1 = pick2Rows.FindIndex(r => r.HasHideEntity && r.HideEntity.Entity == pick1);
        Check(playEnd >= 0 && hidePick1 > playEnd,
            "Brann + Xavius hides 1st Sweet Dreams pick only after closing PowerEnd(PLAY)");
        if (!pick2IsSweetDreams)
            Check(p1.DeckZone.Last().Id == pick1, "1st Sweet Dreams pick remains on top of DeckZone");

        AssertNativeAdmissionClean(capture, "BrannXaviusSweetDreams");
    }

    // #972 + Pass 1 Finding #1: Drag-played Kil'jaeden (GDB_145) sets Hero 3808=1, publishes GDB_145e, preserves
    // retired-deck privacy across hot-seat RESET_GAME swaps on BOTH seats, and passes R1-R7.
    private static void NativeKiljaedenPortalAdmission()
    {
        var (match, capture) = NewWildHotSeatMatch("warrior", "mage", 9720);
        var p1 = match.Game.Player1;
        var p2 = match.Game.Player2;
        var p1RetiredDeck = p1.DeckZone.Select(e => e.Id).ToHashSet();

        int cursor = capture.WirePackets.Count;
        DragPlayCard(match, capture, p1, "GDB_145", position: 1);

        var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();
        Check(rows.Any(r => r.HasTagChange && r.TagChange.Entity == p1.Hero.Id
            && r.TagChange.Tag == 3808 && r.TagChange.Value == 1),
            "dragged Kil'jaeden publishes Hero DEMON_PORTAL_DECK (3808=1) on wire");
        Check(rows.Any(r => (r.FullEntity ?? r.ShowEntity)?.Name == "GDB_145e"),
            "dragged Kil'jaeden publishes GDB_145e player enchantment on wire");

        // Hot-seat swap 1 -> 2 (RESET_GAME): seat 2 must see zero names for seat 1's retired deck!
        int swap1Cursor = capture.WirePackets.Count;
        SendEndTurn(match, capture);
        var swap1Rows = capture.HistorySnapshots(swap1Cursor).SelectMany(p => p.List).ToList();
        Check(match.LocalSeat == 2 && swap1Rows.Any(r => r.HasResetGame), "hot-seat swapped to seat 2 with ResetGame");
        Check(swap1Rows.All(r => (r.FullEntity ?? r.ShowEntity ?? r.ChangeEntity) is not { } snap
                || !p1RetiredDeck.Contains(snap.Entity) || string.IsNullOrEmpty(snap.Name)),
            "seat 1 -> seat 2 hot-seat RESET_GAME keeps seat 1's retired Kil'jaeden deck completely anonymous");

        // Seat 2 also plays Kil'jaeden, then hot-seat swaps 2 -> 1 and 1 -> 2: neither seat ever sees any retired deck card named!
        var p2RetiredDeck = p2.DeckZone.Select(e => e.Id).ToHashSet();
        DragPlayCard(match, capture, p2, "GDB_145", position: 1);

        int swap2Cursor = capture.WirePackets.Count;
        SendEndTurn(match, capture);
        var swap2Rows = capture.HistorySnapshots(swap2Cursor).SelectMany(p => p.List).ToList();
        Check(match.LocalSeat == 1 && swap2Rows.Any(r => r.HasResetGame), "hot-seat swapped back to seat 1 with ResetGame");
        Check(swap2Rows.All(r => (r.FullEntity ?? r.ShowEntity ?? r.ChangeEntity) is not { } snap
                || (!p1RetiredDeck.Contains(snap.Entity) && !p2RetiredDeck.Contains(snap.Entity))
                || string.IsNullOrEmpty(snap.Name)),
            "seat 2 -> seat 1 hot-seat RESET_GAME keeps both seats' retired Kil'jaeden decks completely anonymous");

        int swap3Cursor = capture.WirePackets.Count;
        SendEndTurn(match, capture);
        var swap3Rows = capture.HistorySnapshots(swap3Cursor).SelectMany(p => p.List).ToList();
        Check(match.LocalSeat == 2 && swap3Rows.Any(r => r.HasResetGame), "hot-seat swapped to seat 2 again with ResetGame");
        Check(swap3Rows.All(r => (r.FullEntity ?? r.ShowEntity ?? r.ChangeEntity) is not { } snap
                || (!p1RetiredDeck.Contains(snap.Entity) && !p2RetiredDeck.Contains(snap.Entity))
                || string.IsNullOrEmpty(snap.Name)),
            "second seat 1 -> seat 2 hot-seat RESET_GAME keeps both seats' retired Kil'jaeden decks completely anonymous");

        AssertNativeAdmissionClean(capture, "KiljaedenPortalHotSeat");
    }

    // #971: Razzle-Dazzler (VAC_301) publishes updated TAG_SCRIPT_DATA_NUM_1 in hand over the wire and passes R1-R7.
    private static void NativeRazzleDazzlerCounterAdmission()
    {
        var (match, capture) = NewWildHotSeatMatch("mage", "warrior", 9710);
        var p1 = match.Game.Player1;
        while (p1.HandZone.Count > 0) p1.SetasideZone.Add(p1.HandZone.Remove(p1.HandZone[0]));
        var dazzler = Generic.DrawCard(p1, Cards.FromId("VAC_301"));
        FlushFieldHistory(match);

        int cursor = capture.WirePackets.Count;
        DragPlayCard(match, capture, p1, "CS2_024", targetId: match.Game.Player2.Hero.Id, position: 0); // Frostbolt (Frost school)
        var rows = capture.HistorySnapshots(cursor).SelectMany(p => p.List).ToList();
        Check(rows.Any(r => r.HasTagChange && r.TagChange.Entity == dazzler.Id
            && r.TagChange.Tag == (int)GameTag.TAG_SCRIPT_DATA_NUM_1 && r.TagChange.Value == 1),
            "VAC_301 publishes TAG_SCRIPT_DATA_NUM_1=1 on wire after casting a spell school");

        DragPlayCard(match, capture, p1, "VAC_301", position: 1);
        Check(p1.BoardZone.Interactable.Count() >= 3, "VAC_301 summoned Razzle-Dazzler + two 5-Cost minions");
        AssertNativeAdmissionClean(capture, "RazzleDazzlerCounter");
    }

    // #980: Drag-played Sanc'Azel (VAC_923) + Rush attack + VAC_923t activation keeps regular ATTACK tags on wire
    // (never pre-hidden by PayloadRules.Stored) and passes R1-R7 for both seats.
    private static void NativeSancAzelAttackAndTransformAdmission()
    {
        var (match, capture) = NewWildHotSeatMatch("paladin", "warrior", 9800);
        var g = match.Game;
        var p1 = g.Player1;
        var p2 = g.Player2;
        var ally = (Minion)EngineEntity.FromCard(p1, Cards.FromId("CS2_182"), zone: p1.BoardZone);
        var enemy = (Minion)EngineEntity.FromCard(p2, Cards.FromId("CS2_182"), zone: p2.BoardZone);
        FlushFieldHistory(match);

        var sanc = (Minion)DragPlayCard(match, capture, p1, "VAC_923", position: 2);
        RefreshHumanOpts(match);
        var atkOpts = capture.Last<AllOptions>(14);
        int atkIdx = atkOpts.Options.FindIndex(o => o.MainOption?.Id == sanc.Id && o.MainOption.Targets.Any(t => t.Id == enemy.Id));
        Check(atkIdx >= 0, "Sanc'Azel Rush attack option offered");

        int atkCursor = capture.WirePackets.Count;
        match.SendOption(atkOpts.Id, atkIdx, enemy.Id, -1, 0);
        var atkRows = capture.HistorySnapshots(atkCursor).SelectMany(p => p.List).ToList();

        // Prove AttackSpellController receives full AttackType.REGULAR (both ATTACKING=1 on sanc and DEFENDING=1 on enemy, no HIDE_ENTITY on sanc!).
        int attackStart = atkRows.FindIndex(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.ATTACK && r.PowerStart.Source == sanc.Id);
        int attackEnd = atkRows.FindIndex(attackStart + 1, r => r.HasPowerEnd);
        Check(attackStart >= 0 && attackEnd > attackStart
            && atkRows.Skip(attackStart + 1).Take(attackEnd - attackStart - 1).Any(r =>
                r.HasTagChange && r.TagChange.Entity == sanc.Id && r.TagChange.Tag == (int)GameTag.ATTACKING && r.TagChange.Value == 1)
            && atkRows.Skip(attackStart + 1).Take(attackEnd - attackStart - 1).Any(r =>
                r.HasTagChange && r.TagChange.Entity == enemy.Id && r.TagChange.Tag == (int)GameTag.DEFENDING && r.TagChange.Value == 1)
            && !atkRows.Any(r => r.HasHideEntity && r.HideEntity.Entity == sanc.Id),
            "Sanc'Azel wire ATTACK block preserves ATTACKING=1 and DEFENDING=1 with zero HIDE_ENTITY on Sanc'Azel");

        var loc = p1.BoardZone.GetLocations().Single(l => l.Card.Id == "VAC_923t");
        Check(!atkRows.Any(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.POWER && r.PowerStart.Source == loc.Id),
            "Sanc'Azel AFTER_ATTACK emits no bogus untargeted POWER block on VAC_923t");

        // Activate VAC_923t location on friendly minion via native SendOption.
        RefreshHumanOpts(match);
        var locOpts = capture.Last<AllOptions>(14);
        int locIdx = locOpts.Options.FindIndex(o => o.MainOption?.Id == loc.Id && o.MainOption.Targets.Any(t => t.Id == ally.Id));
        Check(locIdx >= 0, "VAC_923t location activation option offered");

        int locCursor = capture.WirePackets.Count;
        match.SendOption(locOpts.Id, locIdx, ally.Id, -1, 0);
        var locRows = capture.HistorySnapshots(locCursor).SelectMany(p => p.List).ToList();
        var returned = p1.BoardZone.Interactable.Single(m => m.Card.Id == "VAC_923");
        int locPower = locRows.FindIndex(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.POWER && r.PowerStart.Source == loc.Id);
        int swapTrigger = locRows.FindIndex(locPower + 1, r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.TRIGGER && r.PowerStart.Source == loc.Id);
        Check(locPower >= 0 && swapTrigger > locPower && returned.Damage == 5,
            "VAC_923t location activation separates missile POWER from board-swap TRIGGER and returns damaged VAC_923");

        AssertNativeAdmissionClean(capture, "SancAzelAttackAndTransform");
    }
}
