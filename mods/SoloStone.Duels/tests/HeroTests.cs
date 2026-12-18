using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>0.7: Turalyon's last three treasures, Star Student Stelina (3 Hero Powers, 6 Signature Treasures), the
/// two-hero run flow and treasure availability. Engine/logic only: nothing here proves the client presentation.</summary>
public static partial class DuelsTests
{
    static void RunHeroContentTests()
    {
        Run("treasure: Men at Arms (Recruits +2/+2 in hand and board, for the rest of the game)", TestMenAtArms, TuralyonContent.MenAtArms);
        Run("treasure: Humble Blessings (minions 3/3/3 on board, in hand, drawn later)", TestHumbleBlessings, TuralyonContent.HumbleBlessings);
        Run("treasure: Favored Racer (Rush, casts @ Blessings on itself; improves during run)", TestFavoredRacer, TuralyonContent.FavoredRacer);
        Run("hero: Star Student Stelina starts as a Demon Hunter with the chosen power", TestStelinaHero, StelinaContent.Hero);
        Run("hero power: Infernal Strike (+1 Attack, Second Slice after a kill)", TestInfernalStrike, StelinaContent.InfernalStrike);
        Run("hero power: Outlander (only after an Outcast card; Discover a Fel spell)", TestOutlander, StelinaContent.Outlander);
        Run("hero power: Illidari Strike (two 1/1 Rush Illidari attack the chosen enemy)", TestIllidariStrike, StelinaContent.IllidariStrike);
        Run("treasure: Summoning Ritual (3 Demons from the deck, Dormant 2 turns)", TestSummoningRitual, StelinaContent.SummoningRitual);
        Run("treasure: Mo'arg Outcast (replays cards played from either end of the hand)", TestMoargOutcast, StelinaContent.MoargOutcast);
        Run("treasure: Gift of the Legion (+1 Attack per death this turn; Outcast returns it)", TestGiftOfTheLegion, StelinaContent.GiftOfTheLegion);
        Run("treasure: Binding Chains (three random enemy minions Dormant 2 turns)", TestBindingChains, StelinaContent.BindingChains);
        Run("treasure: Blade of Quickening (draws @ Outcast cards, 1 cheaper; improves during run)", TestBladeOfQuickening, StelinaContent.BladeOfQuickening);
        Run("treasure: Traktamer Aelessa (a Demon Companion follows the hero's attack)", TestTraktamerAelessa, StelinaContent.TraktamerAelessa);
    }

    static void RunHeroRunTests()
    {
        Run("heroes 0.14: Turalyon, Stelina, Mozaki, Illucia, Omu, Lilian, Slate, Willow, Fireheart, Sai and Rattlegore are all offered, each with 3 powers and 6 unlocked treasures", TwoHeroOffer, null);
        Run("heroes 0.7: a Stelina run (Demon Hunter deck rules, her loadout, engine game, save/load, no Turalyon leakage)", StelinaRun, null);
        Run("heroes 0.7: every scripted treasure is eligible without unlocks; rewards stay choices, never auto-granted", TreasureAvailability, null);
        Run("heroes 0.7: 'improves during run' counts follow the run's completed matches (0.34: 1..8)", ImprovingCounts, null);
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------

    static Game HeroGame(string hero, string power, CardClass cls, IList<string> p1Deck, IList<string> p2Deck)
    {
        var config = new GameConfig
        {
            Player1HeroCard = EngineCards.HeroForMatch(catalog.Card(hero), catalog.Card(power), 30),
            Player1HeroClass = cls, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = MatchConfigurator.Cards(p1Deck ?? Enumerable.Repeat(filler, 20)),
            Player2Deck = MatchConfigurator.Cards(p2Deck ?? Enumerable.Repeat(filler, 20)),
            FormatType = FormatType.FT_WILD, StartPlayer = 1, Shuffle = false, SkipMulligan = true, History = false, Logging = false, RandomSeed = 11
        };
        config.Player1HeroCard.Implemented = true;
        var game = new Game(config);
        game.StartGame();
        Mana(game.Player1, 10);
        return game;
    }

    static Game StelinaGame(string power) { return HeroGame(StelinaContent.Hero, power, CardClass.DEMONHUNTER, null, null); }

    static IPlayable PlayFromHand(Game g, Controller p, IPlayable card, ICharacter target)
    {
        Mana(p, 10);
        var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card && (target == null || o.Target == target));
        Check(option != null, "no play option for " + card.Card.Id);
        Process(g, option);
        return card;
    }

