using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineCard = SabberStoneCore.Model.Card;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    [GroupProof("hand-spawn", ProofKind.Native)]
    private static void HandSpawnHistory()
    {
        NativeMatch.ClockFreeBot = true;
        foreach (string id in new[] { "LOOT_516", "GIL_658", "OG_291", "TRL_097" }) CheckHandSpawn(id);
        const string core = "CORE_LOOT_516";
        if (Cards.TryFromId(core, out _))
        {
            CheckHandSpawn(core);
            return;
        }

        // The current catalog can omit this historical printing. Give the fixture the Core
        // wire identity and share the original Battlecry. Restore the registry after the proof.
        var printing = Cards.FromId("LOOT_516").Clone();
        typeof(EngineCard).GetProperty(nameof(EngineCard.Id)).SetValue(printing, core);
        var data = typeof(Cards).GetField("Data", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var definitions = (Dictionary<string, EngineCard>)data.GetType()
            .GetProperty("Cards", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(data);
        definitions.Add(core, printing);
        try { CheckHandSpawn(core); }
        finally { definitions.Remove(core); }
    }

    [GroupProof("generated-hand-spawn", ProofKind.Native)]
    private static void GeneratedHandSpawnHistory()
    {
        NativeMatch.ClockFreeBot = true;
        foreach (bool npc in new[] { false, true })
        {
            CheckGeneratedHandSpawn("CORE_GIL_531", npc, deathrattle: false);
            CheckGeneratedHandSpawn("CORE_DRG_107", npc, deathrattle: true);
        }
        CheckFullHandCreation();
    }

    // A card's own SpawnToHand effect picks only a FULL_ENTITY that is already in HAND. Any POWER or TRIGGER that creates
    // a card in a hand sends it that way, for either seat.
    private static void CheckGeneratedHandSpawn(string id, bool npc, bool deathrattle)
    {
        string label = id + (npc ? " NPC" : " human");
        var (match, capture) = AnimationMatch(botTurn: npc);
        var owner = match.Game.CurrentPlayer;
        var source = EngineEntity.FromCard(owner, Cards.FromId(id), zone: deathrattle ? owner.BoardZone : owner.HandZone);
        var handBefore = owner.HandZone.Select(card => card.Id).ToHashSet();
        FlushFieldHistory(match);
        int cursor = capture.WirePackets.Count;
        if (deathrattle)
        {
            source.Destroy();
            match.Game.DeathProcessingAndAuraUpdate();
        }
        else InvokeProcess(match, owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id));
        FlushFieldHistory(match);

        var created = owner.HandZone.Single(card => !handBefore.Contains(card.Id));
        var rows = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToList();
        int spawn = rows.FindIndex(row => row.HasFullEntity && row.FullEntity.Entity == created.Id);
        int start = rows.FindLastIndex(spawn, row => row.HasPowerStart || row.HasPowerEnd);
        int end = rows.FindIndex(spawn, row => row.HasPowerStart || row.HasPowerEnd);
        Check(rows[start].HasPowerStart && rows[start].PowerStart.Source == source.Id
            && rows[start].PowerStart.Type == (deathrattle ? HistoryBlock.Type.TRIGGER : HistoryBlock.Type.POWER),
            label + " creates the card in the effect's own list");
        int Tag(GameTag tag) => rows[spawn].FullEntity.Tags.Where(t => t.Name == (int)tag).Select(t => t.Value).DefaultIfEmpty(0).Last();
        Check(Tag(GameTag.ZONE) == (int)EngineZone.HAND, label + " initial FULL_ENTITY zone lets the hand spawn select the card");
        Check(Tag(GameTag.ZONE_POSITION) == created.ZonePosition + 1, label + " FULL_ENTITY keeps the hand slot");
        Check(Tag(GameTag.CREATOR) == (npc ? 0 : source.Id), label + " names its creator, the card it flies from, only to its owner");
        Check(rows[spawn].FullEntity.Name == (npc ? "" : created.Card.Id), label + " keeps the created card private to its owner");
        Check(!rows.GetRange(start, end - start).Any(row => row.HasMetaData && row.MetaData.Type == HistoryMeta.Type.TARGET),
            label + " no TARGET metadata replaces the created card");
        var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
        Check(faults.Count == 0, label + " passes R1-R7: " + string.Join(", ", faults));
        Console.WriteLine("PASS " + label + " generated hand spawn");
    }

    [GroupProof("picked-hand-spawn", ProofKind.Native)]
    private static void PickedHandSpawnHistory()
    {
        NativeMatch.ClockFreeBot = true;
        foreach (bool npc in new[] { false, true })
        {
            CheckPickedHandSpawn("CATA_484", npc);
            CheckTwoCardHandSpawn("CATA_561", npc);
        }
    }

    // A Discover pick exists before its hand spawn effect starts, so the client cannot find it by a FULL_ENTITY inside the effect.
    // Retail names it as the effect's target, for either seat.
    private static void CheckPickedHandSpawn(string id, bool npc)
    {
        string label = id + (npc ? " NPC" : " human");
        var (match, capture, source, cursor) = PlayedFromHand(id, npc);
        var owner = match.Game.CurrentPlayer;
        int picked = owner.Choice.Choices[0];
        InvokeProcess(match, ChooseTask.Pick(owner, picked));
        FlushFieldHistory(match);

        var rows = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToList();
        Check(match.Game.IdEntityDic[picked].Zone == owner.HandZone, label + " puts the pick in hand");
        int start = rows.FindIndex(row => row.HasSubSpellStart && row.SubSpellStart.SpellPrefabGuid.Contains("SpawnToHand"));
        Check(start >= 0, label + " plays the hand spawn");
        Check(rows[start].SubSpellStart.SourceEntityId == source.Id && rows[start].SubSpellStart.TargetEntityIds.SequenceEqual(new[] { picked }),
            label + " hand spawn flies the pick from the card that offered it: " + string.Join(",", rows[start].SubSpellStart.TargetEntityIds));
        int end = rows.FindIndex(start, row => row.HasSubSpellEnd);
        Check(rows.GetRange(start, end - start).Any(row => row.HasTagChange && row.TagChange.Entity == picked
            && row.TagChange.Tag == (int)GameTag.ZONE && row.TagChange.Value == (int)EngineZone.HAND), label + " moves the pick inside the effect");
        if (npc)
            Check(rows.Where(row => ProducedEntity(row) == picked).All(row => string.IsNullOrEmpty(row.HasFullEntity
                ? row.FullEntity.Name : row.ShowEntity.Name)), label + " keeps the pick hidden from the human");
        var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
        Check(faults.Count == 0, label + " passes R1-R7: " + string.Join(", ", faults));
        Console.WriteLine("PASS " + label + " picked hand spawn");
    }

    // An effect that creates two cards at once sends both FULL_ENTITY rows before the second card's hand spawn. Each card still flies.
    private static void CheckTwoCardHandSpawn(string id, bool npc)
    {
        string label = id + (npc ? " NPC" : " human");
        var (match, capture, source, cursor) = PlayedFromHand(id, npc);
        var rows = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToList();
        var flown = new List<int>();
        for (int start = 0; (start = rows.FindIndex(start, row => row.HasSubSpellStart && row.SubSpellStart.SpellPrefabGuid.Contains("SpawnToHand"))) >= 0; start++)
        {
            int end = rows.FindIndex(start, row => row.HasSubSpellEnd);
            flown.AddRange(rows[start].SubSpellStart.TargetEntityIds);
            flown.AddRange(rows.GetRange(start, end - start).Where(row => row.HasFullEntity && row.FullEntity.Tags.Any(tag =>
                tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.HAND)).Select(row => row.FullEntity.Entity));
        }
        // The source is the newest entity before the play.
        var created = match.Game.CurrentPlayer.HandZone.Where(card => card.Id > source.Id).Select(card => card.Id).ToArray();
        Check(created.Length == 2 && flown.SequenceEqual(created), label + " flies each new card once: " + string.Join(",", flown));
        Console.WriteLine("PASS " + label + " two-card hand spawn");
    }

    private static (NativeMatch Match, Capture Capture, IPlayable Source, int Cursor) PlayedFromHand(string id, bool npc)
    {
        var (match, capture) = AnimationMatch(botTurn: npc);
        var owner = match.Game.CurrentPlayer;
        var source = EngineEntity.FromCard(owner, Cards.FromId(id), zone: owner.HandZone);
        FlushFieldHistory(match);
        int cursor = capture.WirePackets.Count;
        InvokeProcess(match, owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id));
        FlushFieldHistory(match);
        return (match, capture, source, cursor);
    }

    private static int ProducedEntity(PowerHistoryData row) =>
        row.HasFullEntity ? row.FullEntity.Entity : row.HasShowEntity ? row.ShowEntity.Entity : 0;

    // A card that finds the hand full never enters it, so its FULL_ENTITY must not claim HAND.
    private static void CheckFullHandCreation()
    {
        var (match, capture) = AnimationMatch();
        var owner = match.Game.CurrentPlayer;
        var source = EngineEntity.FromCard(owner, Cards.FromId("CORE_DRG_107"), zone: owner.BoardZone);
        while (!owner.HandZone.IsFull) EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.HandZone);
        FlushFieldHistory(match);
        int cursor = capture.WirePackets.Count;
        source.Destroy();
        match.Game.DeathProcessingAndAuraUpdate();
        FlushFieldHistory(match);
        Check(!capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).Any(row => row.HasFullEntity
            && row.FullEntity.Tags.Any(tag => tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.HAND)),
            "A card created into a full hand never claims HAND");
        Console.WriteLine("PASS full hand creation");
    }

    private static void CheckHandSpawn(string id)
    {
        foreach (bool npc in new[] { false, true })
        {
            string label = id + (npc ? " NPC" : " human");
            var (match, capture) = AnimationMatch(botTurn: npc);
            if (npc)
                typeof(NativeMatch).GetField("npcProfile", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(match, NpcCatalog.All[0]);
            var owner = match.Game.CurrentPlayer;
            var target = EngineEntity.FromCard(owner, Cards.FromId("CS2_182"), zone: owner.BoardZone);
            var source = EngineEntity.FromCard(owner, Cards.FromId(id), zone: owner.HandZone);
            var handBefore = owner.HandZone.Select(card => card.Id).ToHashSet();
            FlushFieldHistory(match);
            int cursor = capture.WirePackets.Count;

            if (npc)
            {
                var task = owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD
                    && t.Source?.Id == source.Id && t.Target?.Id == target.Id);
                match.ActNpc(new GoldenDecision(BotAction.From(task), 0, 1, 1, "Exhausted", null, null));
            }
            else
            {
                var options = BoardTransportOptions(match, capture);
                int index = options.Options.FindIndex(o => o.MainOption?.Id == source.Id);
                Check(index >= 0 && options.Options[index].MainOption.Targets.Any(t => t.Id == target.Id),
                    label + " offers the chosen minion");
                match.SendOption(options.Id, index, target.Id, -1, source.Card.Type == CardType.MINION ? 2 : 0);
            }

            var copy = owner.HandZone.Single(card => !handBefore.Contains(card.Id));
            var rows = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToList();
            var power = rows.Single(row => row.HasPowerStart && row.PowerStart.Source == source.Id
                && row.PowerStart.Type == HistoryBlock.Type.POWER);
            var creation = rows.Single(row => row.HasFullEntity && row.FullEntity.Entity == copy.Id);
            int start = rows.IndexOf(power), spawn = rows.IndexOf(creation), end = rows.FindIndex(start + 1, row => row.HasPowerEnd);
            Check(power.PowerStart.Target == target.Id && target.Zone == owner.BoardZone,
                label + " preserves the chosen minion and the POWER target");
            Check(!rows.Any(row => row.HasMetaData && row.MetaData.Type == HistoryMeta.Type.TARGET
                && row.MetaData.Info.Contains(target.Id)), label + " no TARGET metadata selects the board minion");
            Check(start < spawn && spawn < end, label + " creates the copy in the spawn's own list");
            Check(creation.FullEntity.Tags.Any(tag => tag.Name == (int)GameTag.ZONE && tag.Value == (int)EngineZone.HAND),
                label + " initial FULL_ENTITY zone lets SpawnToHandSpell select the copy");
            Check(copy.Card.Id == target.Card.Id && creation.FullEntity.Name == (npc ? "" : target.Card.Id),
                label + " preserves copy identity and opponent privacy");
            if (id is "LOOT_516" or "CORE_LOOT_516")
            {
                Check(copy[GameTag.PREMIUM] == 1, label + " copy is Golden");
                if (!npc)
                    Check(creation.FullEntity.Tags.Any(tag => tag.Name == (int)GameTag.CREATOR && tag.Value == source.Id),
                        label + " copy flies from Zola");
                bool sentPremium = rows.Any(row => row.HasTagChange && row.TagChange.Entity == copy.Id
                    && row.TagChange.Tag == (int)GameTag.PREMIUM && row.TagChange.Value == 1);
                Check(sentPremium == !npc, label + " projects the Golden tag only to the copy's owner");
            }

            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
                .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
            Check(faults.Count == 0, label + " passes R1-R7: " + string.Join(", ", faults));
            capture.SerializeAll();
            Console.WriteLine("PASS " + label + " hand spawn");
        }
    }
}
