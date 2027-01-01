using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

namespace TransportInvariants;
using Entity = SabberStoneCore.Model.Entities.Entity;
using Game = SabberStoneCore.Model.Game;
using Zone = SabberStoneCore.Enums.Zone;

internal static class WirePresentationTransportProof
{
    private static void Check(bool condition, string message) => SelfChecks.Check(condition, "WirePresentationTransport: " + message);

    private static PowerHistoryData[] Rows(NativeSession session, int since = 0) =>
        session.Packets.Skip(since).Where(p => p.Id == 19).SelectMany(p =>
        {
            var history = new PegasusGame.PowerHistory();
            using var stream = new MemoryStream(Convert.FromBase64String(p.Base64));
            history.Deserialize(stream);
            return history.List;
        }).ToArray();

    internal static void Run()
    {
        ProveKiljaedenPortalVisualAndPrivacy();
        ProveStarshipEntityDefHoverBadges();
        ProveTwoBuffedDamagedStarshipsThroughResetGame();
        ProveSweetDreamsHistoryBlockAndTwoBeatWire();
        ProveShadowflameStalkerNineCardHandSweetDreamsOrder();
        ProveBrannXaviusSweetDreamsFirstPickTransport();
        Console.WriteLine("PASS transport wire-presentation proofs (#972 Kil'jaeden portal/privacy, #970 Starship EntityDef hover badges + multi-ship reset, #984 Xavius/FIR_924/Brann Sweet Dreams)");
    }