    static void AnswerAnyChoice(Game g)
    {
        for (int guard = 0; guard < 4; guard++)
        {
            var d = g.GetPendingDecisions().FirstOrDefault(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
            if (d == null) return;
            string error;
            Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, new[] { d.Options[0].OptionId }), out error), "answer: " + error);
        }
    }

    static void HeroAttack(Game g, Controller p, ICharacter target)
    {
        var attack = p.Options().OfType<HeroAttackTask>().FirstOrDefault(o => o.Target == target);
        Check(attack != null, "the hero cannot attack " + (target == null ? "-" : target.Card.Id));
        Process(g, attack);
    }

    static string OutcastSpell()
    {
        var c = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.SPELL && k[GameTag.OUTCAST] == 1
                && (k.PlayRequirements == null || k.PlayRequirements.Count == 0) && k.Cost <= 4)
            .OrderBy(k => k.Cost).ThenBy(k => k.Id, StringComparer.Ordinal).FirstOrDefault();
        Check(c != null, "no untargeted Outcast spell in the engine");
        return c.Id;
    }

    static List<string> OutcastCards(int n)
    {
        return Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k[GameTag.OUTCAST] == 1 && k.Type == CardType.SPELL)
            .OrderBy(k => k.Id, StringComparer.Ordinal).Select(k => k.Id).Take(n).ToList();
    }

    static string VanillaDemon()
    {
        var c = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.IsRace(Race.DEMON)
                && k.Power == null && k.Cost <= 6).OrderBy(k => k.Id, StringComparer.Ordinal).FirstOrDefault()
            ?? Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.IsRace(Race.DEMON)).OrderBy(k => k.Id, StringComparer.Ordinal).First();
        return c.Id;
    }

    // ---- Turalyon ------------------------------------------------------------------------------------------------------

    static void TestMenAtArms()
    {
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
        var p = g.Player1;
        var before = ToBoard(p, TuralyonContent.Recruit);
        Play(g, p, TuralyonContent.MenAtArms, null);
        Check(before.AttackDamage == 3 && before.Health == 3, "board recruit " + before.AttackDamage + "/" + before.Health);
        Process(g, HeroPowerTask.Any(p));      // Bring on Recruits: one on the board, one in hand
        var summoned = p.BoardZone.Last(m => m.Card.Id == TuralyonContent.Recruit);
        var inHand = (Minion)p.HandZone.Last(c => c.Card.Id == TuralyonContent.Recruit);
        Check(summoned.AttackDamage == 3 && summoned.Health == 3, "new recruit " + summoned.AttackDamage + "/" + summoned.Health);
        Check(inHand.AttackDamage == 3 && inHand.Health == 3, "recruit in hand " + inHand.AttackDamage + "/" + inHand.Health);
        var other = ToBoard(p, filler);
        Check(other.AttackDamage == Cards.FromId(filler).ATK, "a non-recruit was buffed");
        EndTurn(g); EndTurn(g);
        Check(before.AttackDamage == 3 && before.Health == 3, "the buff did not last");
    }

    static void TestHumbleBlessings()
    {
        var big = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Cost >= 6 && k.Power == null)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var deck = Enumerable.Repeat(filler, 10).Concat(Enumerable.Repeat(big, 10)).ToList();
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, deck, null);
        var p = g.Player1;
        var board = ToBoard(p, filler);
        var hand = (Minion)ToHand(p, big);
        Play(g, p, TuralyonContent.HumbleBlessings, null);
        Check(board.AttackDamage == 3 && board.Health == 3, "board " + board.AttackDamage + "/" + board.Health);
        Check(hand.AttackDamage == 3 && hand.Health == 3 && hand.Cost == 3, "hand " + hand.Cost + " " + hand.AttackDamage + "/" + hand.Health);
        EndTurn(g); EndTurn(g);                                            // the rest of the game: a card drawn later too
        var drawn = p.HandZone.OfType<Minion>().Last();
        Check(drawn.AttackDamage == 3 && drawn.Health == 3 && drawn.Cost == 3, "drawn " + drawn.Card.Id + " " + drawn.Cost + " " + drawn.AttackDamage + "/" + drawn.Health);
    }

    static void TestFavoredRacer()
    {
        Check(TuralyonContent.Blessings().Count >= 2, "Blessing pool " + string.Join(",", TuralyonContent.Blessings().Select(c => c.Id).ToArray()));
        foreach (int n in new[] { 1, 2, 3 })
        {
            var g = NewGame(TuralyonContent.BringOnRecruits, 30, null, null);
            var p = g.Player1;
            var racer = ToHand(p, TuralyonContent.FavoredRacer);
            racer[GameTag.TAG_SCRIPT_DATA_NUM_1] = n;
            var poolIdsBefore = new HashSet<string>(TuralyonContent.Blessings().Select(c => c.Id));
            int spellsBefore = p.GraveyardZone.Count(c => c is Spell && poolIdsBefore.Contains(c.Card.Id));
            PlayFromHand(g, p, racer, null);
            var m = (Minion)racer;
            Check(m.Zone == p.BoardZone && m.IsRush, "Racer on board with Rush");
            var blessings = new HashSet<string>(TuralyonContent.Blessings().Select(c => c.Name));
            var poolIds = new HashSet<string>(TuralyonContent.Blessings().Select(c => c.Id));
            int cast = p.GraveyardZone.Count(c => c is Spell && poolIds.Contains(c.Card.Id)) - spellsBefore;   // each cast Blessing ends in the graveyard
            Check(m.AttackDamage > 3 || m.Health > 3 || (m.AppliedEnchantments != null && m.AppliedEnchantments.Count > 0) || p.GraveyardZone.Any(c => c.Card.Id == "EX1_363"), "no Blessing effect on the Racer");
            Check(cast == n, "Blessings on the Racer: " + cast + " (expected " + n + "); enchantments ["
                + (m.AppliedEnchantments == null ? "" : string.Join(",", m.AppliedEnchantments.Select(e => e.Card.Id + ":" + e.Card.Name).ToArray()))
                + "] stats " + m.AttackDamage + "/" + m.Health + " graveyard [" + string.Join(",", p.GraveyardZone.Select(c => c.Card.Id).ToArray())
                + "] setaside [" + string.Join(",", p.SetasideZone.Select(c => c.Card.Id).ToArray()) + "] pool " + string.Join(",", TuralyonContent.Blessings().Select(c => c.Id).ToArray()));
        }
    }

    // ---- Stelina -------------------------------------------------------------------------------------------------------

    static void TestStelinaHero()
    {
        var g = StelinaGame(StelinaContent.IllidariStrike);
        Check(g.Player1.Hero.Card.Id == StelinaContent.Hero && g.Player1.HeroClass == CardClass.DEMONHUNTER, "hero " + g.Player1.Hero.Card.Id + " " + g.Player1.HeroClass);
        Check(g.Player1.Hero.HeroPower.Card.Id == StelinaContent.IllidariStrike && g.Player1.Hero.Health == 30, "power " + g.Player1.Hero.HeroPower.Card.Id);
        Check(catalog.Hero(StelinaContent.Hero).Powers.SequenceEqual(new[] { StelinaContent.InfernalStrike, StelinaContent.Outlander, StelinaContent.IllidariStrike }), "catalog powers");
    }

    static void TestInfernalStrike()
    {
        var g = StelinaGame(StelinaContent.InfernalStrike);
        var p = g.Player1;
        Process(g, HeroPowerTask.Any(p));
        Check(p.Hero.AttackDamage == 1 && p.RemainingMana == 9, "attack " + p.Hero.AttackDamage + " mana " + p.RemainingMana);
        var victim = ToBoard(g.Player2, "CS2_101t");                 // 1/1
        int hand = p.HandZone.Count;
        HeroAttack(g, p, victim);
        Check(victim.IsDead || victim.Zone != g.Player2.BoardZone, "the 1/1 survived");
        Check(p.HandZone.Count == hand + 1 && p.HandZone.Last().Card.Id == StelinaContent.SecondSlice, "no Second Slice");
        Play(g, p, StelinaContent.SecondSlice, null);
        Check(p.Hero.AttackDamage == 3, "Second Slice: attack " + p.Hero.AttackDamage);
        EndTurn(g);
        Check(g.Player1.Hero.AttackDamage == 0, "Infernal Strike / Second Slice did not end with the turn");
        // no kill -> no slice
        var g2 = StelinaGame(StelinaContent.InfernalStrike);
        var p2 = g2.Player1;
        Process(g2, HeroPowerTask.Any(p2));
        int h2 = p2.HandZone.Count;
        HeroAttack(g2, p2, g2.Player2.Hero);
        Check(p2.HandZone.Count == h2, "a Second Slice without a kill");
    }

    static void TestOutlander()
    {
        var g = StelinaGame(StelinaContent.Outlander);
        var p = g.Player1;
        Check(!p.Options().Any(o => o is HeroPowerTask), "Outlander usable before an Outcast card");
        Check(StelinaContent.FelSpells(p).Count >= 3, "Fel spell pool " + StelinaContent.FelSpells(p).Count);
        var outcast = ToHand(p, OutcastSpell());      // played from the right end
        PlayFromHand(g, p, outcast, null);
        AnswerAnyChoice(g);
        Check(p.Options().Any(o => o is HeroPowerTask), "Outlander not usable after an Outcast card");
        int hand = p.HandZone.Count;
        Process(g, HeroPowerTask.Any(p));
        var d = g.GetPendingDecisions().FirstOrDefault(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
        Check(d != null && d.Options.Count == 3, "no 3-card Discover");
        AnswerAnyChoice(g);
        var got = p.HandZone.Last();
        Check(p.HandZone.Count == hand + 1 && got.Card.Type == CardType.SPELL && got.Card[GameTag.SPELL_SCHOOL] == 7, "discovered " + got.Card.Id);
        EndTurn(g); EndTurn(g);
        Check(!g.Player1.Options().Any(o => o is HeroPowerTask), "Outlander still usable next turn without an Outcast card");
    }

    static void TestIllidariStrike()
    {
        var g = StelinaGame(StelinaContent.IllidariStrike);
        var p = g.Player1;
        var big = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Health >= 5 && k.Power == null)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var enemy = ToBoard(g.Player2, big);
        int hp = enemy.Health;
        Check(!p.Options().OfType<HeroPowerTask>().Any(o => o.Target == p.Hero || o.Target == g.Player2.Hero), "Illidari Strike may only target enemy minions");
        var opt = p.Options().OfType<HeroPowerTask>().FirstOrDefault(o => o.Target == enemy);
        Check(opt != null, "Illidari Strike cannot target the enemy minion");
        Process(g, opt);
        var initiates = p.BoardZone.Where(m => m.Card.Id == StelinaContent.IllidariInitiate).ToList();
        Check(initiates.Count == 2 || p.GraveyardZone.Count(c => c.Card.Id == StelinaContent.IllidariInitiate) + initiates.Count == 2, "initiates " + initiates.Count);
        Check(enemy.Health == hp - 2, "the target took " + (hp - enemy.Health) + " (expected 2)");
        // no enemy minion: not usable
        var g2 = StelinaGame(StelinaContent.IllidariStrike);
        Check(!g2.Player1.Options().Any(o => o is HeroPowerTask), "usable without an enemy minion");
    }

    static void TestSummoningRitual()
    {
        string demon = VanillaDemon();
        var deck = Enumerable.Repeat(filler, 15).Concat(Enumerable.Repeat(demon, 5)).ToList();
        var g = HeroGame(StelinaContent.Hero, StelinaContent.InfernalStrike, CardClass.DEMONHUNTER, deck, null);
        var p = g.Player1;
        int deckDemons = p.DeckZone.Count(c => c.Card.Id == demon);
        Play(g, p, StelinaContent.SummoningRitual, null);
        var summoned = p.BoardZone.Where(m => m.Card.Id == demon).ToList();
        Check(summoned.Count == 3 && p.DeckZone.Count(c => c.Card.Id == demon) == deckDemons - 3, "demons summoned " + summoned.Count);
        Check(summoned.All(m => m.IsDormant), "not Dormant");
        EndTurn(g); EndTurn(g);
        Check(summoned.All(m => m.IsDormant), "awake after 1 turn");
        EndTurn(g); EndTurn(g);
        Check(summoned.All(m => !m.IsDormant), "still Dormant after 2 turns");
    }

    static void TestMoargOutcast()
    {
        var g = StelinaGame(StelinaContent.InfernalStrike);
        var p = g.Player1;
        ToBoard(p, StelinaContent.MoargOutcast);
        // rightmost card: replayed
        var edge = ToHand(p, filler);
        int before = p.BoardZone.Count(m => m.Card.Id == filler);
        PlayFromHand(g, p, edge, null);
        Check(p.BoardZone.Count(m => m.Card.Id == filler) == before + 2, "edge play not replayed: " + (p.BoardZone.Count(m => m.Card.Id == filler) - before));
        // a middle card: played once
        var middle = ToHand(p, filler);
        ToHand(p, "CS2_101t");
        before = p.BoardZone.Count(m => m.Card.Id == filler);
        PlayFromHand(g, p, middle, null);
        Check(p.BoardZone.Count(m => m.Card.Id == filler) == before + 1, "middle play replayed");
    }

    static void TestGiftOfTheLegion()
    {
        var g = StelinaGame(StelinaContent.InfernalStrike);
        var p = g.Player1;
        foreach (var m in new[] { ToBoard(p, "CS2_101t"), ToBoard(g.Player2, "CS2_101t") })
        {
            m[GameTag.DAMAGE] = 1;   // dies at the next death check
        }
        Play(g, p, "CS2_101t", null);   // any play runs the death phase
        int died = p.NumFriendlyMinionsThatDiedThisTurn + g.Player2.NumFriendlyMinionsThatDiedThisTurn;
        Check(died >= 2, "setup: deaths this turn " + died);
        // middle of the hand: +1 Attack per death, not returned
        var gift = ToHand(p, StelinaContent.GiftOfTheLegion);
        ToHand(p, "CS2_101t");
        int attack = p.Hero.AttackDamage;
        PlayFromHand(g, p, gift, null);
        Check(p.Hero.AttackDamage == attack + died, "attack " + p.Hero.AttackDamage + " (deaths " + died + ")");
        Check(!p.HandZone.Any(c => c.Card.Id == StelinaContent.GiftOfTheLegion), "returned without Outcast");
        // from the end of the hand (Outcast): returns to hand
        var edge = ToHand(p, StelinaContent.GiftOfTheLegion);
        PlayFromHand(g, p, edge, null);
        Check(p.HandZone.Any(c => c.Card.Id == StelinaContent.GiftOfTheLegion), "Outcast: not returned to hand");
        EndTurn(g);
        Check(g.Player1.Hero.AttackDamage == 0, "the Attack did not end with the turn");
    }

    static void TestBindingChains()
    {
        var g = StelinaGame(StelinaContent.InfernalStrike);
        var p = g.Player1;
        var enemies = Enumerable.Range(0, 4).Select(i => ToBoard(g.Player2, filler)).ToList();
        Play(g, p, StelinaContent.BindingChains, null);
        Check(enemies.Count(m => m.IsDormant) == 3, "dormant " + enemies.Count(m => m.IsDormant));
        Check(!p.BoardZone.Any(m => m.IsDormant), "a friendly minion went Dormant");
        var g2 = StelinaGame(StelinaContent.InfernalStrike);
        var one = ToBoard(g2.Player2, filler);
        Play(g2, g2.Player1, StelinaContent.BindingChains, null);
        Check(one.IsDormant, "a single enemy minion was not chained");
    }

    static void TestBladeOfQuickening()
    {
        var outcast = OutcastCards(4);
        Check(outcast.Count >= 2, "Outcast pool");
        foreach (int n in new[] { 1, 2 })
        {
            var deck = Enumerable.Repeat(filler, 16).Concat(outcast.Take(4)).ToList();
            var g = HeroGame(StelinaContent.Hero, StelinaContent.InfernalStrike, CardClass.DEMONHUNTER, deck, null);
            var p = g.Player1;
            var blade = ToHand(p, StelinaContent.BladeOfQuickening);
            blade[GameTag.TAG_SCRIPT_DATA_NUM_1] = n;
            var handBefore = new HashSet<int>(p.HandZone.Select(c => c.Id));
            PlayFromHand(g, p, blade, null);
            Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == StelinaContent.BladeOfQuickening && p.Hero.Weapon.AttackDamage == 4 && p.Hero.Weapon.Durability == 2, "weapon");
            var drawn = p.HandZone.Where(c => !handBefore.Contains(c.Id)).ToList();
            Check(drawn.Count == n && drawn.All(c => c.Card[GameTag.OUTCAST] == 1), "drew " + drawn.Count + " (expected " + n + " Outcast)");
            Check(drawn.All(c => c.Cost == Math.Max(0, c.Card.Cost - 1)), "not 1 cheaper: " + string.Join(",", drawn.Select(c => c.Card.Cost + "->" + c.Cost).ToArray()));
        }
    }

    static void TestTraktamerAelessa()
    {
        var g = StelinaGame(StelinaContent.InfernalStrike);
        var p = g.Player1;
        ToBoard(p, StelinaContent.TraktamerAelessa);
        var big = Cards.All.Where(k => k != null && k.Collectible && k.Implemented && k.Type == CardType.MINION && k.Health >= 6 && k.ATK <= 2 && k.Power == null)
            .OrderBy(k => k.Id, StringComparer.Ordinal).First().Id;
        var enemy = ToBoard(g.Player2, big);
        int hp = enemy.Health;
        Process(g, HeroPowerTask.Any(p));          // +1 Attack
        HeroAttack(g, p, enemy);
        var companion = p.BoardZone.FirstOrDefault(m => StelinaContent.Companions.Contains(m.Card.Id));
        bool died = p.GraveyardZone.Any(c => StelinaContent.Companions.Contains(c.Card.Id));
        Check(companion != null || died, "no Demon Companion");
        Check(enemy.Health < hp - 1, "the companion did not attack the same target (" + hp + " -> " + enemy.Health + ")");
    }

    // ---- run flow -----------------------------------------------------------------------------------------------------

    static void TwoHeroOffer()
    {
        var m = Manager(Work("two-heroes"));
        var heroes = m.PlayableHeroes().Select(h => h.HeroCardId).ToList();
        Check(heroes.Contains(TuralyonContent.Hero) && heroes.Contains(StelinaContent.Hero) && heroes.Contains(MozakiContent.Hero) && heroes.Contains(IlluciaContent.Hero) && heroes.Contains(OmuContent.Hero) && heroes.Contains(LilianContent.Hero) && heroes.Contains(SlateContent.Hero) && heroes.Contains(WillowContent.Hero) && heroes.Contains(FireheartContent.Hero) && heroes.Contains(SaiContent.Hero) && heroes.Contains(RattlegoreContent.Hero), "playable heroes " + string.Join(",", heroes.ToArray()));
        var roster = HeroRegistry.Build(catalog, registry, id => EnginePool.HeroClasses(catalog.Card(id)));
        var playable = roster.Where(h => h.Playable).Select(h => h.HeroCardId).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Check(playable.SequenceEqual(new[] { TuralyonContent.Hero, StelinaContent.Hero, MozakiContent.Hero, IlluciaContent.Hero, OmuContent.Hero, LilianContent.Hero, SlateContent.Hero, WillowContent.Hero, FireheartContent.Hero, SaiContent.Hero, RattlegoreContent.Hero, RenoContent.Hero }.OrderBy(x => x, StringComparer.Ordinal)),
            "registry playable: " + string.Join(",", playable.ToArray()) + " (no placeholder heroes may be offered)");
        Check(roster.First(h => h.HeroCardId == StelinaContent.Hero).Classes.SequenceEqual(new[] { "DEMONHUNTER" })
            && roster.First(h => h.HeroCardId == TuralyonContent.Hero).Classes.SequenceEqual(new[] { "PALADIN" })
            && roster.First(h => h.HeroCardId == MozakiContent.Hero).Classes.SequenceEqual(new[] { "MAGE" })
            && roster.First(h => h.HeroCardId == IlluciaContent.Hero).Classes.SequenceEqual(new[] { "PRIEST" })
            && roster.First(h => h.HeroCardId == OmuContent.Hero).Classes.SequenceEqual(new[] { "DRUID" })
            && roster.First(h => h.HeroCardId == LilianContent.Hero).Classes.SequenceEqual(new[] { "ROGUE" })
            && roster.First(h => h.HeroCardId == FireheartContent.Hero).Classes.SequenceEqual(new[] { "SHAMAN" })
            && roster.First(h => h.HeroCardId == SaiContent.Hero).Classes.SequenceEqual(new[] { "DEATHKNIGHT" })
            && roster.First(h => h.HeroCardId == RattlegoreContent.Hero).Classes.SequenceEqual(new[] { "WARRIOR" }), "registry classes");
        foreach (var id in new[] { TuralyonContent.Hero, StelinaContent.Hero, MozakiContent.Hero, IlluciaContent.Hero, OmuContent.Hero, LilianContent.Hero, FireheartContent.Hero, SaiContent.Hero, RattlegoreContent.Hero })
        {
            var hero = catalog.Hero(id);
            Check(hero.Powers.Count == 3 && hero.Powers.All(registry.IsPlayable), id + " powers playable " + hero.Powers.Count(registry.IsPlayable));
            Check(hero.Treasures.Count == 6 && hero.Treasures.All(registry.IsPlayable), id + " treasures playable " + string.Join(",", hero.Treasures.Where(t => !registry.IsPlayable(t)).ToArray()));
        }
    }

    static void StelinaRun()
    {
        string folder = Work("stelina-run");
        var m = Manager(folder);
        m.NewRun(SeedOffering(StelinaContent.Hero, 707, TuralyonContent.Hero));
        Check(m.Current.HeroOffer.Contains(StelinaContent.Hero) && m.Current.HeroOffer.Contains(TuralyonContent.Hero), "hero offer " + string.Join(",", m.Current.HeroOffer.ToArray()));
        m.ChooseHero(StelinaContent.Hero);
        Check(m.Current.HeroClasses.SequenceEqual(new[] { "DEMONHUNTER" }), "classes " + string.Join(",", m.Current.HeroClasses.ToArray()));
        Check(m.Current.PowerOffer.All(StelinaContent.Powers.Contains) && m.Current.PowerOffer.Count == 3, "power offer " + string.Join(",", m.Current.PowerOffer.ToArray()));
        m.ChoosePower(StelinaContent.Outlander);
        Check(m.Current.TreasureOffer.Count == 6 && m.Current.TreasureOffer.All(StelinaContent.Treasures.Contains), "treasure offer " + string.Join(",", m.Current.TreasureOffer.ToArray()));
        m.ChooseSignatureTreasure(StelinaContent.MoargOutcast);
        // deck rules: Demon Hunter + neutral only, one copy each, 15 cards
        var eligible = m.Pool.EligibleSingles(m.Current.HeroClasses);
        Check(eligible.All(c => c.Class == "DEMONHUNTER" || c.Class == "NEUTRAL" || c.AllowedFor.Contains("DEMONHUNTER")), "a non-DH card is eligible");
        Check(!eligible.Any(c => c.Class == "PALADIN"), "Paladin cards eligible for Stelina");
        var paladinCard = m.Pool.EligibleSingles(new[] { "PALADIN" }).First(c => c.Class == "PALADIN").Id;
        Check(m.ValidateDeck(eligible.Take(14).Select(c => c.Id).Concat(new[] { paladinCard }).ToList()).Count > 0, "a Paladin card was accepted in Stelina's deck");
        var deck = AutoDeck(m, 707);
        m.ConfirmDeck(deck);
        var setup = m.PrepareMatch();
        Check(setup.PlayerHeroCardId == StelinaContent.Hero && setup.PlayerHeroPowerId == StelinaContent.Outlander
            && setup.PlayerDeck.Contains(StelinaContent.MoargOutcast) && setup.PlayerDeck.Count == 16, "setup");
        Check(!setup.PlayerDeck.Any(id => TuralyonContent.Treasures.Contains(id) || TuralyonContent.Powers.Contains(id)), "Turalyon card in Stelina's match");
        var g = GameFor(setup);
        Check(g.Player1.Hero.Card.Id == StelinaContent.Hero && g.Player1.HeroClass == CardClass.DEMONHUNTER && g.Player1.Hero.HeroPower.Card.Id == StelinaContent.Outlander
            && g.Player1.Hero.Health == 20, "engine hero " + g.Player1.Hero.Card.Id + " " + g.Player1.HeroClass + " " + g.Player1.Hero.Health);
        // save / load
        var again = Reopen(folder);
        var st = again.LoadCurrent();
        Check(st.HeroCardId == StelinaContent.Hero && st.HeroPowerId == StelinaContent.Outlander && st.SignatureTreasureId == StelinaContent.MoargOutcast && st.Deck.SequenceEqual(deck), "save/load");
        // a Turalyon run afterwards still gets only Turalyon's choices
        var t = Manager(Work("turalyon-after"));
        t.NewRun(SeedOffering(TuralyonContent.Hero, 708));
        t.ChooseHero(TuralyonContent.Hero);
        Check(t.Current.PowerOffer.All(TuralyonContent.Powers.Contains) && t.Current.HeroClasses.SequenceEqual(new[] { "PALADIN" }), "Turalyon offer after Stelina");
        t.ChoosePower(t.Current.PowerOffer[0]);
        Check(t.Current.TreasureOffer.Count == 6 && t.Current.TreasureOffer.All(TuralyonContent.Treasures.Contains), "Turalyon treasures " + string.Join(",", t.Current.TreasureOffer.ToArray()));
    }

    static void TreasureAvailability()
    {
        var all = registry.Entries.Where(e => (e.Kind == "Passive" || e.Kind == "Active" || e.Kind == "Signature")
            && !CustomTreasures.Pools.ContainsKey(e.Id)).ToList();   // 0.26: custom passives are checked by their own tests (CustomRegistry)
        Check(all.All(e => registry.IsPlayable(e.Id)), "scripted but not eligible: " + string.Join(",", all.Where(e => !registry.IsPlayable(e.Id)).Select(e => e.Id).ToArray()));
        // eligible means "can be offered": a new run owns no treasure until the player picks one
        var m = ReadyRun(Work("avail"), 709);
        Check(m.Current.PassiveTreasures.Count == 0 && m.Current.ActiveTreasures.Count == 0, "treasures granted at start");
        var s1 = m.PrepareMatch(); m.MarkMatchStarted(s1); m.RecordResult("WON");
        Check(m.CurrentOffer.Kind == "Passive" && m.CurrentOffer.Treasures.Count == 3 && m.Current.PassiveTreasures.Count == 0, "passive must be a choice of 3");
    }

    static void ImprovingCounts()
    {
        Check(DuelsRules.ImprovingTreasureCount(0) == 1 && DuelsRules.ImprovingTreasureCount(1) == 1 && DuelsRules.ImprovingTreasureCount(2) == 2
            && DuelsRules.ImprovingTreasureCount(4) == 3 && DuelsRules.ImprovingTreasureCount(13) == 8 && DuelsRules.ImprovingTreasureCount(20) == 8, "schedule (0.34: completed matches)");
        var deck = Enumerable.Repeat(filler, 18).Concat(new[] { TuralyonContent.FavoredRacer, StelinaContent.BladeOfQuickening }).ToList();
        var g = HeroGame(TuralyonContent.Hero, TuralyonContent.BringOnRecruits, CardClass.PALADIN, deck, deck);
        int set = registry.SetImprovingCounts(g, 9);
        Check(set == 4, "set " + set);
        Check(g.Player1.DeckZone.Concat(g.Player1.HandZone).Where(c => c.Card.Id == TuralyonContent.FavoredRacer).All(c => c[GameTag.TAG_SCRIPT_DATA_NUM_1] == 6), "9 completed matches = level 5: count not 6");
    }
}
