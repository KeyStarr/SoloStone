using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static class WirePresentationBatchProof
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL WirePresentationBatchProof: " + message);
    }

    private static Game NewWildGame(CardClass p1Class = CardClass.PALADIN, CardClass p2Class = CardClass.WARLOCK, int seed = 986)
    {
        var filler = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = p1Class,
            Player2HeroClass = p2Class,
            Player1Deck = new List<Card>(filler),
            Player2Deck = new List<Card>(filler),
            FormatType = FormatType.FT_WILD,
            RandomSeed = seed,
            Shuffle = false,
            SkipMulligan = true,
            History = true,
            Logging = false,
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player2.BaseMana = 10;
        game.PowerHistory.Last.Clear();
        return game;
    }

    public static void Run()
    {
        ProveTitanAndOldGodPipBlockOrdering();
        ProveCthunOldGodPipBlockOrdering();
        ProveSweetDreamsTwoBeatRelocationBlock();
        ProveKiljaedenDeckPrivacyAndPortalCreation();
        ProveStarshipHideCostAndAssembledStats();
        ProveRazzleDazzlerAndSiblingHandCounters();
        ProveSancAzelAttackAndTransformHistory();
        ProveSancAzelDelayedExpiryAndCopiedLocation();
        Console.WriteLine("PASS WirePresentationBatchProof (#986, #984, #972, #970, #971, #980)");
    }

    // #986: TitanRules.Use and OldGodRules.Power emit SpentTag inside BlockStart(BlockType.POWER) .. BlockEnd().
    private static void ProveTitanAndOldGodPipBlockOrdering()
    {
        var g = NewWildGame(CardClass.PALADIN);
        var p = g.Player1;
        var titan = (Minion)Entity.FromCard(p, Cards.FromId("TTN_858"), zone: p.HandZone);
        Check(g.Process(PlayCardTask.Any(p, titan)), "play Amitus TTN_858");
        g.PowerHistory.Last.Clear();

        var opt = TitanRules.Options(p, titan).First(o => o.ChooseOne == 2);
        Check(g.Process(opt), "activate Titan ability 2 on summon turn");
        var entries = g.PowerHistory.Last.ToList();
        int powerStart = entries.FindIndex(e => e is PowerHistoryBlockStart bs && bs.BlockType == BlockType.POWER);
        int spentIdx = entries.FindIndex(e => e is PowerHistoryTagChange tc
            && tc.EntityId == titan.Id && tc.Tag == GameTag.TITAN_ABILITY_USED_2 && tc.Value == 1);
        int lockedIdx = entries.FindIndex(e => e is PowerHistoryTagChange tc
            && tc.Tag == TitanRules.AbilityLocked && tc.Value == 1);
        int powerEnd = entries.FindLastIndex(e => e is PowerHistoryBlockEnd);
        Check(powerStart >= 0 && spentIdx > powerStart && lockedIdx > powerStart && spentIdx < powerEnd && lockedIdx < powerEnd,
            "TitanRules.Use must emit SpentTag and AbilityLocked inside BlockStart(POWER)..BlockEnd()");

        // OldGodRules sweep: SpentTag emitted inside BlockStart(POWER)..BlockEnd().
        var g2 = NewWildGame(CardClass.MAGE);
        var p2 = g2.Player1;
        var god = (Minion)Entity.FromCard(p2, Cards.FromId("BE_784"), zone: p2.BoardZone);
        g2.PowerHistory.Last.Clear();
        Check(g2.Process(new ActivateOldGodTask(p2, god)), "open Old God choice");
        int pick = p2.Choice.Choices.Single(id => g2.IdEntityDic[id].Card.Id == "BE_784t2");
        g2.PowerHistory.Last.Clear();
        CoreCostProof.Answer(g2, pick);
        var ogEntries = g2.PowerHistory.Last.ToList();
        int ogPowerStart = ogEntries.FindIndex(e => e is PowerHistoryBlockStart bs && bs.BlockType == BlockType.POWER && bs.Source == pick);
        int ogSpent = ogEntries.FindIndex(e => e is PowerHistoryTagChange tc && tc.EntityId == god.Id
            && (tc.Tag == GameTag.TITAN_ABILITY_USED_1 || tc.Tag == GameTag.TITAN_ABILITY_USED_2
                || tc.Tag == GameTag.TITAN_ABILITY_USED_3 || tc.Tag == TitanRules.FourthUnavailable)
            && tc.Value == 1);
        int ogPowerEnd = ogEntries.FindLastIndex(e => e is PowerHistoryBlockEnd);
        Check(ogPowerStart >= 0 && ogSpent > ogPowerStart && ogSpent < ogPowerEnd,
            "OldGodRules.Power must emit SpentTag inside BlockStart(POWER)..BlockEnd()");
    }

    // Pass 1 Finding #3: C'Thun (BE_013) bypasses OldGodRules.Power via CthunRules.Resolve and must emit all 4 spent-pip
    // tags (including targeted Glare BE_013t3 and fourth ability BE_013t4) inside BlockStart(POWER)..BlockEnd().
    private static void ProveCthunOldGodPipBlockOrdering()
    {
        var expected = new (string AbilityCardId, GameTag PipTag, bool NeedsEnemyMinionTarget)[]
        {
            ("BE_013t1", GameTag.TITAN_ABILITY_USED_1, false),
            ("BE_013t2", GameTag.TITAN_ABILITY_USED_2, false),
            ("BE_013t6", GameTag.TITAN_ABILITY_USED_3, true), // Targeted Glare
            ("BE_013t4", TitanRules.FourthUnavailable, false), // Fourth ability (4790)
        };

        var g = NewWildGame(CardClass.WARRIOR, CardClass.MAGE);
        var p = g.Player1;
        var cthun = (Minion)Entity.FromCard(p, Cards.FromId("BE_013"), zone: p.BoardZone);
        for (int turn = 0; turn < expected.Length; turn++)
        {
            var (abilityCardId, pipTag, needsTarget) = expected[turn];
            Minion victim = null;
            if (needsTarget)
                victim = (Minion)Entity.FromCard(g.Player2, Cards.FromId("CS2_182"), zone: g.Player2.BoardZone);
            var ally = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.BoardZone);

            g.PowerHistory.Last.Clear();
            Check(g.Process(new ActivateOldGodTask(p, cthun)), $"BE_013 open choice for {abilityCardId}");
            int pick = p.Choice.Choices.Single(id => g.IdEntityDic[id].Card.Id == abilityCardId);
            g.PowerHistory.Last.Clear();
            CoreCostProof.Answer(g, pick);
            if (needsTarget)
            {
                Check(p.Choice != null && p.Choice.Choices.Contains(victim.Id), "BE_013t3 Glare opened enemy minion target prompt");
                g.PowerHistory.Last.Clear();
                CoreCostProof.Answer(g, victim.Id);
            }

            var entries = g.PowerHistory.Last.ToList();
            int powerStart = entries.FindIndex(e => e is PowerHistoryBlockStart bs && bs.BlockType == BlockType.POWER && bs.Source == pick);
            int spentIdx = entries.FindIndex(e => e is PowerHistoryTagChange tc
                && tc.EntityId == cthun.Id && tc.Tag == pipTag && tc.Value == 1);
            int powerEnd = entries.FindIndex(Math.Max(0, powerStart + 1), e => e is PowerHistoryBlockEnd);
            Check(cthun[pipTag] == 1 && powerStart >= 0 && spentIdx > powerStart && spentIdx < powerEnd,
                $"BE_013 {abilityCardId} must set {pipTag}=1 inside BlockStart(POWER)..BlockEnd()");

            // Advance round so C'Thun can activate its next ability on the following turn.
            if (turn + 1 < expected.Length)
            {
                Check(g.Process(EndTurnTask.Any(p)) && g.Process(EndTurnTask.Any(g.Player2)), "advance round for next BE_013 ability");
                p.BaseMana = 10; p.UsedMana = 0;
                if (ally.Zone == p.BoardZone) p.SetasideZone.Add(p.BoardZone.Remove(ally));
            }
        }
    }

    // #984: Sweet Dreams separates hand entry from hand->deck relocation via a dedicated TRIGGER block.
    private static void ProveSweetDreamsTwoBeatRelocationBlock()
    {
        var g = NewWildGame(CardClass.WARLOCK, seed: 22);
        var p = g.Player1;
        var xavius = (Minion)Entity.FromCard(p, Cards.FromId("EDR_856"), zone: p.HandZone);
        g.SetRandomSeed(22); // Seed 22 pairs first offer with EDR_100t8 Sweet Dreams.
        Check(g.Process(PlayCardTask.Any(p, xavius)), "play Xavius EDR_856");
        Check(p.Choice != null && p.Choice.Choices.Count > 0, "Xavius opened Dark Gift choice");
        int sweetPick = p.Choice.Choices.First(id =>
            g.IdEntityDic[g.IdEntityDic[id][GameTag.DARK_GIFT_ENTITY]].Card.Id == "EDR_100t8");
        g.PowerHistory.Last.Clear();
        CoreCostProof.Answer(g, sweetPick);

        var entries = g.PowerHistory.Last.ToList();
        int handTag = entries.FindIndex(e => e is PowerHistoryTagChange tc
            && tc.EntityId == sweetPick && tc.Tag == GameTag.ZONE && tc.Value == (int)Zone.HAND);
        int relocBlock = entries.FindIndex(handTag + 1, e => e is PowerHistoryBlockStart bs
            && bs.BlockType == BlockType.TRIGGER && bs.Source == p.Id && bs.EffectIndex == -1);
        int deckTag = entries.FindIndex(relocBlock + 1, e => e is PowerHistoryTagChange tc
            && tc.EntityId == sweetPick && tc.Tag == GameTag.ZONE && tc.Value == (int)Zone.DECK);
        int hideIdx = entries.FindIndex(deckTag + 1, e => e is PowerHistoryHideEntity he
            && he.EntityID == sweetPick && he.Zone == Zone.DECK);
        Check(handTag >= 0 && relocBlock > handTag && deckTag > relocBlock && hideIdx > deckTag,
            "Sweet Dreams emits ZONE=HAND before opening a separate TRIGGER block for ZONE=DECK + HIDE_ENTITY");
        Check(p.DeckZone.Last().Id == sweetPick, "Sweet Dreams placed chosen minion on top of DeckZone");
    }

    // #972: Kil'jaeden retires deck without SHOW_ENTITY leaks and creates 30 anonymous DECK FULL_ENTITYs.
    private static void ProveKiljaedenDeckPrivacyAndPortalCreation()
    {
        var g = NewWildGame(CardClass.WARLOCK);
        var p = g.Player1;
        var oldDeckIds = p.DeckZone.Select(e => e.Id).ToHashSet();
        var kj = (Minion)Entity.FromCard(p, Cards.FromId("GDB_145"), zone: p.HandZone);
        g.PowerHistory.Last.Clear();
        Check(g.Process(PlayCardTask.Any(p, kj)), "play Kil'jaeden GDB_145");

        var entries = g.PowerHistory.Last.ToList();
        Check(!entries.OfType<PowerHistoryShowEntity>().Any(se => oldDeckIds.Contains(se.Entity.Id)),
            "Kil'jaeden must not emit PowerHistoryShowEntity on retired unrevealed deck cards");
        Check(oldDeckIds.All(id => g.IdEntityDic[id].Zone == p.SetasideZone
                && g.IdEntityDic[id][CardStateBoundary.ReplacedHiddenZone] == (int)Zone.DECK),
            "retired deck cards moved cleanly to SetasideZone with ReplacedHiddenZone=DECK for reset/hot-seat privacy");

        var newDeckIds = p.DeckZone.Select(e => e.Id).ToHashSet();
        Check(newDeckIds.Count == 30 && !newDeckIds.Overlaps(oldDeckIds), "deck replaced with 30 fresh portal Demons");
        var portalFulls = entries.OfType<PowerHistoryFullEntity>().Where(fe => newDeckIds.Contains(fe.Entity.Id)).ToArray();
        Check(portalFulls.Length == 30 && portalFulls.All(fe => string.IsNullOrEmpty(fe.Entity.Name)
                && fe.Entity.Tags.TryGetValue(GameTag.ZONE, out int z) && z == (int)Zone.DECK),
            "all 30 generated portal Demons emit anonymous FULL_ENTITY directly at ZONE=DECK");
        Check(p.DeckZone.All(d => d[GameTag.CREATOR] == kj.Id), "portal Demons retain CREATOR = Kil'jaeden");
    }

    // #970: StarshipRules clears HIDE_COST=0 and computes exact assembled piece stats.
    private static void ProveStarshipHideCostAndAssembledStats()
    {
        var g = NewWildGame(CardClass.WARRIOR);
        var p = g.Player1;
        var p1 = (Minion)Entity.FromCard(p, Cards.FromId("GDB_100"), zone: p.BoardZone); // 4-mana 3/4
        var p2 = (Minion)Entity.FromCard(p, Cards.FromId("SC_403a"), zone: p.BoardZone); // 1-mana 2/1
        p1.Destroy();
        p2.Destroy();
        g.DeathProcessingAndAuraUpdate();

        var pad = StarshipRules.BuildingStarship(p);
        Check(pad != null && pad[GameTag.HIDE_COST] == 0
            && pad[StarshipRules.HideHealthNumberTag] == 0 && pad[StarshipRules.HideAttackNumberTag] == 0
            && pad[GameTag.IGNORE_HIDE_STATS_FOR_BIG_CARD] == 1,
            "unlaunched Starship clears HIDE_COST=0 alongside HIDE_HEALTH/ATTACK_NUMBER=0 and sets IGNORE_HIDE_STATS_FOR_BIG_CARD=1");
        var stats = StarshipRules.AssembledDefinitionStats(pad);
        int rev2 = StarshipRules.AssemblyRevision(pad);
        Check(stats == (5, 5, 5) && rev2 > 0, $"expected assembled Starship stats (5, 5, 5), got {stats}");
        Check(StarshipRules.AssembledDefinitionStats(pad) == (5, 5, 5), "cached AssembledDefinitionStats matches");

        var p3 = (Minion)Entity.FromCard(p, Cards.FromId("GDB_466"), zone: p.BoardZone); // 5-mana 5/4
        p3.Destroy();
        g.DeathProcessingAndAuraUpdate();
        Check(StarshipRules.AssemblyRevision(pad) > rev2 && StarshipRules.AssembledDefinitionStats(pad) == (10, 9, 10),
            "AssemblyRevision invalidates cached AssembledDefinitionStats when a 3rd piece is added");

        p.BaseMana = 10; p.UsedMana = 0;
        Check(StarshipRules.Launch(p, pad, free: false), "launch Starship");
        Check(pad[GameTag.HIDE_COST] == 0 && pad[GameTag.IGNORE_HIDE_STATS_FOR_BIG_CARD] == 0,
            "launched Starship retains HIDE_COST=0 and clears IGNORE_HIDE_STATS_FOR_BIG_CARD=0");

        var relaunched = StarshipRules.Relaunch(p, StarshipRules.LaunchedStarships(p).Single(), p.Hero);
        Check(relaunched != null && relaunched[GameTag.HIDE_COST] == 0
            && StarshipRules.AssembledDefinitionStats(relaunched) == (10, 9, 10),
            "relaunched Starship carries HIDE_COST=0 and (10, 9, 10) assembled stats");
    }

    // #971: Razzle-Dazzler (VAC_301) and siblings (VAC_942, VAC_304, DED_524, GDB_125) update TAG_SCRIPT_DATA_NUM_1 in hand.
    private static void ProveRazzleDazzlerAndSiblingHandCounters()
    {
        var g = NewWildGame(CardClass.SHAMAN);
        var p = g.Player1;
        while (p.HandZone.Count > 0) p.SetasideZone.Add(p.HandZone.Remove(p.HandZone[0]));

        var dazzler = Entity.FromCard(p, Cards.FromId("VAC_301"), zone: p.HandZone);
        var multicaster = Entity.FromCard(p, Cards.FromId("DED_524"), zone: p.HandZone);
        var pupil = Entity.FromCard(p, Cards.FromId("VAC_304"), zone: p.HandZone);
        var juggler = Entity.FromCard(p, Cards.FromId("VAC_942"), zone: p.HandZone);
        var healthstone = Entity.FromCard(p, Cards.FromId("GDB_125"), zone: p.HandZone);

        Check(dazzler[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && multicaster[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0
            && pupil[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && juggler[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0
            && healthstone[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0, "all dynamic hand counters start at 0");

        // Cast Fire spell targeting own hero (Fire school = 1 school; deals 3 damage to own hero; 1 spell while holding pupil).
        var frostbolt = Entity.FromCard(p, Cards.FromId("CS2_024"), zone: p.HandZone); // Frostbolt: Frost (3 dmg)
        p.BaseMana = 10; p.UsedMana = 0;
        Check(g.Process(PlayCardTask.Any(p, frostbolt, p.Hero)), "cast Frostbolt on own hero");
        Check(dazzler[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1 && multicaster[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1,
            "VAC_301 and DED_524 increment TAG_SCRIPT_DATA_NUM_1 to 1 after Frost spell");
        Check(pupil[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1, "VAC_304 increments TAG_SCRIPT_DATA_NUM_1 to 1 spell held");
        Check(juggler[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3 && healthstone[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3,
            "VAC_942 and GDB_125 track 3 hero damage taken this turn");

        // Cast Fireball on own hero (Fire school = 2nd distinct school; +6 hero damage -> 9 total; 2nd spell held).
        var fireball = Entity.FromCard(p, Cards.FromId("CS2_029"), zone: p.HandZone);
        p.UsedMana = 0;
        Check(g.Process(PlayCardTask.Any(p, fireball, p.Hero)), "cast Fireball on own hero");
        Check(dazzler[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2 && multicaster[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2,
            "VAC_301 and DED_524 increment TAG_SCRIPT_DATA_NUM_1 to 2 after Fire spell");
        Check(pupil[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2, "VAC_304 increments TAG_SCRIPT_DATA_NUM_1 to 2 spells held");
        Check(juggler[GameTag.TAG_SCRIPT_DATA_NUM_1] == 9 && healthstone[GameTag.TAG_SCRIPT_DATA_NUM_1] == 9,
            "VAC_942 and GDB_125 update TAG_SCRIPT_DATA_NUM_1 to 9 hero damage taken this turn");

        // Cast 3rd & 4th spells (Arcane Intellect = 3rd distinct school Arcane, then Coin = schoolless 4th spell):
        // Tidepool Pupil (VAC_304) saturates at bounded count 3, and Multicaster (DED_524) Battlecry draws the exact 3 schools displayed!
        for (int i = 0; i < 6; i++) Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);
        var intellect = Entity.FromCard(p, Cards.FromId("CS2_023"), zone: p.HandZone); // Arcane school
        var coin = Entity.FromCard(p, Cards.FromId("GAME_005"), zone: p.HandZone); // No school, 4th spell while holding pupil
        p.UsedMana = 0;
        Check(g.Process(PlayCardTask.Any(p, intellect)) && g.Process(PlayCardTask.Any(p, coin)), "cast Arcane Intellect + Coin");
        Check(pupil[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3, "VAC_304 bounded counter saturates at 3 after 4 held spells");
        Check(dazzler[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3 && multicaster[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3,
            "VAC_301 and DED_524 show 3 distinct spell schools");
        while (p.HandZone.Count > 3)
        {
            var drop = p.HandZone.First(c => c != multicaster && c != pupil && c != dazzler);
            p.SetasideZone.Add(p.HandZone.Remove(drop));
        }
        int handBeforeMulticaster = p.HandZone.Count;
        p.UsedMana = 0;
        Check(g.Process(PlayCardTask.Any(p, multicaster)), "play Multicaster DED_524");
        Check(p.HandZone.Count == handBeforeMulticaster - 1 + 3,
            "Multicaster Battlecry draws the exact 3 cards shown by its shared HistoryDisplay predicate");

        // Newly drawn VAC_301 mid-game immediately receives TAG_SCRIPT_DATA_NUM_1 = 3 via RefreshHistoryDisplays!
        while (p.DeckZone.Count > 0) p.SetasideZone.Add(p.DeckZone.Remove(p.DeckZone[0]));
        var freshDazzler = Entity.FromCard(p, Cards.FromId("VAC_301"), zone: p.DeckZone);
        var novice = Entity.FromCard(p, Cards.FromId("EX1_015"), zone: p.HandZone);
        p.UsedMana = 0;
        Check(g.Process(PlayCardTask.Any(p, novice)), "play Novice Engineer to draw VAC_301");
        Check(freshDazzler.Zone == p.HandZone && freshDazzler[GameTag.TAG_SCRIPT_DATA_NUM_1] == 3,
            "newly drawn VAC_301 immediately displays TAG_SCRIPT_DATA_NUM_1 = 3");
    }

    // #980: Sanc'Azel never marks the attacking entity as PayloadRules.Stored, emits no bogus VAC_923t POWER block on
    // AFTER_ATTACK, and isolates VAC_923t -> VAC_923 board swap in its own TRIGGER block after the buff.
    private static void ProveSancAzelAttackAndTransformHistory()
    {
        var g = NewWildGame(CardClass.PALADIN);
        var p = g.Player1;
        var ally = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.BoardZone);
        var enemy = (Minion)Entity.FromCard(g.Player2, Cards.FromId("CS2_182"), zone: g.Player2.BoardZone);
        var sanc = (Minion)Entity.FromCard(p, Cards.FromId("VAC_923"), zone: p.HandZone);
        Check(g.Process(PlayCardTask.Any(p, sanc)), "play Sanc'Azel VAC_923");
        g.PowerHistory.Last.Clear();

        Check(g.Process(MinionAttackTask.Any(p, sanc, enemy)), "attack with Sanc'Azel");
        Check(sanc[PayloadRules.Stored] == 0,
            "attacking VAC_923 must never carry PayloadRules.Stored=1 (prevents wire privacy stripping of ATTACK)");
        var loc = p.BoardZone.GetLocations().Single(l => l.Card.Id == "VAC_923t");
        var atkEntries = g.PowerHistory.Last.ToList();
        Check(!atkEntries.OfType<PowerHistoryBlockStart>().Any(bs => bs.BlockType == BlockType.POWER && bs.Source == loc.Id),
            "VAC_923 -> VAC_923t AFTER_ATTACK must not emit a bogus untargeted POWER block on VAC_923t");

        g.PowerHistory.Last.Clear();
        Check(LocationRules.Activate(p, loc, ally), "activate VAC_923t on ally");
        var actEntries = g.PowerHistory.Last.ToList();
        int powerIdx = actEntries.FindIndex(e => e is PowerHistoryBlockStart bs && bs.BlockType == BlockType.POWER && bs.Source == loc.Id);
        int swapTriggerIdx = actEntries.FindIndex(powerIdx + 1, e => e is PowerHistoryBlockStart bs
            && bs.BlockType == BlockType.TRIGGER && bs.Source == loc.Id && bs.EffectIndex == -1);
        var returned = p.BoardZone.Interactable.Single(m => m.Card.Id == "VAC_923");
        int retireLocIdx = actEntries.FindIndex(swapTriggerIdx + 1, e => e is PowerHistoryTagChange tc
            && tc.EntityId == loc.Id && tc.Tag == GameTag.ZONE && tc.Value == (int)Zone.SETASIDE);
        int summonFullIdx = actEntries.FindIndex(swapTriggerIdx + 1, e => e is PowerHistoryFullEntity fe
            && fe.Entity.Id == returned.Id);
        Check(powerIdx >= 0 && swapTriggerIdx > powerIdx && retireLocIdx > swapTriggerIdx && summonFullIdx > swapTriggerIdx,
            "VAC_923t -> VAC_923 board swap runs inside a dedicated child TRIGGER block after the location buff");
    }

    // Pass 1 Finding #2: Temporary 1-turn buffs on Sanc'Azel expire naturally at end of turn while stored in VAC_923t
    // (including copied locations via VAC_529) and never resurrect when activated on a later turn, while permanent buffs persist.
    private static void ProveSancAzelDelayedExpiryAndCopiedLocation()
    {
        var g = NewWildGame(CardClass.PALADIN);
        var p = g.Player1;
        var ally = (Minion)Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.BoardZone);
        var enemy = (Minion)Entity.FromCard(g.Player2, Cards.FromId("CS2_182"), zone: g.Player2.BoardZone); // 4/5
        var sanc = (Minion)Entity.FromCard(p, Cards.FromId("VAC_923"), zone: p.HandZone); // 3/8 Rush
        Check(g.Process(PlayCardTask.Any(p, sanc)), "play VAC_923");

        // Grant permanent +4/+4 (VAC_915e), fixed 1-turn +1 Attack (VAC_927e), and realized variable 1-turn +3 Attack (VAC_923e2) -> 11/12!
        Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_915e"), p.Hero, sanc);
        Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_927e"), p.Hero, sanc);
        Generic.AddEnchantmentBlock(g, Cards.FromId("VAC_923e2"), p.Hero, sanc, 3, 0);
        sanc.AppliedEnchantments.Last().ExpireAtEndOfTurn();
        g.OneTurnEffects.Add((sanc.Id, SabberStoneCore.Enchants.Effects.Attack_N(3)));
        Check(sanc.AttackDamage == 11 && sanc.BaseHealth == 12, "Sanc'Azel buffed to 11/12");

        Check(g.Process(MinionAttackTask.Any(p, sanc, enemy)), "attack 4/5 Yeti with 8/12 Sanc'Azel");
        var loc1 = p.BoardZone.GetLocations().Single(l => l.Card.Id == "VAC_923t");

        // Copy VAC_923t location with Scrapbooking Student (VAC_529) while 1-turn buff is still live on turn 1.
        p.UsedMana = 0;
        var student = (Minion)Entity.FromCard(p, Cards.FromId("VAC_529"), zone: p.HandZone);
        Check(g.Process(PlayCardTask.Any(p, student, loc1)), "copy VAC_923t with VAC_529");
        var locations = p.BoardZone.GetLocations().Where(l => l.Card.Id == "VAC_923t").ToArray();
        Check(locations.Length == 2, "two VAC_923t locations on board");

        // Wait until NEXT turn without activating on turn 1 -> 1-turn +1 Attack must expire while stored in both locations!
        Check(g.Process(EndTurnTask.Any(p)) && g.Process(EndTurnTask.Any(g.Player2)), "advance to next turn");

        foreach (var loc in locations)
            Check(LocationRules.Activate(p, loc, ally), "activate VAC_923t on next turn");

        var returnedMinions = p.BoardZone.Interactable.Where(m => m.Card.Id == "VAC_923").ToArray();
        Check(returnedMinions.Length == 2, "both original and copied VAC_923t returned VAC_923 minions");
        foreach (var m in returnedMinions)
        {
            Check(m.AttackDamage == 7 && m.BaseHealth == 12 && m.Damage == 5,
                $"expected 7/7 (12 max - 5 dmg [4 combat + 1 location activation], expired +1/+3 Atk NOT resurrected), got {m.AttackDamage}/{m.Health} (base {m.BaseHealth}, dmg {m.Damage})");
        }

        // End turn again to prove permanent +4/+4 does not decay either.
        Check(g.Process(EndTurnTask.Any(p)), "end second turn");
        Check(returnedMinions.All(m => m.AttackDamage == 7 && m.BaseHealth == 12),
            "permanent +4/+4 buff remains 7/12 after second turn ends");
    }
}
