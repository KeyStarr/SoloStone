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

/// <summary>0.10: client presentation of Hero Powers whose client CardDef has no play effect (Mozaki first), and Forest
/// Warden Omu (3 Hero Powers, 6 Signature Treasures). Engine and history rows only: playback in the client is the user's check.</summary>
public static partial class DuelsTests
{
    static void RunOmuContentTests()
    {
        Run("fx 0.10: Mozaki Hero Powers send the client what to show (frost lance, spawn, draw, arcane-hop spawn; both seats)", MozakiPresentation, null);
        Run("fx 0.10: every Duels Hero Power without its own client effect sends one (or is a native draw/Discover/passive)", PowerPresentationCoverage, null);
        Run("hero: Forest Warden Omu starts as a Druid with the chosen power", TestOmuHero, OmuContent.Hero);
        Run("hero power: Nature's Gifts (Choose One: +2 Attack this turn / Spell Damage +2 this turn)", TestNaturesGifts, OmuContent.NaturesGifts);
        Run("hero power: Invigorating Bloom (hand cards costing 5+ cost 1 less)", TestInvigoratingBloom, OmuContent.InvigoratingBloom);
        Run("hero power: Harvest Time! (destroy; two 1/1 Saplings for that minion's owner)", TestHarvestTime, OmuContent.HarvestTime);
        Run("treasure: Warden's Insight (Choose One: refresh Mana / a Treant per Mana Crystal)", TestWardensInsight, OmuContent.WardensInsight);
        Run("treasure: Moonbeast (both Eclipses each end of turn; Eclipses cost 0; Eclipse effects)", TestMoonbeast, OmuContent.Moonbeast);
        Run("treasure: Herding Horn (after a Beast: a summoned copy, -1 Durability)", TestHerdingHorn, OmuContent.HerdingHorn);
        Run("treasure: Marvelous Mycelium (3 Discovers; Choose One cards shuffled in with both effects)", TestMycelium, OmuContent.MarvelousMycelium);
        Run("treasure: Awakened Ancient (Taunt; draw/damage/Armor @; improves during run)", TestAwakenedAncient, OmuContent.AwakenedAncient);
        Run("treasure: Zukara the Wild (a 4+ cost spell is cast again with random targets, once)", TestZukara, OmuContent.Zukara);
    }

