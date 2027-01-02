using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

// Engine proofs for Curse of Naxxramas (July 2014, adventure 3): each Hero Power and the rules that are the bosses' alone.
internal static class NaxxramasProof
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
        foreach (Action proof in new Action[] { Registered, Anub, Faerlina, Maexxna, Noth, Heigan, Loatheb, Razuvious, Gothik,
            Horsemen, Patchwerk, Grobbulus, Gluth, Thaddius, Sapphiron, KelThuzad, Bigglesworth, Neutrals, Clones })
            try { proof(); }
            catch (Exception e) { Failures.Add(proof.Method.Name + " threw " + e); }
        foreach (string failure in Failures) Console.WriteLine("NaxxramasProof FAIL: " + failure);
        if (Failures.Count > 0) throw new Exception("NaxxramasProof: " + Failures.Count + " failures");
        Console.WriteLine("PASS NaxxramasProof (" + checks + " checks)");
    }

    // The boss is player 2; the player (a Rogue unless said) moves first.
    private static Game Start(string boss, string player = "HERO_08", string[] playerBoard = null, string[] bossBoard = null,
        string playerCard = Yeti, string bossCard = Yeti, string weapon = null, string[] bossDeck = null, string[] bossHand = null, int first = 1)
    {
        Card h1 = Cards.FromId(player), h2 = Cards.FromId(boss);
        var game = new Game(new GameConfig
        {
            RandomSeed = 42,
            StartPlayer = first,
            ForceFirstPlayer = true,
            Player1HeroClass = h1.Class == CardClass.INVALID ? CardClass.NEUTRAL : h1.Class,
            Player1HeroCard = h1,
            Player2HeroClass = h2.Class == CardClass.INVALID ? CardClass.NEUTRAL : h2.Class,
            Player2HeroCard = h2,
            Player1Deck = Enumerable.Repeat(playerCard, 20).Select(Cards.FromId).ToList(),
            Player2Deck = (bossDeck ?? Enumerable.Repeat(bossCard, 20).ToArray()).Select(Cards.FromId).ToList(),
            Player1StartingBoard = playerBoard,
            Player2StartingBoard = bossBoard,
            Player2StartingWeapon = weapon,
            Player2StartingHand = bossHand,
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
    private static bool Play(Game g, string id, ICharacter target = null)
    {
        Controller c = g.CurrentPlayer;
        Mana(c);
        while (c.HandZone.Count > 8) c.HandZone.Remove(c.HandZone[0]);
        var card = Entity.FromCard(c, Cards.FromId(id));
        Generic.AddHandPhase(c, card);
        g.AuraUpdate();
        return g.Process(PlayCardTask.Any(c, card, target));
    }
    private static void Kill(Game g, Minion m) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }
    private static int On(Controller c, string id) => c.BoardZone.Count(m => m.Card.Id == id);

    private static void Registered()
    {
        var missing = Cards.All.Where(c => c.Id.StartsWith("NAX") && !c.Id.EndsWith("_TB") && !c.Implemented).Select(c => c.Id).ToArray();
        Check(missing.Length == 0, "every Naxxramas card has rules; missing: " + string.Join(" ", missing));
    }

    private static void Anub()
    {
        foreach ((string hero, string nerubian, int attack) in new[] { ("NAX1_01", "NAX1_03", 3), ("NAX1h_01", "NAX1h_03", 4) })
        {
            var g = Start(hero);
            Minion mine = Put(g.Player1, Yeti);
            End(g);
            Check(Power(g) && On(g.Player2, nerubian) == 1 && g.Player2.BoardZone[0].AttackDamage == attack, "Skitter summons " + nerubian);
            g.Player2.Hero.Damage = 10;
            Check(Play(g, "NAX1_05") && mine.Damage == 3 && g.Player2.Hero.Damage == 7, "Locust Swarm deals 3 and restores 3");
        }
    }

    private static void Faerlina()
    {
        foreach ((string hero, string worshipper, int bonus, int cost) in new[] { ("NAX2_01", "NAX2_05", 1, 2), ("NAX2_01H", "NAX2_05H", 3, 1) })
        {
            var g = Start(hero);
            End(g);
            int cards = g.Player1.HandZone.Count, health = g.Player1.Hero.Health;
            Check(g.Player2.Hero.HeroPower.Cost == cost && Power(g) && g.Player1.Hero.Health == health - cards,
                "Rain of Fire fires one missile for each card in hand (" + cards + ", " + (health - g.Player1.Hero.Health) + ")");
            Minion w = Put(g.Player2, worshipper);
            Check(g.Player2.Hero.AttackDamage == bonus, worshipper + ": +" + bonus + " Attack on her turn (" + g.Player2.Hero.AttackDamage + ")");
            End(g);
            Check(g.Player2.Hero.AttackDamage == 0, "not on the player's turn");
            End(g);
            Check(g.Player2.Hero.AttackDamage == bonus, "back on her turn");
            Kill(g, w);
            Check(g.Player2.Hero.AttackDamage == 0, "gone with the Worshipper");
        }
    }

    private static void Maexxna()
    {
        foreach ((string hero, int returned) in new[] { ("NAX3_01", 1), ("NAX3_01H", 2) })
        {
            var g = Start(hero);
            End(g);
            Check(Power(g), "Web Wrap can be used with nothing to wrap");
            End(g);
            Put(g.Player1, Yeti); Put(g.Player1, Yeti); Put(g.Player1, Yeti);
            while (g.Player1.HandZone.Count > 3) g.Player1.HandZone.Remove(g.Player1.HandZone[0]);
            int hand = g.Player1.HandZone.Count;
            End(g);
            int before = g.Player1.HandZone.Count;
            Check(Power(g) && g.Player1.BoardZone.Count == 3 - returned && g.Player1.HandZone.Count == before + returned,
                "Web Wrap returns " + returned + " minion(s)");
            Check(Play(g, "NAX3_03", g.Player1.BoardZone[0]) && g.Player1.BoardZone.Count == 2 - returned, "Necrotic Poison destroys a minion");
        }
    }

    private static void Noth()
    {
        foreach ((string hero, string skeleton, int size) in new[] { ("NAX4_01", "NAX4_03", 1), ("NAX4_01H", "NAX4_03H", 5) })
        {
            var g = Start(hero);
            Minion mine = Put(g.Player1, Yeti), theirs = Put(g.Player2, Yeti);
            Kill(g, theirs);
            Check(g.Player2.BoardZone.Count == 0, "Raise Dead ignores Noth's own dead");
            Kill(g, mine);
            Check(On(g.Player2, skeleton) == 1 && g.Player2.BoardZone[0].Health == size, "an enemy death raises a " + size + "/" + size);
            End(g);
            Put(g.Player2, Yeti); Put(g.Player1, Yeti); Put(g.Player1, Wisp);
            Check(Play(g, "NAX4_05") && g.Player1.BoardZone.Count == 0 && On(g.Player2, Yeti) == 0 && On(g.Player2, skeleton) == 3,
                "Plague destroys all but Skeletons, and Noth raises the player's dead (" + On(g.Player2, skeleton) + ")");
        }
    }

    private static void Heigan()
    {
        foreach ((string hero, int damage, int cost) in new[] { ("NAX5_01", 2, 1), ("NAX5_01H", 3, 0) })
        {
            var g = Start(hero);
            End(g);
            Check(!Power(g), "Eruption needs an enemy minion");
            Minion left = Put(g.Player1, Yeti), right = Put(g.Player1, Yeti);
            Check(g.Player2.Hero.HeroPower.Cost == cost && Power(g) && left.Damage == damage && right.Damage == 0, "Eruption hits the left-most for " + damage);
            int mine = g.Player1.HandZone.Count, theirs = g.Player2.HandZone.Count;
            Mana(g.Player1); g.Player1.BaseMana = 3; g.Player2.BaseMana = 3;
            int myBase = g.Player1.BaseMana;
            var card = Entity.FromCard(g.Player2, Cards.FromId("NAX5_03"));
            Generic.AddHandPhase(g.Player2, card);
            Check(g.Process(PlayCardTask.Any(g.Player2, card)) && g.Player1.HandZone.Count == mine + 2 && g.Player2.HandZone.Count == theirs + 2
                && g.Player1.BaseMana == myBase + 1 && g.Player2.BaseMana == 4, "Mindpocalypse: two cards and a crystal each");
        }
    }

    private static void Loatheb()
    {
        var normal = Start("NAX6_01");
        Check(Play(normal, "EX1_561", normal.Player2.Hero) && On(normal.Player1, "EX1_561") == 1, "Normal Loatheb allows Alexstrasza");
        foreach ((string hero, int health, int cost) in new[] { ("NAX6_01", 75, 2), ("NAX6_01H", 99, 0) })
        {
            var g = Start(hero);
            Check(g.Player2.Hero.Health == health, "Loatheb's Health");
            End(g);
            int mine = g.Player1.Hero.Health;
            Check(g.Player2.Hero.HeroPower.Cost == cost && Power(g) && g.Player1.Hero.Health == mine - 3, "Necrotic Aura deals 3");
            Minion yeti = Put(g.Player1, Yeti), second = Put(g.Player1, Yeti);
            Check(Play(g, "NAX6_04") && yeti.Damage == 1 && second.Damage == 1 && On(g.Player2, "NAX6_03t") == 1, "Sporeburst");
            Check(Play(g, "NAX6_03", second) && (second.Zone.Type == Zone.GRAVEYARD) && On(g.Player2, "NAX6_03t") == 2, "Deathbloom");
            Kill(g, g.Player2.BoardZone[0]);
            Check(yeti.AttackDamage == 12, "a dead Spore gives the player's minions +8 Attack (" + yeti.AttackDamage + ")");
        }
        var h = Start("NAX6_01H");
        Check(Play(h, "EX1_561", h.Player2.Hero) && h.Player1.BoardZone.Count == 0 && h.Player2.Hero.Health == 99, "Heroic forbids Alexstrasza");
    }

    private static void Razuvious()
    {
        foreach ((string hero, int damage, string blade, int attack) in new[] { ("NAX7_01", 3, "NAX7_04", 5), ("NAX7_01H", 4, "NAX7_04H", 10) })
        {
            var g = Start(hero, bossBoard: new[] { "NAX7_02", "NAX7_02" });
            End(g);
            int health = g.Player1.Hero.Health;
            Check(Power(g, g.Player1.Hero) && g.Player1.Hero.Health == health - damage, "Unbalancing Strike deals " + damage);
            g.Player1.Hero.Damage = 0;
            Check(Play(g, blade) && g.Player2.Hero.AttackDamage == attack, blade + " Attack");
            Check(g.Process(HeroAttackTask.Any(g.Player2, g.Player1.Hero)) && g.Player1.Hero.Health == 30 - 2 * attack,
                blade + " deals double damage to heroes (" + g.Player1.Hero.Health + ")");
            End(g);
            Minion yeti = Put(g.Player1, "NAX7_02");
            End(g);
            Check(g.Process(HeroAttackTask.Any(g.Player2, yeti)) && yeti.IsDead == (attack >= 7) && (attack >= 7 || yeti.Damage == attack),
                blade + " deals single damage to minions");
            End(g);
            Check(Play(g, "NAX7_05") && On(g.Player2, "NAX7_02") == 0 && On(g.Player1, "NAX7_02") >= 2, "the Crystal takes the Understudies");
            End(g); End(g);
            Check(On(g.Player1, "NAX7_02") >= 2, "for good");
        }
    }

    private static void Gothik()
    {
        foreach ((string hero, bool heroic) in new[] { ("NAX8_01", false), ("NAX8_01H", true) })
        {
            var g = Start(hero);
            End(g);
            g.Player2.BaseMana = 4; g.Player2.UsedMana = 0;
            int hand = g.Player2.HandZone.Count;
            Check(g.Process(HeroPowerTask.Any(g.Player2)) && g.Player2.HandZone.Count == hand + 1 && g.Player2.BaseMana == (heroic ? 5 : 4),
                "Harvest" + (heroic ? " (a card and a crystal)" : " (a card)"));
            foreach ((string id, string spectral, int health) in new[] { ("NAX8_03", "NAX8_03t", 2), ("NAX8_04", "NAX8_04t", 4), ("NAX8_05", "NAX8_05t", 6) })
            {
                Kill(g, Put(g.Player2, id));
                Check(On(g.Player1, spectral) == 1 && g.Player1.BoardZone.First(m => m.Card.Id == spectral).Health == health, id + " leaves " + spectral + " to the player");
            }
            int mine = g.Player1.Hero.Health, theirs = g.Player2.Hero.Health;
            End(g);
            Check(g.Player1.Hero.Health == mine - 3 && g.Player2.Hero.Health == theirs, "the Spectrals hurt the player at the start of the turn");
        }
    }

    private static void Horsemen()
    {
        foreach ((string hero, string[] three, string blade, int bonus, int own) in new[] {
            ("NAX9_01", new[] { "NAX9_02", "NAX9_04", "NAX9_03" }, "NAX9_05", 3, 1),
            ("NAX9_01H", new[] { "NAX9_02H", "NAX9_04H", "NAX9_03H" }, "NAX9_05H", 6, 2) })
        {
            var g = Start(hero, bossBoard: three, bossDeck: Enumerable.Repeat(Wisp, 10).Concat(new[] { blade }).Concat(Enumerable.Repeat(Wisp, 10)).ToArray());
            Check(g.Player2.Hero.IsImmune, "Rivendare is Immune behind the Horsemen");
            End(g);
            bool heroic = hero.EndsWith("H");
            Check(g.Player2.HandZone.Any(x => x.Card.Id == blade) == heroic, "a Runeblade is the Heroic Baron's first draw only");
            int hand = g.Player2.HandZone.Count;
            Check(Power(g) && g.Player2.HandZone.Count == Math.Min(10, hand + 2), "Unholy Shadow draws 2");
            Check(Play(g, blade) && g.Player2.Hero.AttackDamage == own, "Runeblade base Attack");
            Check(Play(g, "NAX9_07") && g.Player2.Hero.AttackDamage == own + 1 && g.Player2.Hero.Weapon.Durability == 4
                && g.Player2.BoardZone[0].AttackDamage == own + 1 && g.Player2.BoardZone[0].Health == 8,
                "Mark of the Horsemen: +1/+1 to minions and weapon (" + g.Player2.Hero.AttackDamage + "/" + g.Player2.Hero.Weapon?.Durability + ")");
            Kill(g, g.Player2.BoardZone[0]); Kill(g, g.Player2.BoardZone[0]);
            Check(g.Player2.Hero.IsImmune && g.Player2.Hero.AttackDamage == own + 1, "one Horseman is enough");
            Kill(g, g.Player2.BoardZone[0]);
            Check(!g.Player2.Hero.IsImmune && g.Player2.Hero.AttackDamage == own + 1 + bonus, "all dead: +" + bonus + " (" + g.Player2.Hero.AttackDamage + ")");
            End(g);
            Check(Play(g, "NEW1_021") && g.Player1.BoardZone.Count == 0, "Doomsayer is forbidden");
            Minion yeti = Put(g.Player1, Yeti);
            Check(Play(g, "EX1_619") && yeti.Health == 5, "Equality fails");
            Check(Play(g, Yeti) && g.Player1.BoardZone.Count == 2, "other cards are fine");
        }
    }

    private static void Patchwerk()
    {
        foreach ((string hero, string hook, int attack) in new[] { ("NAX10_01", "NAX10_02", 5), ("NAX10_01H", "NAX10_02H", 4) })
        {
            var g = Start(hero, weapon: hook, bossDeck: new string[0], first: 2);
            Check(g.Player2.HandZone.Count == 0, "Patchwerk has no cards, not even the Coin: " + string.Join(" ", g.Player2.HandZone.Select(c => c.Card.Id)));
            int health = g.Player2.Hero.Health;
            End(g); End(g);
            Check(g.Player2.HandZone.Count == 0 && g.Player2.Hero.Health == health, "he draws nothing and takes no fatigue");
            Check(g.Player2.Hero.AttackDamage == attack && g.Player2.Hero.HasWindfury == (hook == "NAX10_02H"), hook + " on him");
            Minion yeti = Put(g.Player1, Yeti);
            Check(Power(g, yeti) && yeti.Zone.Type == Zone.GRAVEYARD, "Hateful Strike destroys a minion");
            g.Player2.Hero.Weapon.Damage = g.Player2.Hero.Weapon.Durability + g.Player2.Hero.Weapon.Damage - 1;
            Check(g.Process(HeroAttackTask.Any(g.Player2, g.Player1.Hero)) && g.Player2.Hero.Weapon == null
                && g.Player2.HandZone.Any(c => c.Card.Id == hook), "a broken Hook returns to his hand");
        }
    }

    private static void Grobbulus()
    {
        var g = Start("NAX11_01");
        Minion wisp = Put(g.Player1, Wisp), own = Put(g.Player2, Yeti);
        End(g);
        int health = g.Player1.Hero.Health;
        Check(Power(g) && wisp.Zone.Type == Zone.GRAVEYARD && own.Damage == 1 && On(g.Player2, "NAX11_03") == 1 && g.Player1.Hero.Health == health,
            "Poison Cloud: 1 damage to all minions, a slime for the dead");
        End(g); End(g);
        Kill(g, g.Player2.BoardZone.First(m => m.Card.Id == "NAX11_03"));
        Check(Power(g) && On(g.Player2, "NAX11_03") == 0, "no death, no slime");
        Check(Play(g, "NAX11_04", own) && own.AttackDamage == 8 && own.HasTaunt, "Mutating Injection: +4/+4 and Taunt");
        var h = Start("NAX11_01H");
        Put(h.Player1, Wisp); Put(h.Player1, Wisp); Minion mine = Put(h.Player2, Yeti);
        End(h);
        health = h.Player1.Hero.Health;
        Check(h.Player2.Hero.HeroPower.Cost == 0 && Power(h) && h.Player1.BoardZone.Count == 0 && mine.Damage == 0
            && h.Player1.Hero.Health == health - 2 && On(h.Player2, "NAX11_03") == 1, "Heroic: 2 damage to all enemies, one slime");
        var f = Start("NAX11_01", bossBoard: new[] { Wisp, Wisp, Wisp, Wisp, Wisp, Wisp, Wisp });
        End(f);
        Check(Power(f) && On(f.Player2, "NAX11_03") == 1, "a full board of dying minions has room for the slime");
    }

    private static void Gluth()
    {
        var g = Start("NAX12_01");
        Minion mine = Put(g.Player1, Yeti), own = Put(g.Player2, Yeti);
        End(g);
        Check(Power(g) && mine.Health == 1 && own.Health == 1, "Decimate sets all minions to 1 Health");
        var h = Start("NAX12_01H");
        mine = Put(h.Player1, Yeti); own = Put(h.Player2, Yeti);
        End(h);
        Check(h.Player2.Hero.HeroPower.Cost == 0 && Power(h) && mine.Health == 1 && own.Health == 5, "Heroic Decimate: enemy minions only");
        foreach ((string jaws, int attack) in new[] { ("NAX12_03", 1), ("NAX12_03H", 3) })
        {
            var j = Start("NAX12_01");
            End(j);
            Check(Play(j, jaws) && j.Player2.Hero.AttackDamage == attack, jaws + " Attack");
            Kill(j, Put(j.Player1, Yeti));
            Check(j.Player2.Hero.AttackDamage == attack, "a plain death feeds nothing");
            Kill(j, Put(j.Player1, "FP1_001"));
            Kill(j, Put(j.Player2, "FP1_024"));
            Check(j.Player2.Hero.AttackDamage == attack + 4, "+2 for each Deathrattle death (" + j.Player2.Hero.AttackDamage + ")");
            Check(Play(j, "NAX12_04") && j.Player2.Hero.AttackDamage == attack + 10, "Enrage +6");
            End(j); End(j);
            Check(j.Player2.Hero.AttackDamage == attack + 4, "Enrage lasts one turn");
        }
    }

    private static void Thaddius()
    {
        var g = Start("NAX13_01");
        Minion yeti = Put(g.Player1, Yeti), wisp = Put(g.Player2, "FP1_007");
        End(g);
        Check(g.Player2.BoardZone.Count == 1, "Normal Thaddius summons nothing");
        Check(Power(g) && yeti.AttackDamage == 5 && yeti.Health == 4 && wisp.Zone.Type == Zone.GRAVEYARD, "Polarity Shift swaps; 0 Attack dies");
        End(g); End(g);
        Check(Power(g) && yeti.AttackDamage == 4 && yeti.Health == 5, "and swaps back");
        Check(Play(g, Yeti) && Play(g, "NAX13_03") && g.Player2.BoardZone.Where(m => m.Card.Id == Yeti).All(m => m.Health == 7) && yeti.Health == 5,
            "Supercharge: +2 Health to his minions");
        var h = Start("NAX13_01H");
        End(h);
        Check(On(h.Player2, "NAX13_04H") == 1 && On(h.Player2, "NAX13_05H") == 1, "Heroic: Feugen and Stalagg on his first turn");
        End(h); End(h);
        Check(h.Player2.BoardZone.Count == 2, "only the first turn");
        // His Feugen and Stalagg count for the player's own.
        Kill(h, h.Player2.BoardZone.First(m => m.Card.Id == "NAX13_04H"));
        Kill(h, Put(h.Player1, "FP1_014"));
        Check(On(h.Player1, "FP1_014t") == 1, "the player's Stalagg sees Thaddius's Feugen die");
        Kill(h, h.Player2.BoardZone.First(m => m.Card.Id == "NAX13_05H"));
        Kill(h, Put(h.Player1, "FP1_015"));
        Check(On(h.Player1, "FP1_014t") == 2, "the player's Feugen sees Thaddius's Stalagg die");
    }

    private static void Sapphiron()
    {
        var g = Start("NAX14_01", playerBoard: new[] { "NAX14_03" });
        Minion champion = g.Player1.BoardZone[0];
        Check(champion.IsFrozen, "the Champion is Frozen");
        Minion next = Put(g.Player1, Yeti), far = Put(g.Player1, Yeti), iced = Put(g.Player1, Yeti);
        iced.IsFrozen = true;
        End(g);
        Check(champion.IsFrozen, "still Frozen after the player's turn");
        Check(Power(g) && champion.Zone.Type == Zone.PLAY && next.Zone.Type == Zone.PLAY && far.Zone.Type == Zone.GRAVEYARD
            && iced.Zone.Type == Zone.PLAY, "Frost Breath spares the Frozen and the Champion's neighbour");
        End(g); End(g); End(g);
        Check(champion.IsFrozen && !champion.CanAttack, "permanently");
        int health = g.Player1.Hero.Health;
        End(g);
        Check(Play(g, "NAX14_04") && g.Player1.Hero.Health == health - 8 && g.Player1.Hero.IsFrozen, "Pure Cold: 8 and Freeze");
        var normal = Start("NAX14_01");
        Check(Play(normal, "EX1_561", normal.Player2.Hero) && On(normal.Player1, "EX1_561") == 1, "Normal Sapphiron allows Alexstrasza");
        var h = Start("NAX14_01H");
        Check(h.Player2.Hero.Health == 45 && Play(h, "EX1_561", h.Player2.Hero) && h.Player1.BoardZone.Count == 0 && h.Player2.Hero.Health == 45,
            "Heroic forbids Alexstrasza");
        Minion a = Put(h.Player1, Yeti), b = Put(h.Player1, "CS2_186");
        End(h);
        Check(Power(h) && h.Player1.BoardZone.Count == 0, "Heroic Frost Breath takes everything that is not Frozen");
    }

    private static void KelThuzad()
    {
        foreach ((string hero, bool heroic) in new[] { ("NAX15_01", false), ("NAX15_01H", true) })
        {
            string blast = heroic ? "NAX15_02H" : "NAX15_02", chains = heroic ? "NAX15_04H" : "NAX15_04", guard = heroic ? "NAX15_03t" : "NAX15_03n";
            var g = Start(hero);
            Hero boss = g.Player2.Hero;
            int armor = heroic ? 20 : 10;
            Check(boss.Armor == armor && boss.Health == (heroic ? 45 : 30), "he starts with Armor (" + boss.Armor + ")");
            End(g);
            int health = g.Player1.Hero.Health;
            Check(Power(g) && g.Player1.Hero.Health == health - (heroic ? 3 : 2) && g.Player1.Hero.IsFrozen, "Frost Blast");
            End(g);
            Check(Play(g, Fireball, boss) && boss.Armor == armor - 6 && boss.HeroPower.Card.Id == blast && g.CurrentPlayer == g.Player1, "damage with Armor left");
            boss.Armor = 6;
            Check(Play(g, Fireball, boss) && boss.Armor == 0 && boss.HeroPower.Card.Id == chains, "the last Armor brings phase 2 (" + boss.HeroPower.Card.Id + ")");
            Check(On(g.Player2, guard) == 2 && g.Player2.BoardZone.All(m => m.HasTaunt && m.Health == (heroic ? 5 : 3)), "two Guardians");
            Check(g.CurrentPlayer == g.Player2 && boss.Health == (heroic ? 45 : 30), "and ends the player's turn");
            Play(g, Fireball, boss);
            Check(g.Player2.BoardZone.Count == 2, "phase 2 happens once");
            Minion yeti = Put(g.Player1, Yeti);
            Check(Power(g) && yeti.Controller == g.Player2, "Chains takes a minion");
            if (!heroic)
            {
                Check(yeti.CanAttack, "it can attack at once");
                End(g);
                Check(yeti.Controller == g.Player1, "and goes back at the end of the turn");
            }
            else
            {
                Check(!yeti.CanAttack, "heroic: it waits like a new minion");
                End(g); End(g);
                Check(yeti.Controller == g.Player2 && yeti.CanAttack, "for good");
            }
        }
        // Armor broken by an attack ends the turn too.
        var a = Start("NAX15_01", bossBoard: null);
        Minion attacker = Put(a.Player1, Yeti);
        End(a); End(a);
        a.Player2.Hero.Armor = 4;
        Check(a.Process(MinionAttackTask.Any(a.Player1, attacker, a.Player2.Hero)) && a.CurrentPlayer == a.Player2
            && a.Player2.Hero.HeroPower.Card.Id == "NAX15_04", "an attack that takes the last Armor");
        var t = Start("NAX15_01", bossCard: Wisp, playerCard: Wisp);
        for (int turn = 1; turn <= 10; turn++) { End(t); if (turn == 10) break; End(t); }
        Check(t.Player2.Hero.HeroPower.Card.Id == "NAX15_02", "phase 1 through his 10th turn");
        End(t); End(t);
        Check(t.Player2.Hero.HeroPower.Card.Id == "NAX15_04" && On(t.Player2, "NAX15_03n") == 2 && t.CurrentPlayer == t.Player2,
            "phase 2 at the start of his 11th turn");
        var n = Start("NAX15_01");
        Check(Play(n, "EX1_561", n.Player2.Hero) && On(n.Player1, "EX1_561") == 1, "Normal Kel'Thuzad allows Alexstrasza");
        var h = Start("NAX15_01H");
        Check(Play(h, "EX1_561", h.Player2.Hero) && h.Player1.BoardZone.Count == 0 && h.Player2.Hero.Health == 45, "Heroic forbids Alexstrasza");
    }

    private static void Bigglesworth()
    {
        var g = Start("NAX15_01", "HERO_05");
        Check(Play(g, "NEW1_031") && On(g.Player1, "NAX15_05") == 1 && g.Player1.BoardZone.Count == 1 && g.Player1.BoardZone[0].HasStealth,
            "Animal Companion brings Mr. Bigglesworth: " + string.Join(" ", g.Player1.BoardZone.Select(m => m.Card.Id)));
        var w = Start("NAX15_01", "HERO_05");
        Check(Play(w, "OG_211") && On(w.Player1, "NAX15_05") == 1 && w.Player1.BoardZone.Count == 4,
            "Call of the Wild brings him too: " + string.Join(" ", w.Player1.BoardZone.Select(m => m.Card.Id)));
    }

    private static void Neutrals()
    {
        var g = Start("NAX12_01");
        Minion a = Put(g.Player2, Yeti), knight = Put(g.Player2, "NAXM_001"), b = Put(g.Player2, Yeti), c = Put(g.Player2, Yeti);
        Kill(g, knight);
        Check(a.Zone.Type == Zone.GRAVEYARD && b.Zone.Type == Zone.GRAVEYARD && c.Zone.Type == Zone.PLAY, "Necroknight takes its neighbours");
        new WeaponTask("CS2_106").Process(g, g.Player1, g.Player1.Hero, null);
        Kill(g, Put(g.Player2, "NAXM_002"));
        g.DeathProcessingAndAuraUpdate();
        Check(g.Player1.Hero.Weapon == null, "Skeletal Smith destroys the opponent's weapon");
    }

    private static void Clones()
    {
        var g = Start("NAX15_01");
        End(g);
        Game copy = g.Clone();
        copy.Player2.Hero.Armor = 1;
        End(copy);
        Check(Play(copy, Fireball, copy.Player2.Hero) && copy.Player2.Hero.HeroPower.Card.Id == "NAX15_04" && copy.CurrentPlayer == copy.Player2,
            "phase 2 works in a copied game");
        Check(g.Player2.Hero.HeroPower.Card.Id == "NAX15_02" && g.Player2.Hero.Armor == 10, "and leaves the original alone");
        var h = Start("NAX14_01", playerBoard: new[] { "NAX14_03" }).Clone();
        End(h);
        Check(Power(h) && h.Player1.BoardZone[0].IsFrozen, "the Champion stays Frozen in a copy");
    }
}