    // #972: Kil'jaeden (GDB_145) activates Hero tag 3808 (DEMON_PORTAL_DECK), keeps GDB_145e public for deck tooltip
    // TAG_SCRIPT_DATA_NUM_2 growth, transfers 3808 across hero swaps, clears 3808 on match end, and leaks 0 deck/portal names.
    private static void ProveKiljaedenPortalVisualAndPrivacy()
    {
        foreach (int seat in new[] { 1, 2 })
        {
            var p1Deck = Enumerable.Range(0, 30).Select(i => Cards.FromId(i % 2 == 0 ? "CS2_182" : "CS2_231")).ToList();
            var p2Deck = Enumerable.Range(0, 30).Select(i => Cards.FromId(i % 2 == 0 ? "EX1_028" : "CS2_172")).ToList();
            var game = new Game(new GameConfig
            {
                RandomSeed = 972 + seat,
                StartPlayer = seat,
                Shuffle = false,
                SkipMulligan = true,
                History = true,
                Logging = false,
                FormatType = FormatType.FT_WILD,
                Player1HeroClass = CardClass.WARLOCK,
                Player2HeroClass = CardClass.WARLOCK,
                Player1Deck = p1Deck,
                Player2Deck = p2Deck,
            });
            game.StartGame();
            NativeSession session = null;
            var match = new NativeMatch((id, packet) => session.Receive(id, packet));
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            session = new NativeSession(match);

            void Flush(bool checkInvariants = true)
            {
                session.Flush();
                game.PowerHistory.Last.Clear();
                var zones = ZoneStateOracle.Compare(game, session.Client, match.WireReturnId).ToArray();
                Check(zones.Length == 0, $"Kil'jaeden seat {seat} ZoneStateOracle: " + string.Join("; ", zones));
                if (checkInvariants && game.State == State.RUNNING)
                {
                    var inv = Invariants.Compare(game, session.Client).ToArray();
                    Check(inv.Length == 0, $"Kil'jaeden seat {seat} Invariants: " + string.Join("; ", inv.Select(v => $"{v.Entity}:{v.Tag}({v.Expected}!={v.Shown})")));
                }
            }

            Flush();
            var owner = seat == 1 ? game.Player1 : game.Player2;
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            var retiredDeckIds = owner.DeckZone.Select(e => e.Id).ToHashSet();
            var kj = Entity.FromCard(owner, Cards.FromId("GDB_145"), zone: owner.HandZone);
            Flush();

            int playStart = session.Packets.Count;
            Check(game.Process(PlayCardTask.Any(owner, kj)), $"seat {seat}: play GDB_145");
            Flush();

            var playRows = Rows(session, playStart);
            var portalIds = owner.DeckZone.Select(e => e.Id).ToHashSet();
            Check(portalIds.Count == 30, $"seat {seat}: 30 portal Demons in deck");

            // Privacy: zero retired deck cards revealed, zero generated portal Demons named before draw.
            foreach (var row in playRows)
            {
                var snap = row.FullEntity ?? row.ShowEntity ?? row.ChangeEntity;
                if (snap == null) continue;
                if (retiredDeckIds.Contains(snap.Entity))
                    Check(string.IsNullOrEmpty(snap.Name), $"seat {seat}: retired deck card {snap.Entity} leaked {snap.Name}");
                if (portalIds.Contains(snap.Entity))
                    Check(string.IsNullOrEmpty(snap.Name), $"seat {seat}: portal Demon {snap.Entity} leaked {snap.Name} at creation");
            }
            Check(portalIds.All(id => session.Client.Entities[id].CardId == ""
                && session.Client.Entities[id].Get(GameTag.ZONE) == (int)Zone.DECK),
                $"seat {seat}: all 30 portal Demons remain anonymous in client ZoneDeck");

            // Pass 1 Finding #1: Non-Rewind RESET_GAME (hot-seat / scenario reset) must also keep retired deck cards anonymous!
            int resetCursor = session.Packets.Count;
            var resetEntries = new List<SabberStoneCore.Kettle.IPowerHistoryEntry>
            {
                SabberStoneCore.Kettle.PowerHistoryBuilder.BlockStart(BlockType.GAME_RESET, owner.Id, "", -1, 0),
                SabberStoneCore.Kettle.PowerHistoryBuilder.ResetGame(game, sourceIsRewind: false),
            };
            resetEntries.AddRange(game.IdEntityDic.Values.Select(e => SabberStoneCore.Kettle.PowerHistoryBuilder.FullEntity(e, reset: true)));
            resetEntries.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockEnd());
            session.Invoke("SendHistory", resetEntries);
            var resetViolations = Invariants.CompareReset(game, session.Client).ToArray();
            Check(resetViolations.Length == 0, $"seat {seat}: Kil'jaeden CompareReset clean: " + string.Join("; ", resetViolations));
            Check(retiredDeckIds.All(id => session.Client.Entities[id].CardId == ""),
                $"seat {seat}: retired Kil'jaeden deck cards remain anonymous across non-Rewind RESET_GAME");
            Check(Rows(session, resetCursor).All(r => (r.FullEntity ?? r.ShowEntity ?? r.ChangeEntity) is not { } s
                || !retiredDeckIds.Contains(s.Entity) || string.IsNullOrEmpty(s.Name)),
                $"seat {seat}: zero retired Kil'jaeden deck names emitted in RESET_GAME snapshot");

            // Portal visual & tooltip tags: Hero tag 3808 == 1, public GDB_145e enchantment with growth on TAG_SCRIPT_DATA_NUM_2.
            var portalEnchant = owner.AppliedEnchantments.Single(e => e.Card.Id == "GDB_145e");
            Check(session.Client.Entities[owner.Hero.Id].Get((GameTag)3808) == 1,
                $"seat {seat}: Hero carries DEMON_PORTAL_DECK (3808=1)");
            Check(session.Client.Entities[portalEnchant.Id].CardId == "GDB_145e",
                $"seat {seat}: GDB_145e is a public player enchantment for tooltip lookup");

            // Turn end increments GDB_145e TAG_SCRIPT_DATA_NUM_2 (+2) publicly for both seats.
            Check(game.Process(EndTurnTask.Any(owner)), $"seat {seat}: end turn after Kil'jaeden");
            Flush();
            Check(session.Client.Entities[portalEnchant.Id].Get(GameTag.TAG_SCRIPT_DATA_NUM_2) == 2,
                $"seat {seat}: GDB_145e TAG_SCRIPT_DATA_NUM_2 increments to 2 on wire");

            // Hero replacement (Lord Jaraxxus CORE_EX1_323) transfers 3808 from old hero to new hero.
            Check(game.Process(EndTurnTask.Any(owner.Opponent)), $"seat {seat}: return to owner turn");
            Flush();
            int oldHeroId = owner.Hero.Id;
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            while (owner.HandZone.Count >= 9) owner.SetasideZone.Add(owner.HandZone.Remove(owner.HandZone[0]));
            var jaraxxus = Entity.FromCard(owner, Cards.FromId("CORE_EX1_323"), zone: owner.HandZone);
            Flush();
            Check(game.Process(PlayCardTask.Any(owner, jaraxxus)), $"seat {seat}: play Jaraxxus hero card");
            Flush();
            Check(owner.Hero.Id != oldHeroId
                && session.Client.Entities[owner.Hero.Id].Get((GameTag)3808) == 1
                && session.Client.Entities[oldHeroId].Get((GameTag)3808) == 0,
                $"seat {seat}: DEMON_PORTAL_DECK (3808) transfers to new hero and clears on retired hero");

            // Match completion clears 3808=0 so persistent portal shuts down cleanly.
            Check(game.Process(ConcedeTask.Any(owner)), $"seat {seat}: concede");
            Flush();
            Check(session.Client.Entities[owner.Hero.Id].Get((GameTag)3808) == 0,
                $"seat {seat}: DEMON_PORTAL_DECK (3808) clears to 0 at match end");
        }
    }

    // #970: Unlaunched and launched Starships keep ClientEntity.Def updated with assembled COST/ATK/HEALTH,
    // HIDE_COST=0, 3471=0, 3472=0, and IGNORE_HIDE_STATS_FOR_BIG_CARD (1 on launchpad, 0 after launch).
    private static void ProveStarshipEntityDefHoverBadges()
    {
        foreach (int seat in new[] { 1, 2 })
        {
            var filler = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
            var game = new Game(new GameConfig
            {
                RandomSeed = 970 + seat,
                StartPlayer = seat,
                Shuffle = false,
                SkipMulligan = true,
                History = true,
                Logging = false,
                FormatType = FormatType.FT_WILD,
                Player1HeroClass = CardClass.DEMONHUNTER,
                Player2HeroClass = CardClass.WARRIOR,
                Player1Deck = filler.ToList(),
                Player2Deck = filler.ToList(),
            });
            game.StartGame();
            NativeSession session = null;
            var match = new NativeMatch((id, packet) => session.Receive(id, packet));
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            session = new NativeSession(match);
            void Flush() { session.Flush(); game.PowerHistory.Last.Clear(); }
            Flush();

            var owner = seat == 1 ? game.Player1 : game.Player2;
            owner.BaseMana = 10;
            var piece1 = (Minion)Entity.FromCard(owner, Cards.FromId("GDB_100"), zone: owner.BoardZone); // 4-mana 3/4
            Flush();
            piece1.Destroy();
            game.DeathProcessingAndAuraUpdate();
            Flush();

            var pad = StarshipRules.BuildingStarship(owner);
            var def1 = session.Client.Entities[pad.Id].Def;
            Check(def1.GetValueOrDefault((int)GameTag.COST, -1) == 4
                && def1.GetValueOrDefault((int)GameTag.ATK, -1) == 3
                && def1.GetValueOrDefault((int)GameTag.HEALTH, -1) == 4
                && def1.GetValueOrDefault((int)GameTag.HIDE_COST, -1) == 0
                && def1.GetValueOrDefault(3471, -1) == 0
                && def1.GetValueOrDefault(3472, -1) == 0
                && def1.GetValueOrDefault((int)GameTag.IGNORE_HIDE_STATS_FOR_BIG_CARD, -1) == 1,
                $"seat {seat}: 1-piece unlaunched Starship EntityDef has 4/3/4 and HIDE_*=0, IGNORE_HIDE_STATS_FOR_BIG_CARD=1");

            // Add 2nd piece (SC_403a: 1-mana 2/1) -> ChangeDef updates EntityDef to 5-mana 5/5!
            var piece2 = (Minion)Entity.FromCard(owner, Cards.FromId("SC_403a"), zone: owner.BoardZone);
            Flush();
            piece2.Destroy();
            game.DeathProcessingAndAuraUpdate();
            Flush();
            Check(def1.GetValueOrDefault((int)GameTag.COST, -1) == 5
                && def1.GetValueOrDefault((int)GameTag.ATK, -1) == 5
                && def1.GetValueOrDefault((int)GameTag.HEALTH, -1) == 5
                && def1.GetValueOrDefault((int)GameTag.IGNORE_HIDE_STATS_FOR_BIG_CARD, -1) == 1,
                $"seat {seat}: 2-piece unlaunched Starship EntityDef updates via ChangeDef to 5/5/5");

            // Launch Starship -> ChangeDef clears IGNORE_HIDE_STATS_FOR_BIG_CARD to 0 while keeping assembled 5/5/5 baseline!
            owner.UsedMana = 0;
            Check(StarshipRules.Launch(owner, pad, free: false), $"seat {seat}: launch Starship");
            Flush();
            Check(def1.GetValueOrDefault((int)GameTag.COST, -1) == 5
                && def1.GetValueOrDefault((int)GameTag.ATK, -1) == 5
                && def1.GetValueOrDefault((int)GameTag.HEALTH, -1) == 5
                && def1.GetValueOrDefault((int)GameTag.HIDE_COST, -1) == 0
                && def1.GetValueOrDefault(3471, -1) == 0
                && def1.GetValueOrDefault(3472, -1) == 0
                && def1.GetValueOrDefault((int)GameTag.IGNORE_HIDE_STATS_FOR_BIG_CARD, -1) == 0,
                $"seat {seat}: launched Starship EntityDef clears IGNORE_HIDE_STATS_FOR_BIG_CARD=0 and retains 5/5/5 baseline");
        }
    }

    // Pass 1 Finding #6: Two buffed and damaged Starships reconstructed through RESET_GAME must each receive their
    // ChangeDef tags strictly AFTER their own FULL_ENTITY snapshot (never before due to stale InsertRange anchors),
    // keeping assembled baseline EntityDef stats while entity tags retain buffed/damaged values.
    private static void ProveTwoBuffedDamagedStarshipsThroughResetGame()
    {
        var filler = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            RandomSeed = 9706,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            History = true,
            Logging = false,
            FormatType = FormatType.FT_WILD,
            Player1HeroClass = CardClass.PALADIN,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = filler.ToList(),
            Player2Deck = filler.ToList(),
        });
        game.StartGame();
        NativeSession session = null;
        var match = new NativeMatch((id, packet) => session.Receive(id, packet));
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        session = new NativeSession(match);
        void Flush() { session.Flush(); game.PowerHistory.Last.Clear(); }
        Flush();

        var p1 = game.Player1;
        p1.BaseMana = 10;

        // Ship 1: launched 4-mana 3/4 (GDB_100), buffed +4/+4 (VAC_915e -> 7/8) and damaged for 2 (7/6).
        var s1Piece = (Minion)Entity.FromCard(p1, Cards.FromId("GDB_100"), zone: p1.BoardZone);
        Flush();
        s1Piece.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Flush();
        var ship1 = StarshipRules.BuildingStarship(p1);
        p1.UsedMana = 0;
        Check(StarshipRules.Launch(p1, ship1, free: false), "launch ship1");
        Generic.AddEnchantmentBlock(game, Cards.FromId("VAC_915e"), p1.Hero, ship1);
        ship1.Damage = 2;
        Flush();

        // Ship 2: unlaunched 1-mana 2/1 (SC_403a) + 5-mana 5/4 (GDB_466) -> assembled 6-mana 7/5, plus a hand/aura buff on board
        // or direct stat buff (+4/+4 on launched ship2 -> 11/9 damaged by 3 -> 11/6) so BOTH ships need ChangeDef corrections on reset!
        var s2PieceA = (Minion)Entity.FromCard(p1, Cards.FromId("SC_403a"), zone: p1.BoardZone);
        var s2PieceB = (Minion)Entity.FromCard(p1, Cards.FromId("GDB_466"), zone: p1.BoardZone);
        Flush();
        s2PieceA.Destroy();
        s2PieceB.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Flush();
        var ship2 = StarshipRules.BuildingStarship(p1);
        p1.UsedMana = 0;
        Check(StarshipRules.Launch(p1, ship2, free: false), "launch ship2");
        Generic.AddEnchantmentBlock(game, Cards.FromId("VAC_915e"), p1.Hero, ship2);
        ship2.Damage = 3;
        Flush();

        // Also build a 3rd unlaunched Starship on board so launchpad IGNORE_HIDE_STATS_FOR_BIG_CARD=1 is tested in the same reset!
        var s3Piece = (Minion)Entity.FromCard(p1, Cards.FromId("SC_403a"), zone: p1.BoardZone);
        Flush();
        s3Piece.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Flush();
        var ship3 = StarshipRules.BuildingStarship(p1);

        // Emit a full RESET_GAME block on a fresh client reset and verify every ChangeDef follows its own FULL_ENTITY!
        int resetCursor = session.Packets.Count;
        var reset = new List<SabberStoneCore.Kettle.IPowerHistoryEntry>
        {
            SabberStoneCore.Kettle.PowerHistoryBuilder.BlockStart(BlockType.GAME_RESET, p1.Id, "", -1, 0),
            SabberStoneCore.Kettle.PowerHistoryBuilder.ResetGame(game),
        };
        reset.AddRange(game.IdEntityDic.Values.Select(e => SabberStoneCore.Kettle.PowerHistoryBuilder.FullEntity(e, reset: true)));
        reset.Add(SabberStoneCore.Kettle.PowerHistoryBuilder.BlockEnd());
        session.Invoke("SendHistory", reset);

        var resetRows = Rows(session, resetCursor);
        foreach (int shipId in new[] { ship1.Id, ship2.Id, ship3.Id })
        {
            int fullIdx = Array.FindIndex(resetRows, r => r.HasFullEntity && r.FullEntity.Entity == shipId);
            int firstChangeDef = Array.FindIndex(resetRows, r => r.HasTagChange && r.TagChange.Entity == shipId && r.TagChange.ChangeDef);
            Check(fullIdx >= 0 && (firstChangeDef < 0 || firstChangeDef > fullIdx),
                $"Starship {shipId} ChangeDef ({firstChangeDef}) must never precede its own FULL_ENTITY ({fullIdx})");
        }

        // Verify assembled baseline EntityDef vs buffed/damaged entity tags on both buffed/damaged ships + unlaunched ship3.
        var c1 = session.Client.Entities[ship1.Id];
        Check(c1.Def[(int)GameTag.ATK] == 3 && c1.Def[(int)GameTag.HEALTH] == 4 && c1.Def[(int)GameTag.COST] == 4
            && c1.Get(GameTag.ATK) == 7 && c1.Get(GameTag.HEALTH) == 8 && c1.Get(GameTag.DAMAGE) == 2,
            "ship1 keeps assembled 4/3/4 EntityDef and 7/8 (dmg 2) entity tags after RESET_GAME");

        var c2 = session.Client.Entities[ship2.Id];
        Check(c2.Def[(int)GameTag.ATK] == 7 && c2.Def[(int)GameTag.HEALTH] == 5 && c2.Def[(int)GameTag.COST] == 6
            && c2.Get(GameTag.ATK) == 11 && c2.Get(GameTag.HEALTH) == 9 && c2.Get(GameTag.DAMAGE) == 3,
            "ship2 keeps assembled 6/7/5 EntityDef and 11/9 (dmg 3) entity tags after RESET_GAME");

        var c3 = session.Client.Entities[ship3.Id];
        Check(c3.Def[(int)GameTag.ATK] == 2 && c3.Def[(int)GameTag.HEALTH] == 1 && c3.Def[(int)GameTag.COST] == 1
            && c3.Def[(int)GameTag.IGNORE_HIDE_STATS_FOR_BIG_CARD] == 1,
            "unlaunched ship3 keeps 1/2/1 EntityDef with IGNORE_HIDE_STATS_FOR_BIG_CARD=1 after RESET_GAME");

        var resetInv = Invariants.CompareReset(game, session.Client).ToArray();
        Check(resetInv.Length == 0, "multi-Starship RESET_GAME CompareReset clean: " + string.Join("; ", resetInv));
    }

    // #984: Xavius (EDR_856) and sibling Dark Gift discoverers keep PLAY open across the choice and hoist Sweet Dreams'
    // hand-to-deck TRIGGER relocation after BLOCK_END(PLAY), with zero opponent privacy leaks.
    private static void ProveSweetDreamsHistoryBlockAndTwoBeatWire()
    {
        foreach (bool opponent in new[] { false, true })
        {
            var game = OfflinePoolTestRecipes.NewGame(opponent, hero: CardClass.WARRIOR);
            NativeSession session = null;
            var match = new NativeMatch((id, packet) => session.Receive(id, packet));
            typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
            session = new NativeSession(match);
            session.Flush();
            game.PowerHistory.Last.Clear();

            var player = game.CurrentPlayer;
            player.BaseMana = 10;
            player.UsedMana = 0;
            while (player.HandZone.Count >= 8) player.SetasideZone.Add(player.HandZone.Remove(player.HandZone[0]));
            var xavius = Entity.FromCard(player, Cards.FromId("EDR_856"), zone: player.HandZone);
            session.Flush();
            game.PowerHistory.Last.Clear();

            int playPacketCursor = session.Packets.Count;
            game.SetRandomSeed(22); // Seed 22 grants Sweet Dreams (EDR_100t8) to the first offer.
            Check(game.Process(PlayCardTask.Any(player, xavius)), $"opponent={opponent}: play Xavius");
            session.Flush();
            session.PublishDecision(player);

            var playRows = Rows(session, playPacketCursor);
            int openDepth = 0;
            foreach (var r in playRows)
            {
                if (r.HasPowerStart) openDepth++;
                else if (r.HasPowerEnd) openDepth--;
            }
            Check(openDepth == 1 && playRows.First(r => r.HasPowerStart).PowerStart.Type == HistoryBlock.Type.PLAY,
                $"opponent={opponent}: Xavius PLAY block stays open across choice prompt (depth=1)");

            int pick = player.Choice.Choices[0];
            Check(game.IdEntityDic[game.IdEntityDic[pick][GameTag.DARK_GIFT_ENTITY]].Card.Id == "EDR_100t8",
                "seed 22 first offer is Sweet Dreams");
            int answerPacketCursor = session.Packets.Count;
            game.PowerHistory.Last.Clear();
            session.Process(ChooseTask.Pick(player, pick));

            var allRows = Rows(session, playPacketCursor);
            int totalDepth = 0;
            foreach (var r in allRows)
            {
                if (r.HasPowerStart) totalDepth++;
                else if (r.HasPowerEnd) { totalDepth--; Check(totalDepth >= 0, "no unmatched PowerEnd"); }
            }
            Check(totalDepth == 0, $"opponent={opponent}: Xavius PLAY + choice blocks close cleanly to depth 0");

            var answerRows = Rows(session, answerPacketCursor);
            int handMove = Array.FindIndex(answerRows, r => r.HasTagChange && r.TagChange.Entity == pick
                && r.TagChange.Tag == (int)GameTag.ZONE && r.TagChange.Value == (int)Zone.HAND);
            // Find the unmatched PowerEnd closing Xavius's PLAY block in answerRows.
            int ansDepth = 0, playClose = -1;
            for (int i = 0; i < answerRows.Length; i++)
            {
                if (answerRows[i].HasPowerStart) ansDepth++;
                else if (answerRows[i].HasPowerEnd)
                {
                    ansDepth--;
                    if (ansDepth == -1) { playClose = i; break; }
                }
            }
            int relocTrigger = Array.FindIndex(answerRows, r => r.HasPowerStart
                && r.PowerStart.Type == HistoryBlock.Type.TRIGGER && r.PowerStart.Source == player.Id);
            int deckMove = Array.FindIndex(answerRows, r => r.HasTagChange && r.TagChange.Entity == pick
                && r.TagChange.Tag == (int)GameTag.ZONE && r.TagChange.Value == (int)Zone.DECK);
            int hideRow = Array.FindIndex(answerRows, r => r.HasHideEntity && r.HideEntity.Entity == pick
                && r.HideEntity.Zone == (int)Zone.DECK);

            Check(handMove >= 0 && playClose > handMove && relocTrigger > playClose && deckMove > relocTrigger && hideRow >= deckMove,
                $"opponent={opponent}: Xavius closes PLAY while card is in HAND, then runs TRIGGER(HAND->DECK + HIDE)");

            if (opponent)
            {
                Check(answerRows.All(r => (r.FullEntity ?? r.ShowEntity ?? r.ChangeEntity)?.Entity != pick
                        || string.IsNullOrEmpty((r.FullEntity ?? r.ShowEntity ?? r.ChangeEntity).Name)),
                    "opponent Xavius + Sweet Dreams leaks zero card identities");
            }
            else
            {
                Check(answerRows.Take(playClose).Any(r => r.HasShowEntity && r.ShowEntity.Entity == pick && !string.IsNullOrEmpty(r.ShowEntity.Name)),
                    "friendly Xavius reveals discovered +4/+5 card inside PLAY before PLAY closes");
            }

            var zones = ZoneStateOracle.Compare(game, session.Client, match.WireReturnId).ToArray();
            Check(zones.Length == 0, $"opponent={opponent}: Xavius ZoneStateOracle clean: " + string.Join("; ", zones));
        }
    }

    // Pass 1 Finding #4: Shadowflame Stalker (FIR_924) played from a 10-card hand (9 cards remaining in hand during Battlecry)
    // picking Sweet Dreams must move the original chosen Demon out of HAND to DECK BEFORE creating its copy at HAND slot 10,
    // never occupying slot 10 twice while still deferring HIDE_ENTITY until after BLOCK_END(PLAY).
    private static void ProveShadowflameStalkerNineCardHandSweetDreamsOrder()
    {
        var game = OfflinePoolTestRecipes.NewGame(opponent: false, hero: CardClass.WARLOCK);
        NativeSession session = null;
        var match = new NativeMatch((id, packet) => session.Receive(id, packet));
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        session = new NativeSession(match);
        session.Flush();
        game.PowerHistory.Last.Clear();

        var player = game.CurrentPlayer;
        player.BaseMana = 10;
        player.UsedMana = 0;
        while (player.HandZone.Count > 0) player.SetasideZone.Add(player.HandZone.Remove(player.HandZone[0]));
        for (int i = 0; i < 9; i++)
            Entity.FromCard(player, Cards.FromId("CS2_182"), zone: player.HandZone);
        var stalker = Entity.FromCard(player, Cards.FromId("FIR_924"), zone: player.HandZone);
        Check(player.HandZone.Count == 10, "start with 10-card hand (9 cards left once FIR_924 enters PLAY)");
        session.Flush();
        game.PowerHistory.Last.Clear();

        // Find a seed that pairs an offer of FIR_924 with Sweet Dreams (EDR_100t8).
        int sweetPick = 0;
        for (int seed = 1; seed <= 200; seed++)
        {
            var probe = game.CloneExact();
            probe.SetRandomSeed(seed);
            var probePlayer = probe.CurrentPlayer;
            var probeStalker = probe.IdEntityDic[stalker.Id];
            if (probe.Process(PlayCardTask.Any(probePlayer, probeStalker)) && probePlayer.Choice != null)
            {
                int hit = probePlayer.Choice.Choices.FirstOrDefault(id =>
                    probe.IdEntityDic.TryGetValue(probe.IdEntityDic[id][GameTag.DARK_GIFT_ENTITY], out var sp) && sp.Card.Id == "EDR_100t8");
                if (hit != 0)
                {
                    game.SetRandomSeed(seed);
                    break;
                }
            }
        }

        Check(game.Process(PlayCardTask.Any(player, stalker)), "play FIR_924 from 10-card hand");
        Check(player.HandZone.Count == 9, "9 cards in hand while FIR_924 choice is pending");
        session.Flush();
        session.PublishDecision(player);

        sweetPick = player.Choice.Choices.First(id =>
            game.IdEntityDic[game.IdEntityDic[id][GameTag.DARK_GIFT_ENTITY]].Card.Id == "EDR_100t8");
        int answerCursor = session.Packets.Count;
        game.PowerHistory.Last.Clear();
        session.Process(ChooseTask.Pick(player, sweetPick));

        Check(player.HandZone.Count == 10 && player.DeckZone.Last().Id == sweetPick,
            "FIR_924 + Sweet Dreams moved original to top of DECK and placed copy at 10th hand slot");
        int copyId = player.HandZone[9].Id;
        Check(copyId != sweetPick, "10th hand card is the created copy");

        var rows = Rows(session, answerCursor);
        int origToHand = Array.FindIndex(rows, r => r.HasTagChange && r.TagChange.Entity == sweetPick
            && r.TagChange.Tag == (int)GameTag.ZONE && r.TagChange.Value == (int)Zone.HAND);
        int origToDeck = Array.FindIndex(rows, r => r.HasTagChange && r.TagChange.Entity == sweetPick
            && r.TagChange.Tag == (int)GameTag.ZONE && r.TagChange.Value == (int)Zone.DECK);
        int copyToHand = Array.FindIndex(rows, r =>
            (r.HasFullEntity && r.FullEntity.Entity == copyId
                && r.FullEntity.Tags.Any(t => t.Name == (int)GameTag.ZONE && t.Value == (int)Zone.HAND))
            || (r.HasTagChange && r.TagChange.Entity == copyId
                && r.TagChange.Tag == (int)GameTag.ZONE && r.TagChange.Value == (int)Zone.HAND));
        int depth = 0, playClose = -1;
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i].HasPowerStart) depth++;
            else if (rows[i].HasPowerEnd)
            {
                depth--;
                if (depth == -1) { playClose = i; break; }
            }
        }
        int hideOrig = Array.FindIndex(rows, r => r.HasHideEntity && r.HideEntity.Entity == sweetPick);

        Check(origToHand >= 0 && origToDeck > origToHand && copyToHand > origToDeck && playClose > copyToHand && hideOrig > playClose,
            $"FIR_924 9-card hand wire order must be orig->HAND ({origToHand}) < orig->DECK ({origToDeck}) < copy->HAND ({copyToHand}) < PLAY end ({playClose}) < HIDE orig ({hideOrig})");

        var zones = ZoneStateOracle.Compare(game, session.Client, match.WireReturnId).ToArray();
        Check(zones.Length == 0, "FIR_924 9-card hand ZoneStateOracle clean: " + string.Join("; ", zones));
        var inv = Invariants.Compare(game, session.Client).ToArray();
        Check(inv.Length == 0, "FIR_924 9-card hand Invariants clean: " + string.Join("; ", inv));
    }

    // Pass 1 Finding #5: Brann + Xavius (EDR_856) with Sweet Dreams on the 1st pick preserves the 1st pick's revealed
    // CardId across the intermediate choice packet until closing PLAY after the 2nd pick, while preserving exact deck ordering.
    private static void ProveBrannXaviusSweetDreamsFirstPickTransport()
    {
        var game = OfflinePoolTestRecipes.NewGame(opponent: false, hero: CardClass.WARRIOR);
        NativeSession session = null;
        var match = new NativeMatch((id, packet) => session.Receive(id, packet));
        typeof(NativeMatch).GetProperty(nameof(NativeMatch.Game)).SetValue(match, game);
        session = new NativeSession(match);
        session.Flush();
        game.PowerHistory.Last.Clear();

        var player = game.CurrentPlayer;
        player.BaseMana = 10;
        player.UsedMana = 0;
        while (player.HandZone.Count >= 7) player.SetasideZone.Add(player.HandZone.Remove(player.HandZone[0]));
        while (player.DeckZone.Count > 0) player.SetasideZone.Add(player.DeckZone.Remove(player.DeckZone[0]));
        var d1 = Entity.FromCard(player, Cards.FromId("CS2_182"), zone: player.DeckZone);
        var d2 = Entity.FromCard(player, Cards.FromId("CS2_231"), zone: player.DeckZone);
        var d3 = Entity.FromCard(player, Cards.FromId("EX1_028"), zone: player.DeckZone);
        var d4 = Entity.FromCard(player, Cards.FromId("CS2_182"), zone: player.DeckZone); // 3 distinct IDs -> SampleDeckOffers consumes 0 RNG for seed 22
        var brann = Entity.FromCard(player, Cards.FromId("LOE_077"), zone: player.BoardZone);
        var xavius = Entity.FromCard(player, Cards.FromId("EDR_856"), zone: player.HandZone);
        session.Flush();
        game.PowerHistory.Last.Clear();

        game.SetRandomSeed(22); // First offer gets Sweet Dreams (EDR_100t8).
        Check(game.Process(PlayCardTask.Any(player, xavius)), "play Xavius with Brann");
        session.Flush();
        session.PublishDecision(player);

        int pick1 = player.Choice.Choices[0];
        Check(game.IdEntityDic[game.IdEntityDic[pick1][GameTag.DARK_GIFT_ENTITY]].Card.Id == "EDR_100t8",
            "Brann 1st pick has Sweet Dreams");

        int pkt1Cursor = session.Packets.Count;
        game.PowerHistory.Last.Clear();
        session.Process(ChooseTask.Pick(player, pick1));
        session.PublishDecision(player);

        // After 1st pick (intermediate packet, PLAY still open): pick1 moved to DECK, and its CardId is still shown for HistoryManager!
        Check(session.Client.Entities[pick1].Get(GameTag.ZONE) == (int)Zone.DECK
            && !string.IsNullOrEmpty(session.Client.Entities[pick1].CardId),
            "after 1st Brann pick, pick1 is in DECK and retains its revealed CardId while PLAY stays open");
        var midZones = ZoneStateOracle.Compare(game, session.Client, match.WireReturnId).ToArray();
        Check(midZones.Length == 0, "intermediate Brann choice ZoneStateOracle clean: " + string.Join("; ", midZones));

        // 2nd pick: pick a different minion; if 2nd pick also has Sweet Dreams, verify both end up hidden in DECK in exact top-of-deck order!
        int pick2 = player.Choice.Choices.First(id => id != pick1);
        bool pick2Sweet = game.IdEntityDic[game.IdEntityDic[pick2][GameTag.DARK_GIFT_ENTITY]].Card.Id == "EDR_100t8";
        int pkt2Cursor = session.Packets.Count;
        game.PowerHistory.Last.Clear();
        session.Process(ChooseTask.Pick(player, pick2));

        var pkt2Rows = Rows(session, pkt2Cursor);
        int depth = 0, playClose = -1;
        for (int i = 0; i < pkt2Rows.Length; i++)
        {
            if (pkt2Rows[i].HasPowerStart) depth++;
            else if (pkt2Rows[i].HasPowerEnd)
            {
                depth--;
                if (depth == -1) { playClose = i; break; }
            }
        }
        int hidePick1 = Array.FindIndex(pkt2Rows, r => r.HasHideEntity && r.HideEntity.Entity == pick1);
        Check(playClose >= 0 && hidePick1 > playClose && session.Client.Entities[pick1].CardId == "",
            "pick1 stays revealed through closing PowerEnd(PLAY) and is hidden immediately afterwards");
        if (pick2Sweet)
        {
            Check(player.DeckZone[^2].Id == pick1 && player.DeckZone[^1].Id == pick2,
                "engine deck order places pick2 on top of pick1");
            int deckPick2 = Array.FindIndex(pkt2Rows, r => r.HasTagChange && r.TagChange.Entity == pick2
                && r.TagChange.Tag == (int)GameTag.ZONE && r.TagChange.Value == (int)Zone.DECK);
            Check(deckPick2 > playClose && session.Client.Entities[pick2].CardId == "",
                "2nd Sweet Dreams pick moves to DECK after pick1, preserving deck order");
        }
        else
        {
            Check(player.DeckZone[^1].Id == pick1, "pick1 remains on top of DeckZone after non-Sweet-Dreams 2nd pick");
        }

        var endZones = ZoneStateOracle.Compare(game, session.Client, match.WireReturnId).ToArray();
        Check(endZones.Length == 0, "final Brann + Xavius ZoneStateOracle clean: " + string.Join("; ", endZones));
        var endInv = Invariants.Compare(game, session.Client).ToArray();
        Check(endInv.Length == 0, "final Brann + Xavius Invariants clean: " + string.Join("; ", endInv));
    }
}
