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
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.8: Mozaki, Master Duelist (3 Hero Powers, 6 Signature Treasures, the Wheel of Yogg-Saron) and the
/// three-hero run flow. Engine/logic only: the client presentation (wheel animation, keyword icons) is the user's check.</summary>
public static partial class DuelsTests
{
    static void RunMozakiContentTests()
    {
        Run("hero: Mozaki, Master Duelist starts as a Mage with the chosen power", TestMozakiHero, MozakiContent.Hero);
        Run("hero power: Frost Shards (1 damage, a 2/1 Ice Shard that Freezes)", TestFrostShards, MozakiContent.FrostShards);
        Run("hero power: Secret Studies (draws a Secret; nothing without one)", TestSecretStudies, MozakiContent.SecretStudies);
        Run("hero power: Wyrm Bolt (1 damage; a kill summons a 1/3 Mana Wyrm)", TestWyrmBolt, MozakiContent.WyrmBolt);
        Run("treasure: Wand of Dueling (+1 Hero Power damage, -1 Durability per use)", TestWandOfDueling, MozakiContent.WandOfDueling);
        Run("treasure: Elemental Learning (3 random Elementals, 2 cheaper after an Elemental last turn)", TestElementalLearning, MozakiContent.ElementalLearning);
        Run("treasure: Infinite Arcane (deck destroyed; each turn Discover one of them, 2 cheaper)", TestInfiniteArcane, MozakiContent.InfiniteArcane);
        Run("treasure: Yogg-tastic Tasties (wheel odds, all six outcomes, cost by run stage)", TestYoggTasties, MozakiContent.YoggTasties);
        Run("treasure: Embercaster (Spellburst: 3 copies of the spell, once)", TestEmbercaster, MozakiContent.Embercaster);
        Run("treasure: Britz Blazebucket (after a spell: two minions of its Cost that die when damaged)", TestBritz, MozakiContent.BritzBlazebucket);
    }

    static void RunMozakiRunTests()
    {
        Run("heroes 0.8: a Mozaki run (Mage deck rules, her loadout, engine game, save/load, no other hero's cards)", MozakiRun, null);
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------

    static Game MozakiGame(string power, IList<string> p1Deck = null, IList<string> p2Deck = null)
    {
        return HeroGame(MozakiContent.Hero, power, CardClass.MAGE, p1Deck, p2Deck);
    }

    static string BigMinion(int minHealth)
    {
        return Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Health >= minHealth && k.Power == null
                && k[GameTag.TAUNT] == 0 && k[GameTag.DIVINE_SHIELD] == 0)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
    }