    static void RunOmuRunTests()
    {
        Run("heroes 0.10: an Omu run (Druid deck rules, her loadout, engine game, save/load, no other hero's cards)", OmuRun, null);
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------

    static Game PowerGame(string hero, string power, CardClass cls, bool aiSeat, bool history, IList<string> deck = null)
    {
        var heroCard = EngineCards.HeroForMatch(catalog.Card(hero), catalog.Card(power), 30);
        heroCard.Implemented = true;
        var config = new GameConfig
        {
            Player1HeroClass = aiSeat ? CardClass.WARRIOR : cls, Player2HeroClass = aiSeat ? cls : CardClass.WARRIOR,
            Player1Deck = MatchConfigurator.Cards(aiSeat ? Enumerable.Repeat(filler, 20).ToList() : deck ?? Enumerable.Repeat(filler, 20).ToList()),
            Player2Deck = MatchConfigurator.Cards(aiSeat ? deck ?? Enumerable.Repeat(filler, 20).ToList() : Enumerable.Repeat(filler, 20).ToList()),
            FormatType = FormatType.FT_WILD, StartPlayer = aiSeat ? 2 : 1, Shuffle = false, SkipMulligan = true, History = history, Logging = false, RandomSeed = 17
        };
        if (aiSeat) config.Player2HeroCard = heroCard; else config.Player1HeroCard = heroCard;
        var g = new Game(config);
        g.StartGame();
        registry.ActivatePassiveHeroPowers(g);
        Mana(g.CurrentPlayer, 10);
        return g;
    }

    static List<IPowerHistoryEntry> Rows(Game g, int mark) { return g.PowerHistory.Full.Skip(mark).ToList(); }

    static int IndexOf(List<IPowerHistoryEntry> rows, Func<IPowerHistoryEntry, bool> f, int from = 0)
    {
        for (int i = from; i < rows.Count; i++) if (f(rows[i])) return i;
        return -1;
    }

    static Func<IPowerHistoryEntry, bool> SubSpell(string prefab) { return e => e is PowerHistorySubSpellStart && ((PowerHistorySubSpellStart)e).SpellPrefabGuid == prefab; }

    // ---- Mozaki presentation -----------------------------------------------------------------------------------------

    static void MozakiPresentation()
    {
        foreach (bool ai in new[] { false, true })
        {
            string seat = ai ? "AI seat: " : "player: ";
            // Frost Shards, a surviving target
            var g = PowerGame(MozakiContent.Hero, MozakiContent.FrostShards, CardClass.MAGE, ai, true);
            var me = g.CurrentPlayer;
            var enemy = ToBoard(me.Opponent, BigMinion(4));
            int mark = g.PowerHistory.Full.Count;
            UsePower(g, me, enemy);
            var rows = Rows(g, mark);
            int power = IndexOf(rows, e => e is PowerHistoryBlockStart && ((PowerHistoryBlockStart)e).BlockType == BlockType.POWER && ((PowerHistoryBlockStart)e).Source == me.Hero.HeroPower.Id);
            int lance = IndexOf(rows, SubSpell(DuelsFx.FrostLanceMissile));
            int dmg = IndexOf(rows, e => e is PowerHistoryTagChange && ((PowerHistoryTagChange)e).EntityId == enemy.Id && ((PowerHistoryTagChange)e).Tag == GameTag.DAMAGE);
            int lanceEnd = IndexOf(rows, e => e is PowerHistorySubSpellEnd, Math.Max(lance, 0));
            int spawn = IndexOf(rows, SubSpell(DuelsFx.FrostSpawnToHand));
            int shard = IndexOf(rows, e => e is PowerHistoryFullEntity && g.IdEntityDic.ContainsKey(((PowerHistoryFullEntity)e).Entity.Id) && g.IdEntityDic[((PowerHistoryFullEntity)e).Entity.Id].Card.Id == MozakiContent.IceShard);
            Check(power >= 0 && lance > power && dmg > lance && dmg < lanceEnd && spawn > lanceEnd && shard > spawn,
                seat + "Frost Shards rows power=" + power + " lance=" + lance + " damage=" + dmg + " lanceEnd=" + lanceEnd + " spawn=" + spawn + " shard=" + shard);
            var lanceRow = (PowerHistorySubSpellStart)rows[lance];
            var meta = rows.Skip(lance + 1).OfType<PowerHistoryMetaData>().FirstOrDefault(m => m.Type == MetaDataType.TARGET);
            Check(lanceRow.Source == me.Hero.Id && meta != null && meta.Info.Contains(enemy.Id), seat + "lance source/target");
            var play = rows.OfType<PowerHistoryBlockStart>().FirstOrDefault(b => b.BlockType == BlockType.PLAY && b.Source == me.Hero.HeroPower.Id);
            Check(play != null && play.Index == -1, seat + "PLAY block SubOption must be -1 like retail (was " + (play == null ? -9 : play.Index) + ")");
            Check(me.HandZone.Any(c => c.Card.Id == MozakiContent.IceShard) && me.Hero.HeroPower.IsExhausted, seat + "Ice Shard in hand, power exhausted");

            // Frost Shards: the target dies; full hand: no spawn sub-spell, no phantom card
            var g2 = PowerGame(MozakiContent.FrostShards == null ? null : MozakiContent.Hero, MozakiContent.FrostShards, CardClass.MAGE, ai, true);
            var me2 = g2.CurrentPlayer;
            var weak = ToBoard(me2.Opponent, OneHealthMinion());
            while (!me2.HandZone.IsFull) ToHand(me2, filler);
            int ents = g2.IdEntityDic.Count;
            mark = g2.PowerHistory.Full.Count;
            UsePower(g2, me2, weak);
            rows = Rows(g2, mark);
            Check((weak.IsDead || weak.Zone != me2.Opponent.BoardZone) && IndexOf(rows, SubSpell(DuelsFx.FrostLanceMissile)) >= 0 && IndexOf(rows, SubSpell(DuelsFx.FrostSpawnToHand)) < 0
                && g2.IdEntityDic.Count == ents, seat + "Frost Shards kill + full hand: entities " + (g2.IdEntityDic.Count - ents));

            // Secret Studies: a native draw, no sub-spell; no Secret: nothing; full hand: the Secret burns (overdraw)
            var secret = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.IsSecret && k.Class == CardClass.MAGE).OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
            var deck = Enumerable.Repeat(filler, 19).Concat(new[] { secret }).ToList();
            var g3 = PowerGame(MozakiContent.Hero, MozakiContent.SecretStudies, CardClass.MAGE, ai, true, deck);
            var me3 = g3.CurrentPlayer;
            int hand = me3.HandZone.Count, deckCount = me3.DeckZone.Count;
            mark = g3.PowerHistory.Full.Count;
            UsePower(g3, me3, null);
            rows = Rows(g3, mark);
            var drawn = me3.HandZone.LastOrDefault();
            Check(drawn != null && drawn.Card.Id == secret && me3.HandZone.Count == hand + 1 && me3.DeckZone.Count == deckCount - 1, seat + "Secret Studies draw");
            Check(!rows.Any(e => e is PowerHistorySubSpellStart) && !rows.Any(e => e is PowerHistoryFullEntity)
                && rows.Any(e => e is PowerHistoryTagChange && ((PowerHistoryTagChange)e).EntityId == drawn.Id && ((PowerHistoryTagChange)e).Tag == GameTag.ZONE && ((PowerHistoryTagChange)e).Value == (int)Zone.HAND),
                seat + "Secret Studies rows: a native draw only");
            var g4 = PowerGame(MozakiContent.Hero, MozakiContent.SecretStudies, CardClass.MAGE, ai, true);
            var me4 = g4.CurrentPlayer;
            hand = me4.HandZone.Count; deckCount = me4.DeckZone.Count; ents = g4.IdEntityDic.Count;
            UsePower(g4, me4, null);
            Check(me4.HandZone.Count == hand && me4.DeckZone.Count == deckCount && g4.IdEntityDic.Count == ents, seat + "no Secret: nothing must happen");
            var g5 = PowerGame(MozakiContent.Hero, MozakiContent.SecretStudies, CardClass.MAGE, ai, true, deck);
            var me5 = g5.CurrentPlayer;
            while (!me5.HandZone.IsFull) ToHand(me5, filler);
            ents = g5.IdEntityDic.Count;
            UsePower(g5, me5, null);
            Check(me5.HandZone.Count == 10 && !me5.DeckZone.Any(c => c.Card.Id == secret) && me5.GraveyardZone.Any(c => c.Card.Id == secret) && g5.IdEntityDic.Count == ents,
                seat + "full hand: the drawn Secret burns, nothing is created");

            // Wyrm Bolt: kill -> the Mana Wyrm inside a SubOption-0 block of Wyrm Bolt (its own spawn effect); no kill -> nothing
            var g6 = PowerGame(MozakiContent.Hero, MozakiContent.WyrmBolt, CardClass.MAGE, ai, true);
            var me6 = g6.CurrentPlayer;
            var weak6 = ToBoard(me6.Opponent, OneHealthMinion());
            mark = g6.PowerHistory.Full.Count;
            UsePower(g6, me6, weak6);
            rows = Rows(g6, mark);
            var wyrm = me6.BoardZone.LastOrDefault();
            int sub = IndexOf(rows, e => e is PowerHistoryBlockStart && ((PowerHistoryBlockStart)e).Source == me6.Hero.HeroPower.Id && ((PowerHistoryBlockStart)e).Index == 0);
            int wyrmRow = IndexOf(rows, e => e is PowerHistoryFullEntity && ((PowerHistoryFullEntity)e).Entity.Id == (wyrm == null ? -1 : wyrm.Id));
            Check(wyrm != null && wyrm.Card.Id == MozakiContent.ManaWyrm && wyrm.AttackDamage == 1 && wyrm.Health == 3 && sub >= 0 && wyrmRow > sub, seat + "Wyrm Bolt kill: sub-option block " + sub + ", wyrm row " + wyrmRow);
            Check(!rows.Any(e => e is PowerHistorySubSpellStart), seat + "Wyrm Bolt must not get a server sub-spell (its own CardDef has the bolt)");
            NextOwnTurn(g6);
            var big = ToBoard(me6.Opponent, BigMinion(4));
            int board = me6.BoardZone.Count;
            mark = g6.PowerHistory.Full.Count;
            UsePower(g6, me6, big);
            rows = Rows(g6, mark);
            Check(me6.BoardZone.Count == board && IndexOf(rows, e => e is PowerHistoryBlockStart && ((PowerHistoryBlockStart)e).Index == 0 && ((PowerHistoryBlockStart)e).Source == me6.Hero.HeroPower.Id) < 0, seat + "Wyrm Bolt without a kill");
            var g7 = PowerGame(MozakiContent.Hero, MozakiContent.WyrmBolt, CardClass.MAGE, ai, true);
            var me7 = g7.CurrentPlayer;
            while (!me7.BoardZone.IsFull) ToBoard(me7, filler);
            var weak7 = ToBoard(me7.Opponent, OneHealthMinion());
            UsePower(g7, me7, weak7);
            Check(!me7.BoardZone.Any(m => m.Card.Id == MozakiContent.ManaWyrm), seat + "full board: no Mana Wyrm");
        }
    }

