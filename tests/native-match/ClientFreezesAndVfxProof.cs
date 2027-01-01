using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineCard = SabberStoneCore.Model.Card;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;
using EngineGame = SabberStoneCore.Model.Game;
using EngineSpell = SabberStoneCore.Model.Entities.Spell;
using EngineZone = SabberStoneCore.Enums.Zone;

internal static partial class Program
{
    [GroupProof("native-client-freezes-vfx", ProofKind.Native)]
    private static void ClientFreezesAndVfx()
    {
        ChillfallenBaronPetExclusion();
        MalfurionSwappedChooseOneFaceUp();
        OpponentForgeRevealedMarker();
        EarthquakeTwoWavePowerBlocks();
        ExplosiveRunesPoisonousZombeast();
        Console.WriteLine("PASS #969/#968/#979/#983/#814 native client freeze, Choose One, Forge, Earthquake, and Zombeast proofs");
    }

    // #969: Opponent-controlled Chillfallen Baron (RLK_708) with granted Talanji's Last Stand (CATA_471e) + real
    // Match.Start() opponent cosmetic pet (PET_6_4) must fire BOTH Baron Deathrattle trigger segments, emit PET_EVENT_ID
    // inside the granted trigger segment, never target the cosmetic pet, and pass extended NativeAdmission R1 checks.
    private static void ChillfallenBaronPetExclusion()
    {
        var previousProfile = NativeMatch.CosmeticsProfile;
        var previousVariant = NativeMatch.NativePetVariant;
        try
        {
            NativeMatch.CosmeticsProfile = null;
            NativeMatch.NativePetVariant = card => card == "PET_6_4" ? 1 : 0;
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "mage", "warrior", 969) {
                OpponentPetCard = "PET_6_4",
                StartingPlayer = 1
            };
            match.Start();
            int petId = NativeHistory(capture).Single(e => e.HasFullEntity && e.FullEntity.Name == "PET_6_4").FullEntity.Entity;
            match.SendChoices(capture.Last<PegasusGame.EntityChoices>(17).Id, new List<int>());
            var g = match.Game;
            Check(g.CurrentPlayer == g.Player1, "#969 human starts turn 1 after mulligan");

            // Place Chillfallen Baron on the opponent's board and grant Talanji's Last Stand (CATA_471e).
            var baron = (Minion)EngineEntity.FromCard(g.Player2, Cards.FromId("RLK_708"));
            Generic.SummonBlock(g, baron, -1, null);
            Generic.AddEnchantmentBlock(g, Cards.FromId("CATA_471e"), baron, baron);
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
            var kill = Generic.DrawCard(g.Player1, Cards.FromId("CS2_029")); // Fireball kills 2/2 Baron
            FlushHistory(match);
            int killCursor = capture.Packets.Count;

            Check(g.Process(PlayCardTask.Any(g.Player1, kill, baron)), "#969 kill opponent Chillfallen Baron with Fireball");
            FlushHistory(match);
            var rows = NativeHistory(capture, killCursor).ToArray();

            // Collect top-level / nested Baron Deathrattle TRIGGER segments (printed RLK_708 + granted CATA_471e).
            var baronTriggers = new List<(PowerHistoryStart Start, List<PowerHistoryData> Body)>();
            var stack = new Stack<(PowerHistoryStart Start, List<PowerHistoryData> Body)>();
            foreach (var r in rows)
            {
                if (r.HasPowerStart)
                {
                    var frame = (r.PowerStart, new List<PowerHistoryData>());
                    stack.Push(frame);
                    if (r.PowerStart.Type == HistoryBlock.Type.TRIGGER && r.PowerStart.Source == baron.Id)
                        baronTriggers.Add(frame);
                }
                else if (r.HasPowerEnd)
                {
                    if (stack.Count > 0) stack.Pop();
                }
                else if (stack.Count > 0)
                {
                    stack.Peek().Body.Add(r);
                }
            }
            Check(baronTriggers.Count == 2 && baronTriggers.All(t => t.Start.TriggerKeyword == (int)GameTag.DEATHRATTLE),
                $"#969 opponent Baron must emit both printed and granted Deathrattle triggers (got {baronTriggers.Count})");
            var grantedTrigger = baronTriggers.FirstOrDefault(t => t.Body.Any(r => r.HasFullEntity));
            Check(grantedTrigger.Start != null, "#969 granted CATA_471e Deathrattle TRIGGER segment summons a minion");
            Check(grantedTrigger.Body.Any(r => r.HasTagChange && r.TagChange.Entity == petId && r.TagChange.Tag == NativePetReactions.EventTag),
                "#969 opponent pet PET_EVENT_ID fired inside granted CATA_471e Deathrattle trigger segment");
            Check(rows.Where(r => r.HasMetaData && r.MetaData.Type == HistoryMeta.Type.TARGET)
                .All(r => !r.MetaData.Info.Contains(petId)),
                "#969 SafeImpactTargets never emits META_DATA TARGET referencing cosmetic pet " + petId);

            // Validate COMPLETE match history from Start() through NativeAdmission.
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
                .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
            Check(faults.Count == 0, "#969 full-history admission clean: " + string.Join("; ", faults));

            // Negative admission control: explicit or inferred cosmetic pet target must fail R1.
            var badMeta = new List<PowerHistoryData>(NativeHistory(capture).Where(r => r.HasCreateGame || r.HasFullEntity && r.FullEntity.Entity is var eid && (eid == petId || eid == baron.Id)));
            badMeta.Add(new PowerHistoryData { PowerStart = new PowerHistoryStart { Type = HistoryBlock.Type.TRIGGER, Source = baron.Id, EffectIndex = 0 } });
            badMeta.Add(new PowerHistoryData { MetaData = new PowerHistoryMetaData { Type = HistoryMeta.Type.TARGET, Data = baron.Id, Info = { petId } } });
            badMeta.Add(new PowerHistoryData { PowerEnd = new PowerHistoryEnd() });
            Check(NativeAdmission.Validate(badMeta).Any(f => f.Rule == "R1" && f.Entity == petId),
                "#969 NativeAdmission R1 rejects explicit cosmetic pet impact target");
            var badInferred = new List<PowerHistoryData>(NativeHistory(capture).Where(r => r.HasCreateGame || r.HasFullEntity && r.FullEntity.Entity is var eid && (eid == petId || eid == baron.Id)));
            badInferred.Add(new PowerHistoryData { PowerStart = new PowerHistoryStart { Type = HistoryBlock.Type.TRIGGER, Source = baron.Id, EffectIndex = 0 } });
            badInferred.Add(new PowerHistoryData { TagChange = new PowerHistoryTagChange { Entity = petId, Tag = NativePetReactions.EventTag, Value = 1 } });
            badInferred.Add(new PowerHistoryData { PowerEnd = new PowerHistoryEnd() });
            Check(NativeAdmission.Validate(badInferred).Any(f => f.Rule == "R1" && f.Entity == petId),
                "#969 NativeAdmission R1 rejects inferred cosmetic pet impact target");
            capture.SerializeAll();
        }
        finally
        {
            NativeMatch.CosmeticsProfile = previousProfile;
            NativeMatch.NativePetVariant = previousVariant;
        }
    }

    // #968: Playing Malfurion the Pestilent (ICC_832) swapped from opponent via King Togwaggle (LOOT_541) while already
    // Malfurion must keep Choose One options owned by Human (face-up, clickable) and pass R7 admission.
    // Also sweeps MoveToDeck (Entomb/Psychic Scream) and ControlTask (Mind Control) Choose One option transfers.
    private static void MalfurionSwappedChooseOneFaceUp()
    {
        foreach (int branch in new[] { 0, 1 })
        {
            var g = new EngineGame(new GameConfig {
                RandomSeed = 968 + branch, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
                History = true, Logging = false, FormatType = FormatType.FT_WILD,
                Player1HeroClass = CardClass.DRUID, Player2HeroClass = CardClass.DRUID,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("ICC_832"), 30).ToList()
            });
            g.StartGame();
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);
            FlushHistory(match);

            // Human becomes Malfurion first.
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
            var firstMalf = Generic.DrawCard(g.Player1, Cards.FromId("ICC_832"));
            Check(g.Process(PlayCardTask.Any(g.Player1, firstMalf, chooseOne: 1)), "#968 play first Malfurion");
            Check(g.Player1.Hero.Card.Id == "ICC_832", "#968 human is now Malfurion");

            // Play King Togwaggle to swap decks (Bot's deck contains ICC_832).
            g.Player1.UsedMana = 0;
            var togwaggle = (Minion)Generic.DrawCard(g.Player1, Cards.FromId("LOOT_541"));
            Check(g.Process(PlayCardTask.Minion(g.Player1, togwaggle, 0)), "#968 play King Togwaggle");
            var swappedMalf = g.Player1.DeckZone.First(c => c.Card.Id == "ICC_832");
            Check(swappedMalf.ChooseOnePlayables != null && swappedMalf.ChooseOnePlayables.Length == 2
                && swappedMalf.ChooseOnePlayables.All(o => o.Controller == g.Player1
                    && o[GameTag.CONTROLLER] == g.Player1.PlayerId && o.Zone == g.Player1.SetasideZone),
                "#968 SwapDecks transferred ICC_832 Choose One sub-options to Human");

            // Human draws swapped ICC_832 naturally from the swapped deck and gets native options.
            var drawnMalf = Generic.Draw(g.Player1, swappedMalf);
            Check(drawnMalf != null && drawnMalf.Id == swappedMalf.Id, "#968 drew swapped ICC_832 into hand");
            g.Player1.UsedMana = 0;
            FlushHistory(match);
            var publish = typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic);
            publish.Invoke(match, null);

            var wireRows = NativeHistory(capture).ToArray();
            foreach (var sub in swappedMalf.ChooseOnePlayables)
            {
                bool revealedForHuman = wireRows.Any(r => r.HasShowEntity && r.ShowEntity.Entity == sub.Id
                    && !string.IsNullOrEmpty(r.ShowEntity.Name)
                    && r.ShowEntity.Tags.Any(t => t.Name == (int)GameTag.CONTROLLER && t.Value == g.Player1.PlayerId));
                Check(revealedForHuman, $"#968 swapped Choose One sub-option {sub.Card.Id}#{sub.Id} revealed with Human CONTROLLER");
            }
            var options = capture.Last<AllOptions>(14);
            int optIndex = options.Options.FindIndex(o => o.MainOption?.Id == swappedMalf.Id);
            Check(optIndex >= 0 && options.Options[optIndex].SubOptions.Count == 2
                && options.Options[optIndex].SubOptions.All(s => s.PlayError == 0),
                "#968 swapped ICC_832 offers both Choose One sub-options as playable");

            int playCursor = capture.Packets.Count;
            int boardBefore = g.Player1.BoardZone.Count;
            string expectedToken = branch == 0 ? "ICC_832t4" : "ICC_832t3";
            int expectedBefore = g.Player1.BoardZone.Count(m => m.Card.Id == expectedToken);
            match.SendOption(options.Id, optIndex, 0, branch, 0);
            var replayRows = NativeHistory(capture, playCursor).ToArray();
            Check(replayRows.Any(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.PLAY && r.PowerStart.Source == swappedMalf.Id),
                $"#968 second Malfurion PLAY block emitted for branch {branch}");
            // Validate COMPLETE history from game start so R7 sees swappedMalf's prior HAND ownership and inspects the replay PLAY.
            var playFaults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
                .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
            Check(playFaults.All(f => f.Rule != "R7"), "#968 replaying swapped ICC_832 passes full-history R7: "
                + string.Join("; ", playFaults));
            Check(g.Player1.Hero.Card.Id == "ICC_832"
                && g.Player1.BoardZone.Count == boardBefore + 2
                && g.Player1.BoardZone.Count(m => m.Card.Id == expectedToken) == expectedBefore + 2,
                $"#968 branch {branch} summoned expected 2x {expectedToken} while already Malfurion");
            capture.SerializeAll();
        }

        // Class sweep (#968 Finding 2): Rat Burglar (JAIL_205) and Gloves of Mugging (LOOTA_834) stealing ICC_832
        // must transfer Choose One options and expose both playable sub-options through native AllOptions.
        foreach (string thiefCard in new[] { "JAIL_205", "LOOTA_834" })
        {
            var stealGame = new EngineGame(new GameConfig {
                RandomSeed = 9680 + thiefCard.Length, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
                History = true, Logging = false, FormatType = FormatType.FT_WILD,
                Player1HeroClass = CardClass.DRUID, Player2HeroClass = CardClass.DRUID,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList()
            });
            stealGame.StartGame();
            var stealCapture = new Capture();
            var stealMatch = new NativeMatch(stealCapture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(stealMatch, stealGame);
            FlushHistory(stealMatch);

            foreach (var h in stealGame.Player2.HandZone.ToArray()) stealGame.Player2.SetasideZone.Add(stealGame.Player2.HandZone.Remove(h));
            stealGame.Player1.BaseMana = 10; stealGame.Player1.UsedMana = 0;
            IPlayable stolenMalf;
            if (thiefCard == "JAIL_205")
            {
                // Rat Burglar steals opponent cards that entered opponent's hand this global turn at turn end.
                var rat = (Minion)Generic.DrawCard(stealGame.Player1, Cards.FromId("JAIL_205"));
                Check(stealGame.Process(PlayCardTask.Minion(stealGame.Player1, rat, 0)), "#968 play Rat Burglar");
                stolenMalf = Generic.DrawCard(stealGame.Player2, Cards.FromId("ICC_832"));
                Check(stealGame.Process(EndTurnTask.Any(stealGame.Player1)), "#968 end turn triggers Rat Burglar steal");
                Check(stealGame.Process(EndTurnTask.Any(stealGame.Player2)), "#968 return turn to human");
            }
            else
            {
                stolenMalf = Generic.DrawCard(stealGame.Player2, Cards.FromId("ICC_832"));
                var gloves = Generic.DrawCard(stealGame.Player1, Cards.FromId("LOOTA_834"));
                Check(stealGame.Process(PlayCardTask.Spell(stealGame.Player1, gloves)), "#968 play Gloves of Mugging");
            }
            Check(stolenMalf.Zone == stealGame.Player1.HandZone && stolenMalf.Controller == stealGame.Player1
                && stolenMalf.ChooseOnePlayables.Length == 2
                && stolenMalf.ChooseOnePlayables.All(o => o.Controller == stealGame.Player1
                    && o[GameTag.CONTROLLER] == stealGame.Player1.PlayerId
                    && o.Zone == stealGame.Player1.SetasideZone),
                $"#968 {thiefCard} transferred stolen ICC_832 Choose One sub-options to Human");
            stealGame.Player1.BaseMana = 10; stealGame.Player1.UsedMana = 0;
            FlushHistory(stealMatch);
            typeof(NativeMatch).GetMethod("SendHumanOptions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stealMatch, null);
            var stealOpts = stealCapture.Last<AllOptions>(14);
            int idx = stealOpts.Options.FindIndex(o => o.MainOption?.Id == stolenMalf.Id);
            Check(idx >= 0 && stealOpts.Options[idx].SubOptions.Count == 2
                && stealOpts.Options[idx].SubOptions.All(s => s.PlayError == 0),
                $"#968 {thiefCard}-stolen ICC_832 offers both Choose One sub-options as playable in AllOptions");
        }

        // Class sweep: MoveToDeck (Entomb LOE_104), ControlTask (Mind Control CS1_113), and Typhoon (EDR_532) transfer Choose One options.
        var sweep = new EngineGame(new GameConfig {
            RandomSeed = 9689, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            History = true, Logging = false, FormatType = FormatType.FT_WILD,
            Player1HeroClass = CardClass.PRIEST, Player2HeroClass = CardClass.DRUID,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList()
        });
        sweep.StartGame();
        sweep.Player1.BaseMana = 10; sweep.Player1.UsedMana = 0;
        var keeper1 = (Minion)EngineEntity.FromCard(sweep.Player2, Cards.FromId("EX1_166"), zone: sweep.Player2.BoardZone);
        var keeper2 = (Minion)EngineEntity.FromCard(sweep.Player2, Cards.FromId("EX1_166"), zone: sweep.Player2.BoardZone);
        var keeper3 = (Minion)EngineEntity.FromCard(sweep.Player2, Cards.FromId("EX1_166"), zone: sweep.Player2.BoardZone);
        var entomb = Generic.DrawCard(sweep.Player1, Cards.FromId("LOE_104"));
        Check(sweep.Process(PlayCardTask.Any(sweep.Player1, entomb, keeper1)), "#968 Entomb enemy Choose One minion");
        Check(keeper1.ChooseOnePlayables.All(o => o.Controller == sweep.Player1 && o[GameTag.CONTROLLER] == sweep.Player1.PlayerId),
            "#968 MoveToDeck transfers Choose One options to new controller");
        sweep.Player1.UsedMana = 0;
        var mindControl = Generic.DrawCard(sweep.Player1, Cards.FromId("CS1_113"));
        Check(sweep.Process(PlayCardTask.Any(sweep.Player1, mindControl, keeper2)), "#968 Mind Control enemy Choose One minion");
        Check(keeper2.ChooseOnePlayables.All(o => o.Controller == sweep.Player1 && o[GameTag.CONTROLLER] == sweep.Player1.PlayerId),
            "#968 ControlTask transfers Choose One options to new controller");
        sweep.Player1.UsedMana = 0;
        var typhoon = Generic.DrawCard(sweep.Player1, Cards.FromId("EDR_232"));
        Check(sweep.Process(PlayCardTask.Spell(sweep.Player1, typhoon)), "#968 Typhoon shuffles Choose One minion into deck");
        Check(keeper3.ChooseOnePlayables.All(o => o.Controller == keeper3.Controller && o[GameTag.CONTROLLER] == keeper3.Controller.PlayerId
            && o.Zone == keeper3.Controller.SetasideZone),
            "#968 Typhoon keeps Choose One options owned by minion's destination controller");
    }

    // #979: Opponent Forge DECK_ACTION (e.g. TTN_753 -> TTN_753t) must emit FORGE_REVEALED (3070=1) inside the block
    // so PowerProcessor pre-applies it and BigCard renders History_Forged immediately instead of stalling 10s until watchdog.
    private static void OpponentForgeRevealedMarker()
    {
        var g = new EngineGame(new GameConfig {
            RandomSeed = 979, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            History = true, Logging = false, FormatType = FormatType.FT_WILD,
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.PALADIN,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList()
        });
        g.StartGame();
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);
        Check(g.Process(EndTurnTask.Any(g.Player1)), "#979 pass to opponent");
        g.Player2.BaseMana = 10; g.Player2.UsedMana = 0;
        var forgeCard = Generic.DrawCard(g.Player2, Cards.FromId("TTN_753"));
        FlushHistory(match);
        capture.Packets.Clear();

        Check(g.Process(ForgeCardTask.Any(g.Player2, forgeCard)) && forgeCard.Card.Id == "TTN_753t",
            "#979 opponent Forges TTN_753 -> TTN_753t");
        FlushHistory(match);
        var rows = NativeHistory(capture).ToArray();
        int deckAction = Array.FindIndex(rows, r => r.HasPowerStart
            && (int)r.PowerStart.Type == (int)BlockType.DECK_ACTION
            && r.PowerStart.Source == forgeCard.Id);
        Check(deckAction >= 0, "#979 opponent Forge emits DECK_ACTION block");
        Check(deckAction + 1 < rows.Length && rows[deckAction + 1].HasTagChange
            && rows[deckAction + 1].TagChange.Entity == forgeCard.Id
            && rows[deckAction + 1].TagChange.Tag == (int)GameTag.FORGE_REVEALED
            && rows[deckAction + 1].TagChange.Value == 1,
            "#979 opponent Forge emits FORGE_REVEALED (3070=1) inside DECK_ACTION");
        Check(rows.SelectMany(r => new[] { r.FullEntity, r.ShowEntity, r.ChangeEntity })
            .All(e => e == null || e.Entity != forgeCard.Id || string.IsNullOrEmpty(e.Name)),
            "#979 opponent Forged hand card stays hidden");
        var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
        Check(faults.Count == 0, "#979 opponent Forge admission clean: " + string.Join("; ", faults));
        capture.SerializeAll();
    }

    // #983: Earthquake (ULD_181) must split Wave 1 (POWER EffectIndex=0, 5 dmg) -> DEATHS -> Wave 2 (POWER EffectIndex=1, 2 dmg)
    // both when minions survive/spawn Deathrattles and when Wave 1 clears the board.
    private static void EarthquakeTwoWavePowerBlocks()
    {
        foreach (bool wipeOnWave1 in new[] { false, true })
        {
            var g = new EngineGame(new GameConfig {
                RandomSeed = 983 + (wipeOnWave1 ? 1 : 0), StartPlayer = 1, Shuffle = false, SkipMulligan = true,
                History = true, Logging = false, FormatType = FormatType.FT_WILD,
                Player1HeroClass = CardClass.SHAMAN, Player2HeroClass = CardClass.MAGE,
                Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
                Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList()
            });
            g.StartGame();
            var capture = new Capture();
            var match = new NativeMatch(capture.Send);
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
            if (wipeOnWave1)
                EngineEntity.FromCard(g.Player2, Cards.FromId("CS2_182"), zone: g.Player2.BoardZone); // 4/5 dies on Wave 1
            else
            {
                EngineEntity.FromCard(g.Player2, Cards.FromId("EX1_556"), zone: g.Player2.BoardZone); // Harvest Golem spawns 2/1 between waves
                EngineEntity.FromCard(g.Player2, Cards.FromId("EX1_561"), zone: g.Player2.BoardZone); // 8/8 takes 5 then 2 -> 8/1
            }
            var quake = Generic.DrawCard(g.Player1, Cards.FromId("ULD_181"));
            FlushHistory(match);
            capture.Packets.Clear();

            Check(g.Process(PlayCardTask.Any(g.Player1, quake)), "#983 play Earthquake");
            FlushHistory(match);
            var rows = NativeHistory(capture).ToArray();
            var powerStarts = rows.Select((row, idx) => (row, idx))
                .Where(x => x.row.HasPowerStart && x.row.PowerStart.Type == HistoryBlock.Type.POWER && x.row.PowerStart.Source == quake.Id)
                .ToArray();
            Check(powerStarts.Length == 2, $"#983 Earthquake must emit 2 sibling POWER blocks (got {powerStarts.Length})");
            Check(powerStarts[0].row.PowerStart.EffectIndex == 0 && powerStarts[1].row.PowerStart.EffectIndex == 1,
                "#983 Earthquake POWER blocks must use EffectIndex=0 (Primary) then EffectIndex=1 (Secondary)");
            int firstEnd = Array.FindIndex(rows, powerStarts[0].idx + 1, r => r.HasPowerEnd);
            Check(firstEnd > powerStarts[0].idx && firstEnd < powerStarts[1].idx,
                "#983 Primary POWER block must close before Secondary POWER block opens (not nested)");
            Check(rows.Skip(firstEnd + 1).Take(powerStarts[1].idx - firstEnd - 1)
                .Any(r => r.HasPowerStart && r.PowerStart.Type == HistoryBlock.Type.DEATHS),
                "#983 DEATHS block runs between Primary and Secondary Earthquake POWER blocks");
            if (!wipeOnWave1)
            {
                Check(g.Player2.BoardZone.Count == 1 && g.Player2.BoardZone[0].Health == 1
                    && g.Player2.GraveyardZone.Any(m => m.Card.Id == "skele21"),
                    "#983 Wave 2 kills Harvest Golem Deathrattle summon and drops Alexstrasza to 1 HP");
            }
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
                .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
            Check(faults.All(f => f.Rule != "R7"), "#983 Earthquake passes R7 admission: " + string.Join("; ", faults));
            capture.SerializeAll();
        }
    }

    // #814: Playing a crafted Poisonous+Elusive Zombeast (DRG_066 + ICC_419) into opponent Explosive Runes (LOOT_101)
    // deduplicates repeated Elusive text and completes Secret trigger + Zombeast death cleanly under R7.
    private static void ExplosiveRunesPoisonousZombeast()
    {
        var g = new EngineGame(new GameConfig {
            RandomSeed = 814, StartPlayer = 1, Shuffle = false, SkipMulligan = true,
            History = true, Logging = false, FormatType = FormatType.FT_WILD,
            Player1HeroClass = CardClass.HUNTER, Player2HeroClass = CardClass.MAGE,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList()
        });
        g.StartGame();
        var capture = new Capture();
        var match = new NativeMatch(capture.Send);
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, g);

        // Bot plays Explosive Runes on its turn, then passes back to Human.
        Check(g.Process(EndTurnTask.Any(g.Player1)), "#814 pass to Bot");
        g.Player2.BaseMana = 10; g.Player2.UsedMana = 0;
        var runes = (EngineSpell)Generic.DrawCard(g.Player2, Cards.FromId("LOOT_101"));
        Check(g.Process(PlayCardTask.Spell(g.Player2, runes)), "#814 Bot plays Explosive Runes");
        Check(g.Process(EndTurnTask.Any(g.Player2)), "#814 pass back to Human");

        var zombeastDef = EngineCard.CreateZombeastCard(Cards.FromId("DRG_066"), Cards.FromId("ICC_419"));
        Check(zombeastDef.Cost == 5 && zombeastDef.ATK == 6 && zombeastDef.Health == 4
            && zombeastDef.Poisonous
            && (zombeastDef[BonusEffects.Elusive] == 1 || zombeastDef[GameTag.CANT_BE_TARGETED_BY_SPELLS] == 1)
            && zombeastDef.Text.Split(new[] { '\n' }).Count(line => line.Trim() == "<b>Elusive</b>") == 1,
            "#814 crafted 5m 6/4 Poisonous+Elusive Zombeast deduplicates Elusive text");
        var zombeast = (Minion)Generic.DrawCard(g.Player1, zombeastDef);
        g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
        FlushHistory(match);
        capture.Packets.Clear();

        int heroBefore = g.Player1.Hero.Damage;
        Check(g.Process(PlayCardTask.Minion(g.Player1, zombeast, 0)), "#814 play Poisonous Zombeast into Explosive Runes");
        FlushHistory(match);
        Check(zombeast.Zone == g.Player1.GraveyardZone && runes.Zone == g.Player2.GraveyardZone
            && g.Player1.Hero.Damage == heroBefore + 2,
            "#814 Explosive Runes kills 4-HP Zombeast and deals 2 excess damage to hero");
        var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
            .Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
        Check(faults.All(f => f.Rule != "R7"), "#814 Explosive Runes + Zombeast passes R7 admission: " + string.Join("; ", faults));
        capture.SerializeAll();
    }
}