    static string OneHealthMinion()
    {
        return Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Health == 1 && k.Power == null
                && k[GameTag.DIVINE_SHIELD] == 0 && k[GameTag.REBORN] == 0)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
    }

    static string CheapSpell(int cost)
    {
        return Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.SPELL && k.Cost == cost && !k.IsSecret && !k.IsQuest
                && (k.PlayRequirements == null || k.PlayRequirements.Count == 0) && !k.ChooseOne && k[GameTag.DISCOVER] == 0)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
    }

    static void UsePower(Game g, Controller p, ICharacter target)
    {
        Mana(p, 10);
        var opt = p.Options().OfType<HeroPowerTask>().FirstOrDefault(o => target == null || o.Target == target);
        Check(opt != null, "Hero Power not usable" + (target == null ? "" : " on " + target.Card.Id));
        Process(g, opt);
    }

    static void NextOwnTurn(Game g) { EndTurn(g); EndTurn(g); }

    // ---- hero and powers ---------------------------------------------------------------------------------------------

    static void TestMozakiHero()
    {
        var hero = catalog.Hero(MozakiContent.Hero);
        Check(hero != null && hero.Powers.OrderBy(x => x).SequenceEqual(MozakiContent.Powers.OrderBy(x => x))
            && hero.Treasures.OrderBy(x => x).SequenceEqual(MozakiContent.Treasures.OrderBy(x => x)), "catalog loadout");
        Check(EnginePool.HeroClasses(catalog.Card(MozakiContent.Hero)).SequenceEqual(new[] { "MAGE" }), "class");
        foreach (var power in MozakiContent.Powers)
        {
            var g = MozakiGame(power);
            Check(g.Player1.Hero.Card.Id == MozakiContent.Hero && g.Player1.HeroClass == CardClass.MAGE && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
    }

    static void TestFrostShards()
    {
        var g = MozakiGame(MozakiContent.FrostShards);
        var p = g.Player1;
        var enemy = ToBoard(g.Player2, BigMinion(4));
        int hp = enemy.Health;
        UsePower(g, p, enemy);
        var shard = p.HandZone.LastOrDefault();
        Check(enemy.Health == hp - 1, "damage " + (hp - enemy.Health));
        Check(shard != null && shard.Card.Id == MozakiContent.IceShard && shard.Cost == 2 && ((Minion)shard).AttackDamage == 2 && ((Minion)shard).Health == 1
            && shard.Card[GameTag.FREEZE] == 1, "Ice Shard in hand");
        // the Ice Shard freezes what it damages
        var played = (Minion)PlayFromHand(g, p, shard, null);
        NextOwnTurn(g);
        var target = ToBoard(g.Player2, BigMinion(4));
        var attack = p.Options().OfType<MinionAttackTask>().FirstOrDefault(o => o.Source == played && o.Target == target);
        Check(attack != null, "Ice Shard cannot attack");
        Process(g, attack);
        Check(target.IsFrozen, "the damaged minion is not frozen");
        // usable on heroes too; a full hand gets no shard but still deals damage
        var g2 = MozakiGame(MozakiContent.FrostShards);
        while (!g2.Player1.HandZone.IsFull) ToHand(g2.Player1, filler);
        int heroHp = g2.Player2.Hero.Health;
        UsePower(g2, g2.Player1, g2.Player2.Hero);
        Check(g2.Player2.Hero.Health == heroHp - 1 && g2.Player1.HandZone.Count == 10, "full hand case");
    }

    static void TestSecretStudies()
    {
        var secret = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.IsSecret && k.Class == CardClass.MAGE).OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var deck = Enumerable.Repeat(filler, 19).Concat(new[] { secret }).ToList();
        var g = MozakiGame(MozakiContent.SecretStudies, deck);
        var p = g.Player1;
        var before = new HashSet<int>(p.HandZone.Select(c => c.Id));
        UsePower(g, p, null);
        var drawn = p.HandZone.Where(c => !before.Contains(c.Id)).ToList();
        Check(drawn.Count == 1 && drawn[0].Card.Id == secret && !p.DeckZone.Any(c => c.Card.IsSecret), "drew " + string.Join(",", drawn.Select(c => c.Card.Id).ToArray()));
        var g2 = MozakiGame(MozakiContent.SecretStudies);
        int hand = g2.Player1.HandZone.Count, deckCount = g2.Player1.DeckZone.Count;
        UsePower(g2, g2.Player1, null);
        Check(g2.Player1.HandZone.Count == hand && g2.Player1.DeckZone.Count == deckCount, "no Secret: nothing must happen");
    }

    static void TestWyrmBolt()
    {
        var g = MozakiGame(MozakiContent.WyrmBolt);
        var p = g.Player1;
        var weak = ToBoard(g.Player2, OneHealthMinion());
        UsePower(g, p, weak);
        Check(weak.IsDead || weak.Zone != g.Player2.BoardZone, "the 1-health minion survived");
        var wyrm = p.BoardZone.LastOrDefault();
        Check(wyrm != null && wyrm.Card.Id == MozakiContent.ManaWyrm && wyrm.AttackDamage == 1 && wyrm.Health == 3, "no Mana Wyrm");
        NextOwnTurn(g);
        var big = ToBoard(g.Player2, BigMinion(4));
        int count = p.BoardZone.Count;
        UsePower(g, p, big);
        Check(p.BoardZone.Count == count, "a Mana Wyrm without a kill");
        int heroHp = g.Player2.Hero.Health;
        NextOwnTurn(g);
        UsePower(g, p, g.Player2.Hero);
        Check(g.Player2.Hero.Health == heroHp - 1 && p.BoardZone.Count == count, "hero target");
    }

    static void TestWandOfDueling()
    {
        var g = MozakiGame(MozakiContent.FrostShards);
        var p = g.Player1;
        PlayFromHand(g, p, ToHand(p, MozakiContent.WandOfDueling), null);
        var wand = p.Hero.Weapon;
        Check(wand != null && wand.Card.Id == MozakiContent.WandOfDueling && wand.Durability == 5 && wand.AttackDamage == 0, "weapon " + (wand == null ? "none" : wand.AttackDamage + "/" + wand.Durability));
        for (int use = 1; use <= 5; use++)
        {
            int hp = g.Player2.Hero.Health;
            UsePower(g, p, g.Player2.Hero);
            Check(g.Player2.Hero.Health == hp - 2, "use " + use + ": damage " + (hp - g.Player2.Hero.Health) + " (expected 2)");
            Check(use < 5 ? p.Hero.Weapon != null && p.Hero.Weapon.Durability == 5 - use : p.Hero.Weapon == null, "use " + use + ": durability "
                + (p.Hero.Weapon == null ? "gone" : p.Hero.Weapon.Durability.ToString()));
            NextOwnTurn(g);
        }
        int after = g.Player2.Hero.Health;
        UsePower(g, p, g.Player2.Hero);
        Check(g.Player2.Hero.Health == after - 1, "the bonus outlived the Wand");
    }

    static void TestElementalLearning()
    {
        Check(MozakiContent.Elementals(MozakiGame(MozakiContent.FrostShards)).Count >= 10, "Elemental pool");
        var g = MozakiGame(MozakiContent.FrostShards);
        var p = g.Player1;
        var before = new HashSet<int>(p.HandZone.Select(c => c.Id));
        PlayFromHand(g, p, ToHand(p, MozakiContent.ElementalLearning), null);
        var added = p.HandZone.Where(c => !before.Contains(c.Id)).ToList();
        Check(added.Count == 3 && added.All(c => c.Card.IsRace(Race.ELEMENTAL) && c.Cost == c.Card.Cost), "no Elemental last turn: " + string.Join(",", added.Select(c => c.Card.Id + " " + c.Cost + "/" + c.Card.Cost).ToArray()));
        // an Elemental last turn: they cost (2) less
        var g2 = MozakiGame(MozakiContent.FrostShards);
        var p2 = g2.Player1;
        var elemental = MozakiContent.Elementals(g2).First(k => k.Cost <= 3 && (k.PlayRequirements == null || k.PlayRequirements.Count == 0) && k.Power == null).Id;
        PlayFromHand(g2, p2, ToHand(p2, elemental), null);
        NextOwnTurn(g2);
        Check(p2.NumElementalsPlayedLastTurn > 0, "engine: Elemental last turn not counted");
        var b2 = new HashSet<int>(p2.HandZone.Select(c => c.Id));
        PlayFromHand(g2, p2, ToHand(p2, MozakiContent.ElementalLearning), null);
        var cheap = p2.HandZone.Where(c => !b2.Contains(c.Id)).ToList();
        Check(cheap.Count == 3 && cheap.All(c => c.Cost == Math.Max(0, c.Card.Cost - 2)), "after an Elemental: " + string.Join(",", cheap.Select(c => c.Card.Id + " " + c.Cost + "/" + c.Card.Cost).ToArray()));
    }

    static void TestInfiniteArcane()
    {
        var deck = new List<string>();
        foreach (var k in Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Power == null && k.Cost >= 3 && k.Cost <= 6)
            .OrderBy(k => k.Id, StringComparer.Ordinal).Take(12)) deck.Add(k.Id);
        var g = MozakiGame(MozakiContent.FrostShards, deck);
        var p = g.Player1;
        int deckBefore = p.DeckZone.Count;
        PlayFromHand(g, p, ToHand(p, MozakiContent.InfiniteArcane), null);
        Check(p.DeckZone.Count == 0 && MozakiContent.DestroyedPool(p).Count == deckBefore, "deck " + p.DeckZone.Count + ", destroyed " + MozakiContent.DestroyedPool(p).Count + " of " + deckBefore);
        for (int turn = 1; turn <= 3; turn++)
        {
            int pool = MozakiContent.DestroyedPool(p).Count;
            EndTurn(g);
            int hand = p.HandZone.Count;
            EndTurn(g);                                                   // start of Mozaki's turn: the Discover
            var choice = p.Choice;
            Check(choice != null && choice.Choices.Count >= 1 && choice.Choices.Count <= 3, "turn " + turn + ": no Discover");
            var offered = choice.Choices.Select(id => g.IdEntityDic[id].Card.Id).ToList();
            Check(offered.Distinct().Count() == offered.Count && offered.All(id => deck.Contains(id)), "turn " + turn + ": offers " + string.Join(",", offered.ToArray()));
            AnswerAnyChoice(g);
            var got = p.HandZone.Where(c => offered.Contains(c.Card.Id)).OrderByDescending(c => c.Id).FirstOrDefault();
            Check(got != null && got.Cost == Math.Max(0, got.Card.Cost - 2), "turn " + turn + ": chosen card " + (got == null ? "missing" : got.Card.Id + " cost " + got.Cost));
            Check(MozakiContent.DestroyedPool(p).Count == pool - 1, "turn " + turn + ": pool " + MozakiContent.DestroyedPool(p).Count + " (was " + pool + ")");
        }
        Check(p.DeckZone.Count == 0, "the deck must stay empty");
    }

    static void TestYoggTasties()
    {
        // cost by run stage (improves during run): 10, 7 at 4 wins, 4 at 8 wins
        foreach (int wins in new[] { 0, 3, 4, 7, 8, 12 })
        {
            var gc = MozakiGame(MozakiContent.FrostShards, Enumerable.Repeat(filler, 19).Concat(new[] { MozakiContent.YoggTasties }).ToList());
            registry.ApplyRunUpgrades(gc, wins, wins);
            int expected = 10 - registry.Upgrades.Value(MozakiContent.YoggTasties, wins);
            var inDeck = gc.Player1.DeckZone.Concat(gc.Player1.HandZone).First(c => c.Card.Id == MozakiContent.YoggTasties);
            var made = ToHand(gc.Player1, MozakiContent.YoggTasties);
            Check(made.Cost == expected && made[GameTag.TAG_SCRIPT_DATA_NUM_1] == 10 - expected, wins + " wins: hand cost " + made.Cost + " expected " + expected);
            Generic.Draw(gc.Player1, inDeck);
            Check(inDeck.Cost == expected, wins + " wins: drawn cost " + inDeck.Cost);
            Mana(gc.Player1, expected);
            Check(gc.Player1.Options().OfType<PlayCardTask>().Any(o => o.Source == made), wins + " wins: not playable with " + expected + " mana");
        }
        Check(Cards.FromId(MozakiContent.YoggTasties).Cost == 10, "card definition cost changed");
        // odds: Rod of Roasting 5%, the others 19%
        var go = MozakiGame(MozakiContent.FrostShards);
        var counts = new int[6];
        MozakiContent.ForceWheel = -1;
        for (int i = 0; i < 20000; i++) counts[MozakiContent.PickWheel(go)]++;
        for (int i = 0; i < 6; i++)
        {
            double share = counts[i] / 200.0;
            Check(Math.Abs(share - MozakiContent.WheelOdds[i]) < 1.5, "segment " + i + ": " + share + "% (expected " + MozakiContent.WheelOdds[i] + "%)");
        }
        try
        {
            for (int seg = 0; seg < 6; seg++) WheelOutcome(seg);
        }
        finally { MozakiContent.ForceWheel = -1; }
    }

    static Game WheelGame()
    {
        var config = new GameConfig
        {
            Player1HeroCard = EngineCards.HeroForMatch(catalog.Card(MozakiContent.Hero), catalog.Card(MozakiContent.FrostShards), 30),
            Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = MatchConfigurator.Cards(Enumerable.Repeat(filler, 20)), Player2Deck = MatchConfigurator.Cards(Enumerable.Repeat(filler, 20)),
            FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false, RandomSeed = 23
        };
        config.Player1HeroCard.Implemented = true;
        var g = new Game(config);
        g.StartGame();
        Mana(g.Player1, 10);
        return g;
    }

    static void WheelOutcome(int seg)
    {
        string name = MozakiContent.Wheel[seg];
        var g = WheelGame();
        var p = g.Player1; var op = g.Player2;
        MozakiContent.ForceWheel = seg;
        for (int i = 0; i < 2; i++) ToBoard(p, BigMinion(4));
        for (int i = 0; i < 4; i++) ToBoard(op, BigMinion(4));
        var tasties = ToHand(p, MozakiContent.YoggTasties);
        int mark = g.PowerHistory.Full.Count;
        int enemyBefore = op.BoardZone.Count, mineBefore = p.BoardZone.Count;
        PlayFromHand(g, p, tasties, null);
        if (p.Choice != null) AnswerAnyChoice(g);
        var rows = g.PowerHistory.Full.Skip(mark).ToList();
        var meta = rows.OfType<PowerHistoryMetaData>().FirstOrDefault(m => m.Type == MetaDataType.EFFECT_SELECTION);
        Check(MozakiContent.LastWheel == seg && meta != null && meta.Data == MozakiContent.WheelSelection[seg], name + ": wheel selection row " + (meta == null ? "missing" : meta.Data.ToString()));
        Check(rows.OfType<PowerHistoryFullEntity>().Any(f => g.IdEntityDic.ContainsKey(f.Entity.Id) && g.IdEntityDic[f.Entity.Id].Card.Id == name), name + ": the outcome spell was not created");
        switch (name)
        {
            case MozakiContent.Mysterybox:
                break;   // random spells, random targets: only that the game is consistent
            case MozakiContent.HandOfFate:
                Check(p.HandZone.IsFull && p.HandZone.Where(c => c.Card.Type == CardType.SPELL).All(c => c.Cost == 0), "hand " + p.HandZone.Count + " costs " + string.Join(",", p.HandZone.Select(c => c.Cost.ToString()).ToArray()));
                EndTurn(g); EndTurn(g);
                Check(p.HandZone.Where(c => c.AppliedEnchantments != null && c.AppliedEnchantments.Any(e => e.Card.Id == MozakiContent.Prizes)).All(c => c.Cost == c.Card.Cost) , "the (0) lasted past the turn");
                break;
            case MozakiContent.CurseOfFlesh:
                Check(p.BoardZone.IsFull && op.BoardZone.IsFull, "boards " + p.BoardZone.Count + "/" + op.BoardZone.Count);
                Check(p.BoardZone.All(m => m.IsRush || m.HasCharge), "a friendly minion without Rush");
                Check(p.Options().OfType<MinionAttackTask>().Any(o => o.Target is Minion && ((Minion)o.Source).NumAttacksThisTurn == 0), "new minions cannot attack minions: mine "
                    + string.Join(",", p.BoardZone.Select(m => m.Card.Id + "(" + m.AttackDamage + " rush " + m.IsRush + " exh " + m.IsExhausted + " cant " + m.CantAttack + ")").ToArray())
                    + " | enemy " + string.Join(",", op.BoardZone.Select(m => m.Card.Id + "(taunt " + m.HasTaunt + " stealth " + m.HasStealth + " dormant " + m.IsDormant + " untouch " + m.Untouchable + ")").ToArray()));
                break;
            case MozakiContent.MindflayerGoggles:
                Check(op.BoardZone.Count == enemyBefore - 3 && p.BoardZone.Count == mineBefore + 3, "control: mine " + p.BoardZone.Count + " theirs " + op.BoardZone.Count);
                break;
            case MozakiContent.DevouringHunger:
                Check(p.BoardZone.Count == 0 && op.BoardZone.Count == 0, "minions left " + p.BoardZone.Count + "/" + op.BoardZone.Count);
                break;
            case MozakiContent.RodOfRoasting:
                int pyros = rows.OfType<PowerHistoryFullEntity>().Count(f => g.IdEntityDic.ContainsKey(f.Entity.Id) && g.IdEntityDic[f.Entity.Id].Card.Id == MozakiContent.Pyroblast);
                Check(pyros >= 1 && pyros <= MozakiContent.RodCap, "Pyroblasts " + pyros);
                Check(MozakiContent.GameOver(g) || pyros == MozakiContent.RodCap, "stopped after " + pyros + " without a dead hero");
                break;
        }
    }

    static void TestEmbercaster()
    {
        var g = MozakiGame(MozakiContent.FrostShards);
        var p = g.Player1;
        var ember = ToBoard(p, MozakiContent.Embercaster);
        Check(ember.AttackDamage == 4 && ember.Health == 5, "stats");
        var spell = CheapSpell(1);
        var before = new HashSet<int>(p.HandZone.Select(c => c.Id));
        PlayFromHand(g, p, ToHand(p, spell), null);
        var copies = p.HandZone.Where(c => !before.Contains(c.Id)).ToList();
        Check(copies.Count == 3 && copies.All(c => c.Card.Id == spell), "copies " + string.Join(",", copies.Select(c => c.Card.Id).ToArray()));
        Check(ember[MozakiContent.SpellburstUsed] == 1 && ember[MozakiContent.Spellburst] == 0, "Spellburst not spent");
        var b2 = new HashSet<int>(p.HandZone.Select(c => c.Id));
        PlayFromHand(g, p, copies[0], null);
        Check(p.HandZone.Count(c => !b2.Contains(c.Id)) == 0, "Spellburst fired twice");
        // an opponent's spell does not trigger it
        var g2 = MozakiGame(MozakiContent.FrostShards);
        var e2 = ToBoard(g2.Player1, MozakiContent.Embercaster);
        EndTurn(g2);
        PlayFromHand(g2, g2.Player2, ToHand(g2.Player2, spell), null);
        Check(e2[MozakiContent.SpellburstUsed] == 0, "the opponent's spell used the Spellburst");
    }

    static void TestBritz()
    {
        var g = MozakiGame(MozakiContent.FrostShards);
        var p = g.Player1;
        var britz = ToBoard(p, MozakiContent.BritzBlazebucket);
        var spell = CheapSpell(2);
        var before = new HashSet<int>(p.BoardZone.Select(m => m.Id));
        PlayFromHand(g, p, ToHand(p, spell), null);
        var images = p.BoardZone.Where(m => !before.Contains(m.Id)).ToList();
        Check(images.Count == 2 && images.All(m => m.Card.Cost == 2), "summoned " + string.Join(",", images.Select(m => m.Card.Id + "(" + m.Card.Cost + ")").ToArray()));
        Check(images.All(m => m.AppliedEnchantments != null && m.AppliedEnchantments.Any(e => e.Card.Id == MozakiContent.AfterImage)), "After Image missing");
        var tough = images.OrderByDescending(m => m.Health).First();
        var other = images.First(m => m != tough);
        // 1 damage to one image kills it, the other stays
        EndTurn(g);
        var g2p = g.Player2;
        Mana(g2p, 10);
        var ping = ToBoard(p, BigMinion(4));    // an undamaged friendly minion without After Image
        var hp = ping.Health;
        TaskRunnerDamage(g, g2p, tough, 1);
        TaskRunnerDamage(g, g2p, ping, 1);
        Check(tough.IsDead || tough.Zone != p.BoardZone, "an After Image survived damage (" + tough.Health + " health left)");
        Check(other.Zone == p.BoardZone && !other.IsDead, "the other image died too");
        Check(ping.Zone == p.BoardZone && ping.Health == hp - 1, "a minion without After Image died");
        Check(britz.Zone == p.BoardZone, "Britz died");
    }

    static void TaskRunnerDamage(Game g, Controller c, ICharacter target, int amount)
    {
        TaskRunner.Run(new SabberStoneCore.Tasks.SimpleTasks.DamageTask(amount, SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET), g, c, c.Hero, (IPlayable)target);
        g.DeathProcessingAndAuraUpdate();
    }

    // ---- run ---------------------------------------------------------------------------------------------------------

    static void MozakiRun()
    {
        string folder = Work("mozaki-run");
        var m = Manager(folder);
        m.NewRun(SeedOffering(MozakiContent.Hero, 808));
        Check(m.Current.HeroOffer.Contains(MozakiContent.Hero), "hero offer " + string.Join(",", m.Current.HeroOffer.ToArray()));
        m.ChooseHero(MozakiContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "MAGE" }), "classes " + string.Join(",", m.Current.HeroClasses.ToArray()));
        Check(m.Current.PowerOffer.Count == 3 && m.Current.PowerOffer.All(MozakiContent.Powers.Contains), "power offer " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(MozakiContent.WyrmBolt);
        Check(m.Current.TreasureOffer.Count == 6 && m.Current.TreasureOffer.All(MozakiContent.Treasures.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(MozakiContent.YoggTasties);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "MAGE" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("MAGE")), "a non-Mage card is eligible");
        Check(!eligible.Any(c => c.Class == "PALADIN" || c.Class == "DEMONHUNTER"), "another class's card is eligible");
        var paladinCard = m.Pool.EligibleSingles(new[] { "PALADIN" }).First(c => c.Class == "PALADIN").Id;
        Check(m.ValidateDeck(eligible.Take(14).Select(c => c.Id).Concat(new[] { paladinCard }).ToList()).Count > 0, "a Paladin card was accepted in Mozaki's deck");
        var deck = AutoDeck(m, 808);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == MozakiContent.Hero && setup.PlayerHeroPowerId == MozakiContent.WyrmBolt && setup.PlayerDeck.Contains(MozakiContent.YoggTasties)
            && setup.PlayerDeck.Count == 16, "setup");
        var others = TuralyonContent.Treasures.Concat(TuralyonContent.Powers).Concat(StelinaContent.Treasures).Concat(StelinaContent.Powers);
        Check(!setup.PlayerDeck.Any(others.Contains), "another hero's card in Mozaki's match");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == MozakiContent.Hero && g.Player1.HeroClass == CardClass.MAGE && g.Player1.Hero.HeroPower.Card.Id == MozakiContent.WyrmBolt
            && g.Player1.Hero.Health == 20, "engine hero " + g.Player1.Hero.Card.Id + " " + g.Player1.HeroClass + " " + g.Player1.Hero.Health);
        registry.ApplyRunUpgrades(g, setup.PlayerWins, setup.Opponent.Difficulty);
        var tasties = g.Player1.DeckZone.Concat(g.Player1.HandZone).First(c => c.Card.Id == MozakiContent.YoggTasties);
        Check(tasties.Cost == 10, "0 wins: Tasties cost " + tasties.Cost);
        var again = Reopen(folder);
        var st = again.LoadCurrent();
        Check(st.HeroCardId == MozakiContent.Hero && st.HeroPowerId == MozakiContent.WyrmBolt && st.SignatureTreasureId == MozakiContent.YoggTasties && st.Deck.SequenceEqual(deck), "save/load");
    }
}