    /// <summary>data\carddef-effects.tsv: the client CardDef play effect of each scripted Duels card (read offline from
    /// carddef_base_global bundles). A Hero Power with none must send a server effect when used, unless its presentation is
    /// native (DuelsFx.NativePresentation).</summary>
    static void PowerPresentationCoverage()
    {
        var path = System.IO.Path.Combine(dataDir, "carddef-effects.tsv");
        Check(System.IO.File.Exists(path), "missing " + path);
        var noEffect = new HashSet<string>(System.IO.File.ReadAllLines(path).Skip(1).Select(l => l.Split('	'))
            .Where(c => c.Length >= 2 && c[1].Trim() == "").Select(c => c[0]), StringComparer.Ordinal);
        var checkedPowers = new List<string>();
        foreach (var hero in catalog.Heroes)
        {
            if (!registry.IsImplemented(hero.HeroCardId)) continue;
            var cls = EnginePool.HeroClasses(catalog.Card(hero.HeroCardId)).Select(x => (CardClass)Enum.Parse(typeof(CardClass), x)).First();
            foreach (var power in hero.Powers.Where(noEffect.Contains))
            {
                if (DuelsFx.NativePresentation.Contains(power)) { checkedPowers.Add(power + "(native)"); continue; }
                var g = PowerGame(hero.HeroCardId, power, cls, false, true);
                var me = g.CurrentPlayer;
                ToBoard(me.Opponent, BigMinion(6));
                var mine = ToBoard(me, BigMinion(6)); mine.Damage = 2;
                ToHand(me, Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Cost == 7).OrderBy(k => k.Id, StringComparer.Ordinal).First().Id);   // a 5+ cost card (Invigorating Bloom)
                Mana(me, 10);
                var opt = me.Options().OfType<HeroPowerTask>().FirstOrDefault();
                Check(opt != null, power + " not usable in the coverage game");
                int mark = g.PowerHistory.Full.Count;
                Process(g, opt);
                Check(Rows(g, mark).Any(e => e is PowerHistorySubSpellStart), power + ": no client effect at all (empty CardDef and no server sub-spell)");
                checkedPowers.Add(power);
            }
        }
        Check(checkedPowers.Count >= 6, "covered " + string.Join(",", checkedPowers.ToArray()));
    }

    // ---- Omu ---------------------------------------------------------------------------------------------------------

    static Game OmuGame(string power, IList<string> deck = null) { return HeroGame(OmuContent.Hero, power, CardClass.DRUID, deck, null); }

    static void TestOmuHero()
    {
        var hero = catalog.Hero(OmuContent.Hero);
        Check(hero != null && hero.Powers.OrderBy(x => x).SequenceEqual(OmuContent.Powers.OrderBy(x => x)) && hero.Treasures.OrderBy(x => x).SequenceEqual(OmuContent.Treasures.OrderBy(x => x)), "catalog loadout");
        Check(EnginePool.HeroClasses(catalog.Card(OmuContent.Hero)).SequenceEqual(new[] { "DRUID" }), "class");
        foreach (var power in OmuContent.Powers)
        {
            var g = OmuGame(power);
            Check(g.Player1.Hero.Card.Id == OmuContent.Hero && g.Player1.HeroClass == CardClass.DRUID && g.Player1.Hero.HeroPower.Card.Id == power, "hero with " + power);
        }
        Check(Cards.FromId(OmuContent.Sapling).ATK == 1 && Cards.FromId(OmuContent.Sapling).Health == 1 && Cards.FromId(OmuContent.Treant).ATK == 2, "tokens");
    }

    static void TestNaturesGifts()
    {
        // Choose One: two options offered
        var g = PowerGame(OmuContent.Hero, OmuContent.NaturesGifts, CardClass.DRUID, false, true);
        var p = g.Player1;
        var options = p.Options().OfType<HeroPowerTask>().ToList();
        Check(options.Count == 2 && options.Select(o => o.ChooseOne).OrderBy(x => x).SequenceEqual(new[] { 1, 2 }), "Choose One options " + options.Count);
        int mark = g.PowerHistory.Full.Count;
        Process(g, options.First(o => o.ChooseOne == 1));
        Check(p.Hero.AttackDamage == 2, "+2 Attack: " + p.Hero.AttackDamage);
        var block = Rows(g, mark).OfType<PowerHistoryBlockStart>().FirstOrDefault(b => b.BlockType == BlockType.PLAY && b.Source == p.Hero.HeroPower.Id);
        Check(block != null && block.Index == 0, "the client is not told the first choice (PLAY SubOption " + (block == null ? -9 : block.Index) + ")");
        var g1 = PowerGame(OmuContent.Hero, OmuContent.NaturesGifts, CardClass.DRUID, false, true);
        int m1 = g1.PowerHistory.Full.Count;
        Process(g1, g1.Player1.Options().OfType<HeroPowerTask>().First(o => o.ChooseOne == 2));
        var b1 = Rows(g1, m1).OfType<PowerHistoryBlockStart>().FirstOrDefault(b => b.BlockType == BlockType.PLAY && b.Source == g1.Player1.Hero.HeroPower.Id);
        Check(b1 != null && b1.Index == 1, "the client is not told the second choice (PLAY SubOption " + (b1 == null ? -9 : b1.Index) + ")");
        EndTurn(g);
        Check(p.Hero.AttackDamage == 0, "Attack lasted past the turn");
        // Spell Damage +2 this turn
        var g2 = PowerGame(OmuContent.Hero, OmuContent.NaturesGifts, CardClass.DRUID, false, false);
        var p2 = g2.Player1;
        Process(g2, p2.Options().OfType<HeroPowerTask>().First(o => o.ChooseOne == 2));
        Check(p2.CurrentSpellPower == 2, "Spell Damage " + p2.CurrentSpellPower);
        var enemy = ToBoard(g2.Player2, BigMinion(6));
        int hp = enemy.Health;
        Cast(g2, p2, SafeSpell);
        Check(enemy.Health == hp - 3, "Arcane Explosion with +2: " + (hp - enemy.Health));
        EndTurn(g2);
        Check(p2.CurrentSpellPower == 0, "Spell Damage lasted past the turn");
    }

    static void TestInvigoratingBloom()
    {
        var g = PowerGame(OmuContent.Hero, OmuContent.InvigoratingBloom, CardClass.DRUID, false, true);   // history: enchantment entities
        var p = g.Player1;
        while (p.HandZone.Count > 0) p.HandZone.Remove(p.HandZone[0]);
        Func<int, string> ofCost = cost => Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Power == null && k.Cost == cost).OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var four = ToHand(p, ofCost(4)); var five = ToHand(p, ofCost(5)); var seven = ToHand(p, ofCost(7)); var six = ToHand(p, ofCost(6));
        CostRules.AddModifier((Playable)six, SabberStoneCore.Enchants.EffectOperator.SUB, 2);   // currently 4: not eligible
        UsePower(g, p, null);
        Check(four.Cost == 4 && five.Cost == 4 && seven.Cost == 6 && six.Cost == 4, "costs " + four.Cost + "/" + five.Cost + "/" + seven.Cost + "/" + six.Cost);
        Check(five.AppliedEnchantments != null && five.AppliedEnchantments.Any(e => e.Card.Id == OmuContent.Invigorated), "no Invigorated enchantment");
        EndTurn(g); EndTurn(g);
        Check(five.Cost == 4 && seven.Cost == 6, "the reduction did not persist");
        Check(Cards.FromId(four.Card.Id).Cost == 4 && Cards.FromId(seven.Card.Id).Cost == 7, "a card definition changed");
    }

    static void TestHarvestTime()
    {
        var g = OmuGame(OmuContent.HarvestTime);
        var p = g.Player1;
        var enemy = ToBoard(g.Player2, BigMinion(6));
        UsePower(g, p, enemy);
        Check(enemy.IsDead || enemy.Zone != g.Player2.BoardZone, "not destroyed");
        Check(g.Player2.BoardZone.Count(m => m.Card.Id == OmuContent.Sapling) == 2 && !p.BoardZone.Any(m => m.Card.Id == OmuContent.Sapling), "Saplings must go to the minion's owner");
        Check(g.Player2.BoardZone.Where(m => m.Card.Id == OmuContent.Sapling).All(m => m.AttackDamage == 1 && m.Health == 1), "Saplings are 1/1");
        NextOwnTurn(g);
        var mine = ToBoard(p, BigMinion(6));
        UsePower(g, p, mine);
        Check(p.BoardZone.Count(m => m.Card.Id == OmuContent.Sapling) == 2, "own minion: my Saplings");
        // a Deathrattle resolves (Harvest Golem: Damaged Golem) before the Saplings
        var g2 = OmuGame(OmuContent.HarvestTime);
        var golem = ToBoard(g2.Player2, "EX1_556");
        UsePower(g2, g2.Player1, golem);
        Check(g2.Player2.BoardZone.Any(m => m.Card.Id == "skele21") && g2.Player2.BoardZone.Count(m => m.Card.Id == OmuContent.Sapling) == 2, "Deathrattle: "
            + string.Join(",", g2.Player2.BoardZone.Select(m => m.Card.Id).ToArray()));
        // a full board: the destroyed slot frees one space
        var g3 = OmuGame(OmuContent.HarvestTime);
        var full = new List<Minion>();
        while (!g3.Player2.BoardZone.IsFull) full.Add(ToBoard(g3.Player2, BigMinion(6)));
        UsePower(g3, g3.Player1, full[0]);
        Check(g3.Player2.BoardZone.Count == 7 && g3.Player2.BoardZone.Count(m => m.Card.Id == OmuContent.Sapling) == 1, "full board: " + g3.Player2.BoardZone.Count(m => m.Card.Id == OmuContent.Sapling) + " Sapling(s)");
    }

    static void TestWardensInsight()
    {
        var g = OmuGame(OmuContent.HarvestTime);
        var p = g.Player1;
        var card = ToHand(p, OmuContent.WardensInsight);
        Check(card.ChooseOne && card.ChooseOnePlayables != null && card.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { OmuContent.WillOfTheWarden, OmuContent.VisionOfTheWarden }), "Choose One sub-cards");
        // Refresh: 10 crystals, 2 locked by Overload
        p.BaseMana = 10; p.UsedMana = 0; p.TemporaryMana = 0; p.OverloadLocked = 2;
        var opt = p.Options().OfType<PlayCardTask>().First(o => o.Source == card && o.ChooseOne == 1);
        Process(g, opt);
        Check(p.UsedMana == 0 && p.RemainingMana == 8, "refresh: remaining " + p.RemainingMana + " used " + p.UsedMana + " locked " + p.OverloadLocked);
        // Treants: one per Mana Crystal (6), board limit
        var g2 = OmuGame(OmuContent.HarvestTime);
        var p2 = g2.Player1;
        Mana(p2, 6);
        var c2 = ToHand(p2, OmuContent.WardensInsight);
        Process(g2, p2.Options().OfType<PlayCardTask>().First(o => o.Source == c2 && o.ChooseOne == 2));
        Check(p2.BoardZone.Count(m => m.Card.Id == OmuContent.Treant) == 6, "Treants " + p2.BoardZone.Count(m => m.Card.Id == OmuContent.Treant));
        var g3 = OmuGame(OmuContent.HarvestTime);
        var p3 = g3.Player1;
        Mana(p3, 10);
        var c3 = ToHand(p3, OmuContent.WardensInsight);
        Process(g3, p3.Options().OfType<PlayCardTask>().First(o => o.Source == c3 && o.ChooseOne == 2));
        Check(p3.BoardZone.Count == 7, "board limit " + p3.BoardZone.Count);
    }

    static void TestMoonbeast()
    {
        var g = OmuGame(OmuContent.HarvestTime);
        var p = g.Player1;
        var beast = ToBoard(p, OmuContent.Moonbeast);
        Check(beast.AttackDamage == 3 && beast.Health == 5 && beast.Card.IsRace(Race.BEAST), "Moonbeast 3/5 Beast");
        EndTurn(g);
        var lunar = p.HandZone.FirstOrDefault(c => c.Card.Id == OmuContent.LunarEclipse);
        var solar = p.HandZone.FirstOrDefault(c => c.Card.Id == OmuContent.SolarEclipse);
        Check(lunar != null && solar != null, "both Eclipses: " + string.Join(",", p.HandZone.Select(c => c.Card.Id).ToArray()));
        Check(lunar.Cost == 0 && solar.Cost == 0, "Eclipses cost " + lunar.Cost + "/" + solar.Cost);
        EndTurn(g);                                                     // my turn again: only my end of turn adds them
        Check(p.HandZone.Count(c => OmuContent.Eclipses.Contains(c.Card.Id)) == 2, "added at the opponent's end of turn");
        // Lunar Eclipse: 3 damage; the next spell this turn costs (2) less
        Mana(p, 10);
        var enemy = ToBoard(g.Player2, BigMinion(6));
        int hp = enemy.Health;
        var spell = ToHand(p, SafeSpell);
        PlayFromHand(g, p, lunar, enemy);
        Check(enemy.Health == hp - 3, "Lunar Eclipse damage " + (hp - enemy.Health));
        Check(spell.Cost == Math.Max(0, spell.Card.Cost - 2), "next spell " + spell.Cost);
        // Solar Eclipse: the next spell casts twice
        var minion = ToBoard(g.Player2, BigMinion(6));
        int mhp = minion.Health;
        PlayFromHand(g, p, solar, null);
        var arcane = ToHand(p, SafeSpell);
        PlayFromHand(g, p, arcane, null);
        Check(minion.Health == mhp - 2, "Solar Eclipse: Arcane Explosion hit " + (mhp - minion.Health) + " times");
        // the cost-0 aura leaves with Moonbeast
        var g2 = OmuGame(OmuContent.HarvestTime);
        var b2 = ToBoard(g2.Player1, OmuContent.Moonbeast);
        EndTurn(g2);
        var l2 = g2.Player1.HandZone.First(c => c.Card.Id == OmuContent.LunarEclipse);
        b2.Destroy(); g2.DeathProcessingAndAuraUpdate();
        Check(l2.Cost == 2, "Eclipse cost without Moonbeast " + l2.Cost);
        // a full hand: what fits
        var g3 = OmuGame(OmuContent.HarvestTime);
        ToBoard(g3.Player1, OmuContent.Moonbeast);
        while (g3.Player1.HandZone.Count < 9) ToHand(g3.Player1, filler);
        EndTurn(g3);
        Check(g3.Player1.HandZone.Count == 10 && g3.Player1.HandZone.Count(c => OmuContent.Eclipses.Contains(c.Card.Id)) == 1, "nearly full hand");
    }

    static void TestHerdingHorn()
    {
        var g = OmuGame(OmuContent.HarvestTime);
        var p = g.Player1;
        PlayFromHand(g, p, ToHand(p, OmuContent.HerdingHorn), null);
        var horn = p.Hero.Weapon;
        Check(horn != null && horn.AttackDamage == 0 && horn.Durability == 3, "Horn " + (horn == null ? "-" : horn.AttackDamage + "/" + horn.Durability));
        var beastId = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.IsRace(Race.BEAST) && k.Power == null && k.Cost <= 3)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var bcBeast = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.IsRace(Race.BEAST) && k[GameTag.BATTLECRY] == 1
                && k.Text != null && k.Text.Trim() == "<b>Battlecry:</b> Draw a card." && (k.PlayRequirements == null || k.PlayRequirements.Count == 0))
            .OrderBy(k => k.Id, StringComparer.Ordinal).FirstOrDefault();
        var buffed = (Minion)ToHand(p, beastId);
        var played = (Minion)PlayFromHand(g, p, buffed, null);
        var copies = p.BoardZone.Where(m => m.Card.Id == beastId).ToList();
        Check(copies.Count == 2 && p.Hero.Weapon != null && p.Hero.Weapon.Durability == 2, "copy " + copies.Count + ", durability " + (p.Hero.Weapon == null ? 0 : p.Hero.Weapon.Durability));
        if (bcBeast != null)
        {
            int hand = p.HandZone.Count;
            PlayFromHand(g, p, ToHand(p, bcBeast.Id), null);
            Check(p.BoardZone.Count(m => m.Card.Id == bcBeast.Id) == 2 && p.HandZone.Count == hand - 1 + 1, "the copy's Battlecry ran (" + bcBeast.Id + "): hand " + p.HandZone.Count + " from " + hand);
        }
        PlayFromHand(g, p, ToHand(p, filler), null);                 // not a Beast
        int dur = p.Hero.Weapon == null ? 0 : p.Hero.Weapon.Durability;
        Check(dur == (bcBeast != null ? 1 : 2), "a non-Beast used Durability: " + dur);
        // the last Durability: the weapon breaks; a full board: no copy, Durability still lost
        var g2 = OmuGame(OmuContent.HarvestTime);
        var p2 = g2.Player1;
        PlayFromHand(g2, p2, ToHand(p2, OmuContent.HerdingHorn), null);
        while (p2.BoardZone.Count < 6) ToBoard(p2, filler);
        PlayFromHand(g2, p2, ToHand(p2, beastId), null);
        Check(p2.BoardZone.Count == 7 && p2.BoardZone.Count(m => m.Card.Id == beastId) == 1 && p2.Hero.Weapon != null && p2.Hero.Weapon.Durability == 2, "full board");
        var g3 = OmuGame(OmuContent.HarvestTime);
        var p3 = g3.Player1;
        PlayFromHand(g3, p3, ToHand(p3, OmuContent.HerdingHorn), null);
        for (int i = 0; i < 3; i++) PlayFromHand(g3, p3, ToHand(p3, beastId), null);
        Check(p3.Hero.Weapon == null && p3.BoardZone.Count(m => m.Card.Id == beastId) == 6, "three Beasts: Horn " + (p3.Hero.Weapon == null ? "gone" : "left"));
    }

    static void TestMycelium()
    {
        var g = PowerGame(OmuContent.Hero, OmuContent.HarvestTime, CardClass.DRUID, false, true);
        var p = g.Player1;
        Check(OmuContent.ChooseOneCards(p).Count >= 6, "Choose One pool " + OmuContent.ChooseOneCards(p).Count);
        int deck = p.DeckZone.Count, hand = p.HandZone.Count;
        var deckBefore = new HashSet<int>(p.DeckZone.Select(c => c.Id));
        PlayFromHand(g, p, ToHand(p, OmuContent.MarvelousMycelium), null);
        int choices = 0;
        for (int guard = 0; guard < 5 && p.Choice != null; guard++)
        {
            var offered = p.Choice.Choices.Select(id => g.IdEntityDic[id].Card).ToList();
            Check(offered.Count == 3 && offered.All(c => c.ChooseOne) && offered.Select(c => c.Id).Distinct().Count() == 3, "offer " + string.Join(",", offered.Select(c => c.Id).ToArray()));
            var d = g.GetPendingDecisions().First(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
            string error;
            Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, new[] { d.Options[0].OptionId }), out error), "answer: " + error);
            choices++;
            Check(p.DeckZone.Count == deck + choices, "after Discover " + choices + ": deck " + p.DeckZone.Count);
        }
        var added = p.DeckZone.Where(c => !deckBefore.Contains(c.Id)).ToList();
        Check(choices == 3 && added.Count == 3 && p.DeckZone.Count == deck + 3 && p.HandZone.Count == hand, "Discovers " + choices + ", shuffled " + added.Count + ", hand " + p.HandZone.Count + " (was " + hand + ")");
        Check(added.All(c => c.ChooseOne && c[GameTag.CHOOSE_BOTH] == 1), "both effects not combined");
        // a combined Choose One card does both when played (Living Roots: 2 damage AND two Saplings)
        var g2 = OmuGame(OmuContent.HarvestTime);
        var p2 = g2.Player1;
        var enemy = ToBoard(g2.Player2, BigMinion(6));
        int hp = enemy.Health;
        var roots = ToHand(p2, "AT_037");
        roots[GameTag.CHOOSE_BOTH] = 1;
        var opt = p2.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == roots && o.Target == enemy);
        Check(opt != null, "a combined Living Roots cannot target");
        Process(g2, opt);
        Check(enemy.Health == hp - 2 && p2.BoardZone.Count(m => m.Card.Id == OmuContent.Sapling) == 2, "combined: damage " + (hp - enemy.Health) + ", Saplings " + p2.BoardZone.Count(m => m.Card.Id == OmuContent.Sapling));
    }

    static void TestAwakenedAncient()
    {
        foreach (int wins in new[] { 0, 4, 8 })
        {
            var g = OmuGame(OmuContent.HarvestTime);
            registry.ApplyRunUpgrades(g, wins, wins);
            var p = g.Player1;
            int n = registry.Upgrades.Value(OmuContent.AwakenedAncient, wins);
            var ancient = ToHand(p, OmuContent.AwakenedAncient);
            Check(ancient[GameTag.TAG_SCRIPT_DATA_NUM_1] == n, wins + " wins: @ " + ancient[GameTag.TAG_SCRIPT_DATA_NUM_1]);
            var enemy = ToBoard(g.Player2, BigMinion(6));
            int hp = enemy.Health, hand = p.HandZone.Count, armor = p.Hero.Armor;
            PlayFromHand(g, p, ancient, enemy);
            Check(((Minion)ancient).HasTaunt && enemy.Health == hp - n && p.HandZone.Count == hand - 1 + n && p.Hero.Armor == armor + n,
                wins + " wins: damage " + (hp - enemy.Health) + " drew " + (p.HandZone.Count - hand + 1) + " armor " + (p.Hero.Armor - armor) + " (expected " + n + ")");
        }
        // no target available: draw and Armor still happen
        var g2 = OmuGame(OmuContent.HarvestTime);
        var p2 = g2.Player1;
        var a2 = ToHand(p2, OmuContent.AwakenedAncient);
        var opt = p2.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == a2 && o.Target == null);
        if (opt == null) opt = p2.Options().OfType<PlayCardTask>().First(o => o.Source == a2);
        int arm = p2.Hero.Armor;
        Mana(p2, 10);
        Process(g2, opt);
        Check(p2.Hero.Armor == arm + 1, "armor without a minion target");
        Check(registry.Upgrades.Improves(OmuContent.AwakenedAncient) && registry.Upgrades.Value(OmuContent.AwakenedAncient, 1) == 1
            && registry.Upgrades.Value(OmuContent.AwakenedAncient, 2) == 2 && registry.Upgrades.Value(OmuContent.AwakenedAncient, 13) == 8, "upgrade schedule (0.34: completed matches)");
    }

    static void TestZukara()
    {
        var g = OmuGame(OmuContent.HarvestTime);
        var p = g.Player1;
        ToBoard(p, OmuContent.Zukara);
        var big = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Health >= 11 && k.Power == null && k[GameTag.TAUNT] == 0)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var enemy = ToBoard(g.Player2, big);
        int hp = enemy.Health;
        Mana(p, 10);
        PlayFromHand(g, p, ToHand(p, "CS2_032"), null);               // Flamestrike (7): 5 to all enemy minions, cast twice
        Check(enemy.Health == hp - 10, "Flamestrike (5) + recast: " + (hp - enemy.Health) + " damage (expected 10)");
        // a cheap spell: no recast
        int hp2 = enemy.Health;
        Cast(g, p, SafeSpell);
        Check(enemy.Health == hp2 - 1, "a 2-cost spell was recast");
        // a targeted 4-cost spell: recast with a random target, exactly once
        var g2 = OmuGame(OmuContent.HarvestTime);
        var p2 = g2.Player1;
        ToBoard(p2, OmuContent.Zukara);
        int heroHp = g2.Player2.Hero.Health, myHp = p2.Hero.Health;
        PlayFromHand(g2, p2, ToHand(p2, "CS2_029"), g2.Player2.Hero);  // Fireball (4)
        int total = (heroHp - g2.Player2.Hero.Health) + (myHp - p2.Hero.Health) + p2.BoardZone.Sum(m => m.Damage);
        Check(total == 12 || (total == 6 && p2.BoardZone.All(m => m.Card.Id != OmuContent.Zukara)), "Fireball + random recast: total damage " + total);
    }

    static void OmuRun()
    {
        string folder = Work("omu-run");
        var m = Manager(folder);
        m.NewRun(SeedOffering(OmuContent.Hero, 1010));
        Check(m.Current.HeroOffer.Contains(OmuContent.Hero), "hero offer " + string.Join(",", m.Current.HeroOffer.ToArray()));
        m.ChooseHero(OmuContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "DRUID" }), "classes");
        Check(m.Current.PowerOffer.Count == 3 && m.Current.PowerOffer.All(OmuContent.Powers.Contains), "power offer " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(OmuContent.HarvestTime);
        Check(m.Current.TreasureOffer.Count == 6 && m.Current.TreasureOffer.All(OmuContent.Treasures.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(OmuContent.MarvelousMycelium);
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "DRUID" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("DRUID")), "a non-Druid card is eligible");
        var priest = m.Pool.EligibleSingles(new[] { "PRIEST" }).First(c => c.Class == "PRIEST").Id;
        Check(m.ValidateDeck(eligible.Take(14).Select(c => c.Id).Concat(new[] { priest }).ToList()).Count > 0, "a Priest card was accepted in Omu's deck");
        var deck = AutoDeck(m, 1010);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == OmuContent.Hero && setup.PlayerHeroPowerId == OmuContent.HarvestTime && setup.PlayerDeck.Count == 16
            && setup.PlayerDeck.Count(id => OmuContent.Treasures.Contains(id)) == 1, "setup");
        var others = MozakiContent.Treasures.Concat(IlluciaContent.Treasures).Concat(TuralyonContent.Treasures).Concat(StelinaContent.Treasures);
        Check(!setup.PlayerDeck.Any(others.Contains), "another hero's card in Omu's match");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == OmuContent.Hero && g.Player1.HeroClass == CardClass.DRUID && g.Player1.Hero.HeroPower.Card.Id == OmuContent.HarvestTime, "engine hero");
        var again = Reopen(folder);
        var st = again.LoadCurrent();
        Check(st.HeroCardId == OmuContent.Hero && st.SignatureTreasureId == OmuContent.MarvelousMycelium && st.Deck.SequenceEqual(deck), "save/load");
    }
}
