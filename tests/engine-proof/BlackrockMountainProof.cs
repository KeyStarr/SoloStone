using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// Engine proofs for Blackrock Mountain (April 2015, adventure 4): each Hero Power and the rules that are the bosses' alone.
internal static class BlackrockMountainProof
{
    private static int checks;
    private static readonly List<string> Failures = new();
    private const string Yeti = "CS2_182", Wisp = "CS2_231", Fireball = "CS2_029";

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) Failures.Add(message);
    }

    internal static void Run()
    {
        checks = 0;
        Failures.Clear();
        foreach (Action proof in new Action[] { Registered, Armor, Direbrew, Grimstone, Thaurissan, Garr, Geddon, Majordomo, Omokk, Drakkisath, Rend,
            Razorgore, Vaelastrasz, Chromaggus, Nefarius, Omnotron, Maloriak, Atramedes, Nefarian, Clones })
            try { proof(); }
            catch (Exception e) { Failures.Add(proof.Method.Name + " threw " + e); }
        foreach (string failure in Failures) Console.WriteLine("BlackrockMountainProof FAIL: " + failure);
        if (Failures.Count > 0) throw new Exception("BlackrockMountainProof: " + Failures.Count + " failures");
        Console.WriteLine("PASS BlackrockMountainProof (" + checks + " checks)");
    }

    // What the guides say each boss starts with, on Heroic; none on Normal, but for Nefarian in the Hidden Laboratory.
    private static void Armor()
    {
        foreach (var (boss, armor) in new[] { ("BRMA01_1", 15), ("BRMA02_1", 15), ("BRMA03_1", 15), ("BRMA04_1", 0), ("BRMA05_1", 50), ("BRMA06_1", 15),
            ("BRMA07_1", 15), ("BRMA08_1", 30), ("BRMA09_1", 15), ("BRMA10_1", 15), ("BRMA11_1", 15), ("BRMA12_1", 0), ("BRMA13_1", 0), ("BRMA14_1", 15),
            ("BRMA15_1", 15), ("BRMA16_1", 15) })
        {
            Check(Start(boss).Player2.Hero.Armor == 0, boss + ": no Armor");
            Check(Start(boss + "H").Player2.Hero.Armor == armor, boss + "H: " + armor + " Armor");
        }
    }

    // The boss is player 2; the player moves first.
    private static Game Start(string boss, string[] bossBoard = null, string[] playerBoard = null, string playerCard = Yeti, string bossCard = Yeti,
        string player = "HERO_08", string[] bossDeck = null)
    {
        Card h1 = Cards.FromId(player), h2 = Cards.FromId(boss);
        var game = new Game(new GameConfig
        {
            RandomSeed = 42,
            StartPlayer = 1,
            Player1HeroClass = h1.Class,
            Player1HeroCard = h1,
            Player2HeroClass = h2.Class == CardClass.INVALID ? CardClass.NEUTRAL : h2.Class,
            Player2HeroCard = h2,
            Player1Deck = Enumerable.Repeat(playerCard, 20).Select(Cards.FromId).ToList(),
            Player2Deck = (bossDeck ?? Enumerable.Repeat(bossCard, 20)).Select(Cards.FromId).ToList(),
            Player1StartingBoard = playerBoard,
            Player2StartingBoard = bossBoard,
            FillDecks = false,
            SkipMulligan = true,
            Shuffle = false,
            Logging = false,
        });
        game.StartGame();
        return game;
    }

    private static void Mana(Controller c) { c.BaseMana = 10; c.UsedMana = 0; }
    private static void End(Game g) => g.Process(EndTurnTask.Any(g.CurrentPlayer));
    private static bool Power(Game g, ICharacter target = null)
    {
        Mana(g.CurrentPlayer);
        return g.Process(HeroPowerTask.Any(g.CurrentPlayer, target));
    }
    private static Minion Put(Controller c, string id)
    {
        var m = (Minion)Entity.FromCard(c, Cards.FromId(id));
        Generic.SummonEntry(c.Game, m, c.BoardZone.Count, c.Hero);
        c.Game.DeathProcessingAndAuraUpdate();
        return m;
    }
    private static IPlayable Hold(Controller c, string id)
    {
        if (c.HandZone.IsFull) c.HandZone.Remove(c.HandZone[0]);
        var card = Entity.FromCard(c, Cards.FromId(id));
        Generic.AddHandPhase(c, card);
        c.Game.AuraUpdate();
        return card;
    }
    private static bool Play(Game g, string id, ICharacter target = null)
    {
        Controller c = g.CurrentPlayer;
        var card = Hold(c, id);
        Mana(c);
        return g.Process(PlayCardTask.Any(c, card, target));
    }
    private static void EmptyHand(Controller c) { while (c.HandZone.Count > 0) c.HandZone.Remove(c.HandZone[0]); }
    private static void Settle(Game g) => g.DeathProcessingAndAuraUpdate();
    private static void Kill(Minion m) { m.Destroy(); m.Game.DeathProcessingAndAuraUpdate(); }
    // Damage as a card would deal it, with the deaths that follow.
    private static void Hit(Game g, ICharacter target, int amount)
    {
        Controller c = g.CurrentPlayer;
        g.TaskQueue.StartEvent();
        new SabberStoneCore.Tasks.SimpleTasks.DamageTask(amount, SabberStoneCore.Tasks.SimpleTasks.EntityType.TARGET)
            .Process(g, c, c.Hero, target);
        g.ProcessTasks();
        g.TaskQueue.EndEvent();
        g.DeathProcessingAndAuraUpdate();
        g.ProcessTasks();
        g.DeathProcessingAndAuraUpdate();
    }
    private static int On(Controller c, string id) => c.BoardZone.Count(m => m.Card.Id == id);
    private static int Held(Controller c, string id) => c.HandZone.Count(x => x.Card.Id == id);
    private static string PowerId(Controller c) => c.Hero.HeroPower.Card.Id;

    private static void Registered()
    {
        var missing = Cards.All.Where(c => c.Id.StartsWith("BRMA") && !c.Id.Contains("_TB") && !c.Implemented).Select(c => c.Id).ToArray();
        Check(missing.Length == 0, "every boss card has rules: " + string.Join(" ", missing));
    }

    private static void Direbrew()
    {
        var g = Start("BRMA01_1");
        End(g);
        Check(Power(g) && g.Player1.BoardZone.Count == 1 && g.Player2.BoardZone.Count == 1, "Pile On! puts a minion from each deck into play");
        var h = Start("BRMA01_1H");
        End(h);
        int mine = h.Player2.DeckZone.Count, theirs = h.Player1.DeckZone.Count;
        Check(Power(h) && h.Player2.BoardZone.Count == 2 && h.Player1.BoardZone.Count == 1, "Heroic: two of the boss's and one of yours");
        Check(h.Player2.DeckZone.Count == mine - 2 && h.Player1.DeckZone.Count == theirs - 1, "they come from the decks");
        Check(Play(h, "BRMA01_4") && On(h.Player2, "BRMA01_4t") == 4 && h.Player2.BoardZone.Last().HasTaunt, "Get 'em! summons four Taunt Dwarves");
    }

    private static void Grimstone()
    {
        var g = Start("BRMA02_1");
        End(g);
        Check(Power(g) && On(g.Player2, "BRMA02_2t") == 1 && g.Player2.BoardZone[0].HasTaunt, "Jeering Crowd summons a Taunt Spectator");
        Check(g.Player2.Hero.HeroPower.Cost == 1, "it costs 1");
        var h = Start("BRMA02_1H");
        End(h);
        Check(h.Player2.Hero.HeroPower.Cost == 0 && Power(h) && On(h.Player2, "BRMA02_2t") == 1, "Heroic: free");
    }

    private static void Thaurissan()
    {
        foreach ((string boss, string moira) in new[] { ("BRMA03_1", "BRMA03_3"), ("BRMA03_1H", "BRMA03_3H") })
        {
            var g = Start(boss, bossBoard: new[] { moira });
            Minion yeti = Put(g.Player1, Yeti);
            End(g);
            Minion lady = g.Player2.BoardZone[0];
            Check(!Power(g, g.Player1.Hero), "Moira stops Power of the Firelord");
            End(g); End(g);
            Check(!lady.ValidAttackTargets.Contains(yeti) && lady.ValidAttackTargets.Contains(g.Player1.Hero), "Moira only attacks the hero");
            Check(g.CurrentPlayer == lady.Controller && lady.Controller.Options().OfType<MinionAttackTask>().Where(t => t.Source == lady)
                .Select(t => (object)t.Target).SequenceEqual(new object[] { g.Player1.Hero }), "and the boss is offered no other attack");
            Minion wall = Put(g.Player1, "CS2_179");
            Check(lady.ValidAttackTargets.Single() == wall, "unless a Taunt minion is there");
            Kill(wall); Kill(lady);
            Check(Power(g, g.Player1.Hero) && g.State == State.COMPLETE && g.Player1.PlayState == PlayState.LOST, "without her the Firelord's power ends it");
        }
        var f = Start("BRMA03_1");
        int hand = f.Player1.HandZone.Count;
        Check(Play(f, "BRMA_01") && f.Player1.HandZone.Count == hand + 2 && f.Player1.Hero.Armor == 4, "Flameheart draws 2 and gives 4 Armor");
    }

    private static void Garr()
    {
        var g = Start("BRMA04_1", bossBoard: Enumerable.Repeat("BRMA04_3", 7).ToArray());
        Check(g.Player2.BoardZone.Count == 7, "Garr starts with seven Firesworn");
        End(g);
        for (int i = 0; i < 4; i++) { Check(Power(g), "Magma Pulse"); End(g); End(g); }
        Check(Power(g) && g.Player2.BoardZone.Count == 0 && g.State == State.COMPLETE && g.Player1.PlayState == PlayState.LOST,
            "all seven dying together: 7 damage each");
        var h = Start("BRMA04_1H", bossBoard: new[] { "BRMA04_3H", "BRMA04_3H" });
        Check(h.Player2.Hero.Health == 45, "heroic Garr has 45 Health");
        End(h);
        foreach (Minion m in h.Player2.BoardZone) m.Damage = 4;
        int health = h.Player1.Hero.Health;
        Check(Power(h) && h.Player1.Hero.Health == health - 12, "heroic Firesworn deal 3 for each that died (" + (health - h.Player1.Hero.Health) + ")");
        Check(Play(h, "BRMA04_4H") && On(h.Player2, "BRMA04_3H") == 3 && h.Player2.OverloadOwed == 2, "heroic Rock Out");
    }

    private static void Geddon()
    {
        foreach ((string boss, int damage, string bomb) in new[] { ("BRMA05_1", 5, "BRMA05_3"), ("BRMA05_1H", 10, "BRMA05_3H") })
        {
            var g = Start(boss);
            g.Player1.BaseMana = 5;
            End(g);
            int health = g.Player1.Hero.Health;
            Check(Power(g) && g.Player1.Hero.Health == health - damage, "Ignite Mana hurts for " + damage + " when Mana is left (" + (health - g.Player1.Hero.Health) + ")");
            End(g);
            g.Player1.UsedMana = g.Player1.BaseMana;
            End(g);
            health = g.Player1.Hero.Health;
            Power(g);
            Check(g.Player1.Hero.Health == health, "Ignite Mana waits when all Mana was spent");
            End(g);
            Minion yeti = Put(g.Player1, Yeti);
            End(g);
            Check(Play(g, bomb, yeti), "Living Bomb is put on a minion");
            health = g.Player1.Hero.Health;
            int bossHealth = g.Player2.Hero.Health;
            End(g);
            Check(g.Player1.Hero.Health == health, "nothing happens on the victim's turn");
            End(g);
            Check(g.Player1.Hero.Health == health - damage && g.Player2.Hero.Health == bossHealth && g.Player1.BoardZone.Count == 0, "on Geddon's turn the bomb deals " + damage + " to its side (" + (health - g.Player1.Hero.Health) + ")");
        }
    }

    private static void Majordomo()
    {
        foreach ((string boss, string acolyte, int attack, string ragnaros, int health, string power, int blasts) in new[] {
            ("BRMA06_1", "BRMA06_4", 1, "BRMA06_3", 8, "BRM_027p", 1), ("BRMA06_1H", "BRMA06_4H", 3, "BRMA06_3H", 30, "BRM_027pH", 2) })
        {
            var g = Start(boss);
            End(g);
            Check(Power(g) && On(g.Player2, acolyte) == 1 && g.Player2.BoardZone[0].AttackDamage == attack, "The Majordomo summons an Acolyte");
            End(g);
            Hit(g, g.Player2.Hero, 50);
            Check(g.State != State.COMPLETE && g.Player2.Hero.Card.Id == ragnaros && g.Player2.Hero.Health == health && g.Player2.Hero.Armor == health, "Ragnaros takes Majordomo's place (" + g.Player2.Hero.Card.Id + " " + g.Player2.Hero.Health + ")");
            Check(PowerId(g.Player2) == power && g.Player2.BoardZone.Count == 1 && g.CurrentPlayer == g.Player1, "with DIE, INSECT!; the board stays");
            End(g);
            int before = g.Player1.Hero.Health;
            Check(Power(g) && g.Player1.Hero.Health == before - 8 * blasts, "DIE, INSECT! deals 8, " + blasts + " time(s)");
            End(g);
            Hit(g, g.Player2.Hero, 2 * health);
            Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON, "killing Ragnaros wins");
        }
    }

    private static void Omokk()
    {
        var g = Start("BRMA07_1");
        Minion hurt = Put(g.Player1, Yeti), whole = Put(g.Player1, Yeti);
        End(g);
        hurt.Damage = 1;
        Check(Power(g) && On(g.Player1, Yeti) == 1 && g.Player1.BoardZone[0] == whole, "ME SMASH destroys a damaged minion");
        var h = Start("BRMA07_1H");
        Put(h.Player1, Yeti);
        End(h);
        Check(h.Player2.Hero.HeroPower.Cost == 0 && Power(h) && h.Player1.BoardZone.Count == 0, "Heroic: any minion, free");
        int health = h.Player1.Hero.Health;
        Check(Play(h, "BRMA07_3") && h.Player1.Hero.Health == health - 5 && h.Player2.Hero.Armor == 15 + 5, "TIME FOR SMASH");
    }

    private static void Drakkisath()
    {
        foreach ((string boss, int own) in new[] { ("BRMA08_1", 1), ("BRMA08_1H", 2) })
        {
            var g = Start(boss);
            Check(g.Player1.BaseMana == 1, "the player has 1 Mana");
            Check(g.Player1.HandZone.All(c => c.Cost == 1), "the player's cards cost (1)");
            End(g);
            Check(g.Player2.HandZone.Where(c => c.Card.Id != "GAME_005").All(c => c.Cost == 1), "the boss's cards cost (1)");
            // The Sprint lies in the middle of his deck, unshuffled.
            var first = Start(boss, bossDeck: Enumerable.Repeat(Yeti, 10).Append("CS2_077").Concat(Enumerable.Repeat(Yeti, 10)).ToArray());
            Check(!first.Player2.HandZone.Any(c => c.Card.Id == "CS2_077"), "no Sprint in his opening hand");
            End(first);
            Check(first.Player2.HandZone.Any(c => c.Card.Id == "CS2_077") == (own == 2), "only the Heroic Drakkisath draws Sprint first");
            End(g); End(g); End(g); End(g);
            Check(g.Player1.BaseMana == 1 && g.Player2.BaseMana == own, "the Mana caps hold (" + g.Player1.BaseMana + "/" + g.Player2.BaseMana + ")");
            End(g);
            Put(g.Player2, "EX1_557");
            Check(Hold(g.Player1, "EX1_620").Cost == 1, "even a Molten Giant costs (1)");
            Check(g.Player1.Hero.Card.Id == "HERO_08" && g.Player2.Hero.Health == 50, "Drakkisath has 50 Health");
        }
        var h = Start("BRMA08_1");
        Minion yeti = Put(h.Player1, Yeti);
        End(h);
        Check(h.Process(PlayCardTask.Any(h.Player2, Hold(h.Player2, "BRMA08_3"), yeti)) && h.Player1.BoardZone.Count == 0 && h.Player2.Hero.Armor == 10,
            "Drakkisath's Command destroys a minion and gives 10 Armor");
    }

    private static void Rend()
    {
        foreach ((string boss, string h, string[] minions, int whelp) in new[] {
            ("BRMA09_1", "", new[] { "BRMA09_2t", "BRMA09_3t", "BRMA09_4t", "BRMA09_5t" }, 1),
            ("BRMA09_1H", "H", new[] { "BRMA09_2Ht", "BRMA09_3Ht", "BRMA09_4Ht", "BRMA09_5Ht" }, 2) })
        {
            var g = Start(boss);
            End(g);
            Check(PowerId(g.Player2) == "BRMA09_2" + h, "Rend starts with Open the Gates");
            Check(Power(g) && On(g.Player2, minions[0]) == 3 && g.Player2.BoardZone[0].AttackDamage == whelp, "three Whelps");
            Check(PowerId(g.Player2) == "BRMA09_3" + h, "then Old Horde");
            End(g); End(g);
            Check(Power(g) && On(g.Player2, minions[1]) == 2 && g.Player2.BoardZone.Last().HasTaunt && PowerId(g.Player2) == "BRMA09_4" + h, "two Orcs, then Blackwing");
            End(g); End(g);
            Check(Power(g) && On(g.Player2, minions[2]) == 1 && PowerId(g.Player2) == "BRMA09_5" + h, "a Dragonkin, then Dismount");
            End(g); End(g);
            Check(Power(g) && On(g.Player2, minions[3]) == 1 && PowerId(g.Player2) == "BRMA09_2" + h, "Gyth, then round again");
        }
        var f = Start("BRMA09_1");
        Minion yeti = Put(f.Player2, Yeti), legend = Put(f.Player2, "EX1_016");
        Check(!Play(f, "BRMA09_6", yeti) && Play(f, "BRMA09_6", legend) && f.Player2.BoardZone.Single() == yeti, "The True Warchief destroys only a Legendary minion");
    }

    private static void Razorgore()
    {
        foreach ((string boss, string egg, string drake, int hatch, int attack, int cost) in new[] {
            ("BRMA10_1", "BRMA10_4", "BRMA10_5", 4, 7, 1), ("BRMA10_1H", "BRMA10_4H", "BRMA10_5H", 5, 7, 0) })
        {
            var g = Start(boss, bossBoard: new[] { egg });
            End(g);
            Minion first = g.Player2.BoardZone[0];
            int health = first.Health;
            Check(g.Player2.Hero.HeroPower.Cost == cost && Power(g) && g.Player2.BoardZone.Count == 2 && first.Health == health + 1
                && g.Player2.BoardZone[1].Health == health, "The Rookery grows the egg, then lays one");
            for (int i = health + 1; i < hatch; i++) { End(g); End(g); Power(g); }
            Check(On(g.Player2, drake) >= 1 && g.Player2.BoardZone.First(m => m.Card.Id == drake).AttackDamage == attack, "an egg at " + hatch + " Health hatches");
        }
        var h = Start("BRMA10_1", bossBoard: new[] { "BRMA10_4" });
        End(h);
        Check(Play(h, "CS2_236", h.Player2.BoardZone[0]) && On(h.Player2, "BRMA10_4") == 1, "a buff to 2 Health is not enough");
        Check(Play(h, "CS2_236", h.Player2.BoardZone[0]) && On(h.Player2, "BRMA10_5") == 1, "a card's buff hatches it too");
        var w = Start("BRMA10_1", bossBoard: new[] { "BRMA10_4" });
        End(w);
        Check(Play(w, "BRMA10_6") && w.Player2.Hero.Weapon.AttackDamage == 1, "Razorgore's Claws is a 1-Attack weapon");
        Kill(w.Player2.BoardZone[0]);
        Check(w.Player2.Hero.Weapon.AttackDamage == 2, "it grows when an egg dies");
    }

    private static void Vaelastrasz()
    {
        var g = Start("BRMA11_1");
        End(g);
        int a = g.Player1.HandZone.Count, b = g.Player2.HandZone.Count;
        Check(Power(g) && g.Player1.HandZone.Count == a + 2 && g.Player2.HandZone.Count == b + 2, "Essence of the Red: each draws 2");
        var h = Start("BRMA11_1H");
        End(h);
        EmptyHand(h.Player1); EmptyHand(h.Player2);
        h.Player2.BaseMana = 3; h.Player2.UsedMana = 0;
        Check(h.Process(HeroPowerTask.Any(h.Player2)) && h.Player1.HandZone.Count == 3 && h.Player2.HandZone.Count == 3 && h.Player2.BaseMana == 4,
            "Heroic: each draws 3 and the boss gains a Mana Crystal");
        int health = h.Player1.Hero.Health;
        Check(Play(h, "BRMA11_3") && h.Player1.Hero.Health == health - 2, "Burning Adrenaline");
    }

    private static void Chromaggus()
    {
        foreach ((string boss, string s, int less, int red, int green) in new[] { ("BRMA12_1", "", 1, 1, 2), ("BRMA12_1H", "H", 3, 3, 6) })
        {
            var g = Start(boss, bossCard: "BRMA12_8t");
            End(g);
            EmptyHand(g.Player1);
            int hand = g.Player1.HandZone.Count;
            End(g);
            Check(g.Player1.HandZone.Count(c => c.Card.Id.StartsWith("BRMA12_")) == 1, "Brood Affliction: a card for the opponent at the end of his turn");
            End(g);
            EmptyHand(g.Player1); EmptyHand(g.Player2);
            IPlayable spell = Hold(g.Player2, "EX1_279"), minion = Hold(g.Player2, Yeti);
            int spellCost = spell.Cost, minionCost = minion.Cost;
            Hold(g.Player1, "BRMA12_5" + s);
            Check(spell.Cost == spellCost - less && minion.Cost == minionCost, "Blue makes his spells cheaper (" + spell.Cost + ")");
            Hold(g.Player1, "BRMA12_5" + s);
            Check(spell.Cost == spellCost - 2 * less, "two Blues add up (" + spell.Cost + ")");
            IPlayable bronze = Hold(g.Player1, "BRMA12_7" + s);
            Check(minion.Cost == minionCost - less, "Bronze makes his minions cheaper (" + minion.Cost + ")");
            g.Player1.HandZone.Remove(bronze); Settle(g);
            Check(minion.Cost == minionCost, "and stops when it leaves the hand");
            EmptyHand(g.Player1);
            Hold(g.Player1, "BRMA12_3" + s); Hold(g.Player1, "BRMA12_4" + s);
            g.Player2.Hero.Damage = 10;
            int health = g.Player1.Hero.Health;
            End(g);
            Check(g.Player1.Hero.Health == health - red && g.Player2.Hero.Damage == 10 - green,
                "Red hurts and Green heals at the start of the holder's turn (" + (health - g.Player1.Hero.Health) + "," + g.Player2.Hero.Damage + ")");
            EmptyHand(g.Player1); EmptyHand(g.Player2);
            IPlayable black = Hold(g.Player1, "BRMA12_6" + s);
            End(g);
            Check(g.Player2.HandZone.Count(c => c.Card.Id == "BRMA12_8t") == 2, "Black gives him a second copy of what he draws (" + g.Player2.HandZone.Count + ")");
            End(g);
            Mana(g.Player1);
            Check(g.Process(PlayCardTask.Any(g.Player1, black)) && g.Player1.HandZone.All(c => c != black), "an Affliction can be played away");
        }
        Check(Start("BRMA12_1H").Player2.Hero.Health == 60, "heroic Chromaggus has 60 Health");
        var m = Start("BRMA12_1");
        Minion yeti = Put(m.Player2, Yeti);
        Check(Play(m, "BRMA12_8", yeti) && On(m.Player2, "BRMA12_8t") == 1, "Chromatic Mutation");
        End(m);
        EmptyHand(m.Player1);
        Check(Play(m, Fireball, m.Player1.Hero) && m.Player2.BoardZone[0].AttackDamage == 2, "a Dragonkin only grows from the opponent's spells");
    }

    private static void Nefarius()
    {
        foreach ((string boss, string power, string nefarian, bool once) in new[] {
            ("BRMA13_1", "BRMA13_2", "BRMA13_3", false), ("BRMA13_1H", "BRMA13_2H", "BRMA13_3H", true) })
        {
            var g = Start(boss);
            End(g);
            Check(PowerId(g.Player2) == power, "True Form first");
            int hand = g.Player2.HandZone.Count;
            g.Player2.BaseMana = 1; g.Player2.UsedMana = 0;
            Check(g.Process(HeroPowerTask.Any(g.Player2)), "True Form is used");
            Check(g.Player2.Hero.Card.Id == nefarian && g.Player2.Hero.Armor == (once ? 50 : 30) && g.Player2.Hero.Health == 30, "Nefarian appears with Armor");
            Check(g.Player2.BaseMana == 10 && g.Player2.RemainingMana == 10 && g.Player2.HandZone.Count == hand + 2, "10 Mana and 2 cards");
            Check(PowerId(g.Player2) == (once ? "BRMA13_4H" : "BRMA13_4"), "and Wild Magic (" + PowerId(g.Player2) + ")");
            int cards = g.Player2.HandZone.Count;
            if (cards < 10) Check(g.Process(HeroPowerTask.Any(g.Player2)) && g.Player2.HandZone.Count == cards + 1
                && g.Player2.HandZone.Last().Card.Class == CardClass.MAGE, "Wild Magic: a spell of the opponent's class");
            Func<Card, bool> gift = c => c.Id == "BRMA13_5" || c.Id == "BRMA13_6" || c.Id == "BRMA13_7" || c.Id == "BRMA13_8";
            EmptyHand(g.Player1);
            End(g);
            Check(!g.Player1.HandZone.Any(c => gift(c.Card)), "no gift on the second turn");
            EmptyHand(g.Player1);
            End(g); End(g);
            Check(g.Player1.HandZone.Count(c => gift(c.Card)) == 1, "a gift on the third turn");
            EmptyHand(g.Player1);
            End(g); End(g);
            Check(g.Player1.HandZone.Count(c => gift(c.Card)) == (once ? 0 : 1), once ? "Heroic: only once" : "and on each turn after");
        }
        var f = Start("BRMA13_1");
        Minion yeti = Put(f.Player2, Yeti);
        Check(Play(f, "BRMA13_5", yeti) && yeti.Zone.Type == Zone.GRAVEYARD, "Son of the Flame deals 6");
        int health = f.Player2.Hero.Health;
        Check(Play(f, "BRMA13_8") && f.Player2.Hero.Health == health - 8, "DIE, INSECT! deals 8");
    }

    private static void Omnotron()
    {
        foreach ((string boss, string h, string s, int[] costs) in new[] {
            ("BRMA14_1", "", "", new[] { 2, 4, 6, 8, 4 }), ("BRMA14_1H", "H", "H", new[] { 0, 2, 4, 6, 2 }) })
        {
            var g = Start(boss);
            End(g);
            string[] powers = { "BRMA14_2" + h, "BRMA14_4" + h, "BRMA14_6" + h, "BRMA14_8" + h, "BRMA14_10" + h };
            string[] trons = { "BRMA14_3", "BRMA14_5" + s, "BRMA14_7" + s, "BRMA14_9" + s };
            for (int i = 0; i < 4; i++)
            {
                Check(PowerId(g.Player2) == powers[i] && g.Player2.Hero.HeroPower.Cost == costs[i], "Tron power " + powers[i] + " (" + PowerId(g.Player2) + ")");
                Check(Power(g) && On(g.Player2, trons[i]) == 1, "activates " + trons[i]);
                foreach (Minion m in g.Player2.BoardZone.ToArray()) Kill(m);
                End(g); End(g);
            }
            Check(PowerId(g.Player2) == powers[4] && g.Player2.Hero.HeroPower.Cost == costs[4] && Power(g) && g.Player2.BoardZone.Count == 1
                && trons.Contains(g.Player2.BoardZone[0].Card.Id), "then Activate! brings a random one");
        }
        var t = Start("BRMA14_1H");
        Minion yeti = Put(t.Player1, Yeti);
        End(t);
        Put(t.Player2, "BRMA14_5H");
        End(t);
        Check(yeti.Damage == 0, "Toxitron waits for its owner's turn");
        End(t);
        Check(yeti.Damage == 1 && t.Player2.BoardZone[0].Damage == 0, "Toxitron hurts all other minions");
        var e = Start("BRMA14_1H");
        Put(e.Player2, "BRMA14_7H");
        Check(Hold(e.Player1, Fireball).Cost == 1, "Electron makes spells cost (3) less");
        var m2 = Start("BRMA14_1H");
        Put(m2.Player2, "BRMA14_9H");
        int health = m2.Player1.Hero.Health;
        Check(Play(m2, Wisp) && m2.Player1.Hero.Health == health - 2, "Magmatron punishes a played card");
        var r = Start("BRMA14_1");
        r.Player1.BaseMana = 5; r.Player1.UsedMana = 5;
        Check(r.Process(PlayCardTask.Any(r.Player1, Hold(r.Player1, "BRMA14_11"))) && r.Player1.RemainingMana == 5, "Recharge fills the Mana");
    }

    private static void Maloriak()
    {
        var g = Start("BRMA15_1");
        Check(Play(g, Yeti) && g.Player1.BoardZone[0].AttackDamage == 5 && g.Player1.BoardZone[0].Health == 4, "The Alchemist swaps a played minion");
        End(g);
        Check(Play(g, "BRMA15_3") && On(g.Player2, "BRMA15_4") == 3 && g.Player2.BoardZone[0].CanAttack, "three Aberrations with Charge");
        Check(g.Player2.Hero.HeroPower.IsPassiveHeroPower, "a passive Hero Power");
        var h = Start("BRMA15_1H");
        Check(Play(h, Yeti) && h.Player1.BoardZone[0].AttackDamage == 5 && h.Player1.BoardZone[0].Health == 4, "Heroic: yours are swapped");
        End(h);
        Check(Play(h, Yeti), "the boss plays a Yeti");
        Minion his = h.Player2.BoardZone[0];
        Check(his.AttackDamage == 7 && his.Health == 6, "Heroic: his are swapped and +2/+2 (" + his.AttackDamage + "/" + his.Health + ")");
    }

    private static void Atramedes()
    {
        foreach ((string boss, int cost) in new[] { ("BRMA16_1", 1), ("BRMA16_1H", 0) })
        {
            var g = Start(boss);
            End(g);
            Check(g.Player2.Hero.HeroPower.Cost == cost && Power(g) && g.Player2.Hero.Weapon?.Card.Id == "BRMA16_5", "Echolocate equips Dragonteeth");
            Minion yeti = Put(g.Player1, Yeti);
            Check(Play(g, "BRMA16_3", yeti) && yeti.Damage == 3 && g.Player2.Hero.Weapon.AttackDamage == 3, "Sonic Breath");
            End(g);
            Check(Play(g, Wisp) && g.Player2.Hero.Weapon.AttackDamage == 4, "Dragonteeth grows with each card of yours");
            Check(Play(g, "BRMA16_4") && g.Player2.Hero.Weapon == null, "the Reverberating Gong breaks it");
        }
    }

    private static void Nefarian()
    {
        foreach ((string boss, string bones, string bone, int attack, string onyxia, int onyxiaHealth, string strikes) in new[] {
            ("BRMA17_2", "BRMA17_5", "BRMA17_6", 2, "BRMA17_3", 15, "BRMA17_8"), ("BRMA17_2H", "BRMA17_5H", "BRMA17_6H", 4, "BRMA17_3H", 30, "BRMA17_8H") })
        {
            var g = Start(boss);
            int armor = boss.EndsWith("H") ? 30 : 10;
            Check(g.Player2.Hero.Armor == armor && g.Player2.Hero.Health == 30, "Nefarian starts with Armor");
            End(g);
            Check(Power(g) && On(g.Player2, bone) == 2 && g.Player2.BoardZone[0].AttackDamage == attack, "Bone Minions");
            End(g);
            Hit(g, g.Player2.Hero, armor - 1);
            Check(g.Player2.Hero.Card.Id == boss, "Armor left: still Nefarian");
            Hit(g, g.Player2.Hero, 6);
            Check(g.Player2.Hero.Card.Id == onyxia && g.Player2.Hero.Health == onyxiaHealth && g.Player2.Hero.Armor == 0, "Armor gone: Onyxia (" + g.Player2.Hero.Card.Id + " " + g.Player2.Hero.Health + ")");
            Check(PowerId(g.Player2) == strikes && g.Player2.Hero.Weapon?.Card.Id == "BRMA17_9" && g.Player2.BoardZone.Count == 2, "with Nefarian Strikes! and the Onyxiclaw");
            var dealt = new List<int>();
            for (int turn = 0; turn < 9; turn++)
            {
                End(g);
                g.Player1.Hero.Damage = 0;
                Check(Power(g), "Nefarian Strikes! can be used");
                dealt.Add(g.Player1.Hero.Damage);
                if (g.State == State.COMPLETE) break;
                End(g);
            }
            Check(dealt.SequenceEqual(new[] { 1, 2, 1, 3, 1, 4, 0, 20, 20 }), "the fire from above: " + string.Join(",", dealt));
            End(g);
            Put(g.Player1, "CS2_182");
            Minion deathrattle = Put(g.Player1, "FP1_007"), his = Put(g.Player2, "CS2_182");
            Hit(g, g.Player2.Hero, 50);
            Check(g.Player1.BoardZone.Count == 1 && g.Player1.BoardZone[0].Card.Id == "FP1_007t" && g.Player2.BoardZone.Contains(his),
                "his return destroys the player's minions, and Deathrattles follow (" + string.Join(",", g.Player1.BoardZone.Select(m => m.Card.Id)) + ")");
            Check(g.State != State.COMPLETE && g.Player2.Hero.Card.Id == boss && g.Player2.Hero.Health == 25 && g.Player2.Hero.Armor == 0,
                "Onyxia dies and Nefarian returns with his 25 Health (" + g.Player2.Hero.Health + ")");
            Check(PowerId(g.Player2) == bones && g.Player2.Hero.Weapon == null, "with Bone Minions and no claw");
            Hit(g, g.Player2.Hero, 10);
            Check(g.Player2.Hero.Card.Id == boss, "no second Onyxia");
            Hit(g, g.Player2.Hero, 20);
            Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON, "then his death wins");
            var quick = Start(boss);
            Hit(quick, quick.Player2.Hero, 60);
            Check(quick.State == State.COMPLETE && quick.Player1.PlayState == PlayState.WON, "one blow through Armor and Health wins outright");
        }
        var l = Start("BRMA17_2");
        Minion a = Put(l.Player1, Yeti), b = Put(l.Player2, Yeti);
        Check(Play(l, "BRMA17_4") && a.Damage == 2 && b.Damage == 2, "LAVA!");
    }

    private static void Clones()
    {
        var g = Start("BRMA06_1H");
        var copy = g.CloneExact();
        Hit(copy, copy.Player2.Hero, 50);
        Check(copy.Player2.Hero.Card.Id == "BRMA06_3H" && g.Player2.Hero.Card.Id == "BRMA06_1H", "a clone changes boss on its own");
        var n = Start("BRMA17_2");
        var nc = n.CloneExact();
        Hit(nc, nc.Player2.Hero, 15);
        Check(nc.Player2.Hero.Card.Id == "BRMA17_3" && n.Player2.Hero.Card.Id == "BRMA17_2", "Nefarian's stages survive cloning");
        var oc = nc.CloneExact();
        Hit(oc, oc.Player2.Hero, 20);
        Check(oc.Player2.Hero.Card.Id == "BRMA17_2" && oc.Player2.Hero.Health == 25, "and a cloned Onyxia still remembers him");
        var c = Start("BRMA12_1");
        End(c);
        var cc = c.CloneExact();
        EmptyHand(cc.Player1);
        IPlayable spell = Hold(cc.Player2, "EX1_279");
        int cost = spell.Cost;
        Hold(cc.Player1, "BRMA12_5");
        Check(spell.Cost == cost - 1, "Chromaggus's discounts survive cloning");
    }
}