public static partial class DuelsTests
{
    /// <summary>Diagnostics only (DUELS_DUMP_HP=1): prints the history rows of one Hero Power use.</summary>
    static void DumpPowerHistory(string heroCard, string power, CardClass cls, Func<Game, ICharacter> target, string label)
    {
        var config = new GameConfig
        {
            Player1HeroCard = heroCard == null ? null : EngineCards.HeroForMatch(catalog.Card(heroCard), catalog.Card(power), 30),
            Player1HeroClass = cls, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = MatchConfigurator.Cards(Enumerable.Repeat(filler, 20)), Player2Deck = MatchConfigurator.Cards(Enumerable.Repeat(filler, 20)),
            FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = true, Logging = false, RandomSeed = 5
        };
        if (config.Player1HeroCard != null) config.Player1HeroCard.Implemented = true;
        var g = new Game(config);
        g.StartGame();
        Mana(g.Player1, 10);
        var t = target(g);
        int mark = g.PowerHistory.Full.Count;
        var opt = g.Player1.Options().OfType<HeroPowerTask>().FirstOrDefault(o => t == null || o.Target == t);
        Console.WriteLine("==== " + label + " (" + g.Player1.Hero.HeroPower.Card.Id + ") target " + (t == null ? "-" : t.Card.Id + "#" + t.Id) + " option " + (opt != null));
        if (opt == null) return;
        g.Process(opt);
        int depth = 0;
        foreach (var e in g.PowerHistory.Full.Skip(mark))
        {
            string line;
            var bs = e as PowerHistoryBlockStart; var tc = e as PowerHistoryTagChange; var fe = e as PowerHistoryFullEntity;
            var se = e as PowerHistoryShowEntity; var md = e as PowerHistoryMetaData; var ss = e as PowerHistorySubSpellStart;
            Func<int, string> n = id => { IPlayable p; return g.IdEntityDic.TryGetValue(id, out p) ? p.Card.Id + "#" + id : "#" + id; };
            if (e is PowerHistoryBlockEnd) { depth--; line = "BLOCK_END"; }
            else if (bs != null) line = "BLOCK_START " + bs.BlockType + " src=" + n(bs.Source) + " target=" + (bs.Target == 0 ? "0" : n(bs.Target)) + " fx=" + bs.EffectIndex + " idx=" + bs.Index + " eff=" + bs.EffectCardId;
            else if (tc != null) line = "TAG " + n(tc.EntityId) + " " + tc.Tag + "=" + tc.Value;
            else if (fe != null) line = "FULL_ENTITY " + n(fe.Entity.Id) + " zone=" + (fe.Entity.Tags.ContainsKey(GameTag.ZONE) ? fe.Entity.Tags[GameTag.ZONE].ToString() : "?");
            else if (se != null) line = "SHOW_ENTITY " + n(se.Entity.Id);
            else if (md != null) line = "META " + md.Type + " data=" + md.Data + " [" + string.Join(",", (md.Info ?? new List<int>()).Select(i => n(i)).ToArray()) + "]";
            else if (ss != null) line = "SUB_SPELL " + ss.SpellPrefabGuid + " src=" + n(ss.Source);
            else line = e.GetType().Name;
            Console.WriteLine(new string(' ', Math.Max(0, depth) * 2) + line);
            if (bs != null) depth++;
        }
    }

    static void DumpPowers()
    {
        if (Environment.GetEnvironmentVariable("DUELS_DUMP_HP") != "1") return;
        Func<Game, ICharacter> enemyMinion = g => ToBoard(g.Player2, BigMinion(4));
        Func<Game, ICharacter> weakMinion = g => ToBoard(g.Player2, OneHealthMinion());
        DumpPowerHistory(null, null, CardClass.MAGE, enemyMinion, "stock Mage Fireblast");
        DumpPowerHistory(MozakiContent.Hero, MozakiContent.FrostShards, CardClass.MAGE, enemyMinion, "Frost Shards");
        DumpPowerHistory(MozakiContent.Hero, MozakiContent.WyrmBolt, CardClass.MAGE, weakMinion, "Wyrm Bolt kill");
        DumpPowerHistory(MozakiContent.Hero, MozakiContent.SecretStudies, CardClass.MAGE, g => { Create(g.Player1, "EX1_287", g.Player1.DeckZone); return null; }, "Secret Studies");
        DumpPowerHistory(TuralyonContent.Hero, TuralyonContent.BringOnRecruits, CardClass.PALADIN, g => null, "Turalyon Bring on Recruits");
    }
}
