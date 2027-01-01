using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// Engine proofs for The League of Explorers (November 2015, adventure 8): each Hero Power and the rules that are the bosses' alone.
internal static class LeagueOfExplorersProof
{
    private static int checks;
    private static readonly List<string> Failures = new();
    private const string Yeti = "CS2_182", Wisp = "CS2_231", Fireball = "CS2_029", Murloc = "CS2_168";
    private static readonly string[] MineDeck = new[] { ("LOEA07_18", 4), ("LOEA07_20", 4), ("LOEA07_21", 3), ("LOEA07_24", 5), ("LOEA07_25", 6), ("LOEA07_26", 5), ("LOEA07_28", 3) }
        .SelectMany(x => Enumerable.Repeat(x.Item1, x.Item2)).ToArray();

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) Failures.Add(message);
    }

    internal static void Run()
    {
        checks = 0;
        Failures.Clear();
        foreach (Action proof in new Action[] { Registered, Armor, Zinaar, Wishes, Phaerix, TempleNormal, TempleHeroic, TempleShortcut, TempleChoices, Scarvash,
            MineCart, MineCards, Archaedas, Slitherspear, Giantfin, Nazjar, Skelesaurus, Sentinel, Rafaam, Staff, Artifacts, Legends })
            try { proof(); }
            catch (Exception e) { Failures.Add(proof.Method.Name + " threw " + e); }
        foreach (string failure in Failures) Console.WriteLine("LeagueOfExplorersProof FAIL: " + failure);
        if (Failures.Count > 0) throw new Exception("LeagueOfExplorersProof: " + Failures.Count + " failures");
        Console.WriteLine("PASS LeagueOfExplorersProof (" + checks + " checks)");
    }

    // What the guides say each boss starts with: 15 on Heroic, none on Normal.
    private static void Armor()
    {
        foreach (string boss in new[] { "LOEA01_01h", "LOEA02_01h", "LOEA05_01h", "LOEA08_01h", "LOEA09_1H", "LOEA10_1H", "LOEA12_1H", "LOEA13_1h",
            "LOEA14_1H", "LOEA15_1H", "LOEA16_1H" })
        {
            Check(Start(boss).Player2.Hero.Armor == 15, boss + ": 15 Armor");
            Check(Start(boss.Substring(0, boss.Length - 1)).Player2.Hero.Armor == 0, boss + " on Normal: none");
        }
    }

    private static Game Start(string boss, string player = "HERO_08", string[] playerBoard = null, string[] bossBoard = null,
        string playerCard = Yeti, string bossCard = Yeti, string[] playerDeck = null, string[] bossDeck = null, int first = 1)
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
            Player1Deck = (playerDeck ?? Enumerable.Repeat(playerCard, 30).ToArray()).Select(Cards.FromId).ToList(),
            Player2Deck = (bossDeck ?? Enumerable.Repeat(bossCard, 30).ToArray()).Select(Cards.FromId).ToList(),
            Player1StartingBoard = playerBoard,
            Player2StartingBoard = bossBoard,
            FormatType = FormatType.FT_WILD,
            FillDecks = false,
            SkipMulligan = true,
            Shuffle = false,
            History = true,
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
    private static IPlayable Give(Controller c, string id)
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
        Mana(c);
        var card = Give(c, id);
        return g.Process(PlayCardTask.Any(c, card, target));
    }
    private static void Kill(Game g, Minion m) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }
    private static int On(Controller c, string id) => c.BoardZone.Count(m => m.Card.Id == id);
    private static void EmptyHand(Controller c) { while (c.HandZone.Count > 0) c.HandZone.Remove(c.HandZone[0]); }

    // Answers the open choice with the card of this id (or the first offer) and returns what was offered.
    private static string[] Answer(Game g, string id = null)
    {
        Controller c = g.Player1.Choice != null ? g.Player1 : g.Player2;
        if (c.Choice == null) return Array.Empty<string>();
        var offered = c.Choice.Choices.Select(x => g.IdEntityDic[x].Card.Id).ToArray();
        int pick = c.Choice.Choices.FirstOrDefault(x => id == null || g.IdEntityDic[x].Card.Id == id);
        if (pick == 0) { Check(false, "the offer holds " + id + " (" + string.Join(",", offered) + ")"); pick = c.Choice.Choices[0]; }
        if (g.Process(ChooseTask.Pick(c, pick))) return offered;
        var pending = g.GetPendingDecisions().First(d => d.ControllerId == c.Id && d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
        Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(pending.Id, pending.ControllerId, new[] { pick }), out string error), "a choice is accepted: " + error);
        return offered;
    }

    private static void Registered()
    {
        var missing = Cards.All.Where(c => c.Id.StartsWith("LOEA") && !c.Implemented).Select(c => c.Id).OrderBy(x => x).ToArray();
        // The powers of unused Naga variants, Boneraptor and enchantments no fight needs.
        Console.WriteLine("League of Explorers cards without rules: " + string.Join(" ", missing));
        string[] unused = { "LOEA04_01e", "LOEA04_01eh", "LOEA09_3b", "LOEA09_3c", "LOEA09_3d", "LOEA15_3", "LOEA15_3H" };
        Check(!missing.Except(unused).Any(), "every card a fight needs has rules: " + string.Join(" ", missing.Except(unused)));
    }

    private static void Zinaar()
    {
        foreach (bool heroic in new[] { false, true })
        {
            var g = Start(heroic ? "LOEA02_01h" : "LOEA02_01");
            End(g);
            EmptyHand(g.Player1);
            int hand = g.Player2.HandZone.Count, crystals = g.Player2.BaseMana;
            g.Player2.UsedMana = 0;
            Check(g.Process(HeroPowerTask.Any(g.Player2)), "Djinn's Intuition can be used");
            Check(g.Player2.HandZone.Count == hand + 1, "Djinn's Intuition draws a card");
            Check(g.Player1.HandZone.Count == 1 && g.Player1.HandZone[0].Card.Id.StartsWith("LOEA02_"), "the opponent gets a Wish");
            Check(g.Player2.BaseMana == crystals + (heroic ? 1 : 0), "only heroic gains a Mana Crystal (" + g.Player2.BaseMana + ")");
        }
    }

    private static void Wishes()
    {
        var g = Start("LOEA02_01", "HERO_08");
        foreach ((string wish, Func<Card, bool> fits) in new (string, Func<Card, bool>)[] {
            ("LOEA02_03", c => c.Type == CardType.SPELL), ("LOEA02_04", c => c.Cost == 4), ("LOEA02_05", c => c.Type == CardType.MINION) })
        {
            EmptyHand(g.Player1);
            Check(Play(g, wish) && g.Player1.Choice != null && g.Player1.Choice.Choices.Count == 3, wish + " offers three");
            var offered = Answer(g);
            Check(offered.Length == 3 && offered.Select(Cards.FromId).All(fits), wish + " offers the right kind: " + string.Join(",", offered));
            Check(g.Player1.HandZone.Count == 1 && g.Player1.HandZone[0].Card.Id == offered[0], wish + " puts the pick in hand");
        }
        EmptyHand(g.Player1);
        Play(g, "LOEA02_10");
        Check(Answer(g, "LOEA02_10c").OrderBy(x => x).SequenceEqual(new[] { "LOEA02_10a", "LOEA02_10c", "NEW1_034" }), "the three Companions");
        g.Player1.BaseMana = 10;
        Check(g.Process(PlayCardTask.Any(g.Player1, g.Player1.HandZone[0])) && g.Player1.BoardZone[0].HasTaunt, "Misha has Taunt");
        Check(Play(g, "LOEA02_10a") && g.Player1.BoardZone[0].AttackDamage == 5 && g.Player1.BoardZone[1].AttackDamage == 2, "Leokk helps the others");
        EmptyHand(g.Player1);
        Check(Play(g, "LOEA02_06") && g.Player1.HandZone.Count == 2, "Wish for More Wishes gives two");
    }

    private static void Phaerix()
    {
        var g = Start("LOEA01_01", bossBoard: new[] { "LOEA01_11" });
        Check(g.Player2.Hero.IsImmune && !g.Player1.Hero.IsImmune, "the Rod makes Phaerix Immune");
        Kill(g, g.Player2.BoardZone[0]);
        Check(On(g.Player1, "LOEA01_11") == 1 && g.Player1.Hero.IsImmune && !g.Player2.Hero.IsImmune, "a destroyed Rod goes to the player");
        Check(Play(g, "EX1_332", g.Player1.BoardZone[0]), "Silence");
        Check(g.Player1.Hero.IsImmune, "a silenced Rod still protects");
        Kill(g, g.Player1.BoardZone[0]);
        Check(g.Player2.BoardZone.Count == 0 && !g.Player1.Hero.IsImmune, "a silenced Rod is not handed over");
        var rod = Put(g.Player1, "LOEA01_11");
        for (int i = 0; i < 7; i++) Put(g.Player2, Wisp);
        Kill(g, rod);
        Check(On(g.Player2, "LOEA01_11") == 0 && !g.Player2.Hero.IsImmune, "with a full board the Rod is gone");

        var h = Start("LOEA01_01h", bossBoard: new[] { "LOEA01_11h" });
        Check(h.Player2.Hero.IsImmune && h.Player2.BoardZone[0].AttackDamage == 3 && h.Player2.BoardZone[0].Health == 8, "heroic: Phaerix Immune, his Rod is 3/8");
        Kill(h, h.Player2.BoardZone[0]);
        Check(On(h.Player1, "LOEA01_11h") == 1 && !h.Player1.Hero.IsImmune && h.Player1.BoardZone[0].Health == 5 && !h.Player2.Hero.IsImmune,
            "heroic: the player gets nothing from the Rod");
        foreach (string hoplite in new[] { "LOEA01_12", "LOEA01_12h" })
        {
            var k = Start("LOEA01_01");
            Kill(k, Put(k.Player2, hoplite));
            Check(k.Player1.Hero.Health == 25 && k.Player2.Hero.Health == 25, hoplite + " hurts both heroes");
        }
    }

    // Plays an escape to its end with a player who only ends turns, and reports each boss turn's arrivals.
    private static void TempleNormal() => Temple("LOEA04_01", false);
    private static void TempleHeroic() => Temple("LOEA04_01h", true);

    private static void Temple(string boss, bool heroic)
    {
        var g = Start(boss, bossDeck: Array.Empty<string>());
        Check(g.Player2.Hero.IsImmune && g.Player2.HandZone.Count == 0, "the Temple is Immune and holds no cards");
        string[][] arrivals = heroic
            ? new[] { new[] { "CS2_200" }, new[] { "LOE_009" }, new[] { "LOEA04_13bth", "LOEA04_13bth" }, new string[0], new string[0],
                new[] { "LOEA04_24h", "LOEA04_24h" }, new[] { "LOE_009" }, new[] { "LOEA04_25h" }, new[] { "LOEA04_23h", "LOEA04_23h", "LOEA04_23h" }, new string[0] }
            : new[] { new[] { "FP1_001" }, new[] { "CS2_119" }, new[] { "LOEA04_13bt" }, new string[0], new string[0],
                new[] { "LOEA04_24" }, new[] { "LOE_009" }, new[] { "LOEA04_25" }, new[] { "LOEA04_23", "LOEA04_23" }, new string[0] };
        int bossTurns = 0;
        while (g.State != State.COMPLETE && bossTurns < 20)
        {
            g.Player1.Hero.Armor = 500;
            End(g);
            bossTurns++;
            var arrived = g.Player2.BoardZone.Where(m => m[GameTag.NUM_TURNS_IN_PLAY] == 0).Select(m => m.Card.Id).ToArray();
            Check(arrived.SequenceEqual(arrivals[bossTurns - 1]), "boss turn " + bossTurns + " brings " + string.Join(",", arrived) + " on " + string.Join(",", g.Player2.BoardZone.Select(m => m.Card.Id)));
            End(g);
            if (g.State == State.COMPLETE) break;
            Check(g[GameTag.COST] == LeagueOfExplorersCards.TempleTurns - bossTurns, "the count shown goes down (" + g[GameTag.COST] + ")");
            string[] offered = null;
            int before = g.Player1.HandZone.Count;
            if (g.Player1.Choice != null)
            {
                offered = g.Player1.Choice.Choices.Select(x => g.IdEntityDic[x].Card.Id).ToArray();
                // A clone in the middle of a choice carries it on.
                if (bossTurns == 1)
                {
                    var copy = g.CloneExact();
                    Answer(copy, "LOEA04_28a");
                    Check(copy.Player1.HandZone.Count == before + 2 && g.Player1.HandZone.Count == before, "a clone answers its own choice and draws");
                }
            }
            switch (bossTurns)
            {
                case 1:
                    Check(offered != null && offered.SequenceEqual(new[] { "LOEA04_28a", "LOEA04_28b" }), "A Glowing Pool");
                    Answer(g, "LOEA04_28a");
                    Check(g.Player1.HandZone.Count == before + 2, "Drink Deeply draws, then the turn's draw follows");
                    break;
                case 2:
                    Check(offered != null && offered.SequenceEqual(new[] { "LOEA04_06a", "LOEA04_06b" }), "Pit of Spikes");
                    int armor = g.Player1.Hero.Armor;
                    Answer(g, "LOEA04_06b");
                    Check(g.Player1.Hero.Armor == armor - 5, "Walk Across Gingerly takes 5");
                    break;
                case 3:
                    Check(g.Player1.BoardZone.Any(m => m.Card.Id == "LOE_024t"), "the Rolling Boulder arrives on the player's side");
                    break;
                case 4:
                    Check(offered != null && offered.SequenceEqual(new[] { "LOEA04_29a", "LOEA04_29b" }), "The Eye");
                    Answer(g, "LOEA04_29b");
                    Check(g.Player1.HandZone.Count == Math.Min(10, before + 3), "Investigate the Runes draws 2");
                    Check(On(g.Player2, "LOEA04_27") == 1, "the Animated Statue wakes on " + string.Join(",", g.Player2.BoardZone.Select(m => m.Card.Id)));
                    break;
                case 5:
                    Check(g.Player1.BoardZone.Count == 0 && g.Player2.BoardZone.Count == 0, "the ceiling collapses");
                    break;
                case 7:
                    Check(offered != null && offered.SequenceEqual(new[] { "LOEA04_30a", "LOEA04_31b" }), "The Darkness");
                    Answer(g, "LOEA04_31b");
                    break;
                default:
                    Check(offered == null, "no obstacle after boss turn " + bossTurns);
                    break;
            }
            // The Obsidian Destroyers' Scarabs would fill the board of a player who never attacks.
            foreach (var scarab in g.Player2.BoardZone.Where(m => m.Card.Id == "LOE_009t").ToArray()) g.Player2.BoardZone.Remove(scarab);
            if (bossTurns == 8 && On(g.Player2, heroic ? "LOEA04_25h" : "LOEA04_25") == 1)
                Check(g.Player1.Hero.Armor <= 500 - (heroic ? 5 : 2), "the Seething Statue burns at the end of its turn");
        }
        Check(bossTurns == LeagueOfExplorersCards.TempleTurns, "the exit is reached after 10 boss turns, not " + bossTurns);
        Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON && g.Player2.PlayState == PlayState.LOST, "escaping wins the match");
    }

    private static void TempleShortcut()
    {
        var g = Start("LOEA04_01", bossDeck: Array.Empty<string>());
        int bossTurns = 0;
        while (g.State != State.COMPLETE && bossTurns < 20)
        {
            g.Player1.Hero.Armor = 500;
            End(g);
            bossTurns++;
            End(g);
            if (g.State == State.COMPLETE) break;
            if (bossTurns == 7)
            {
                Answer(g, "LOEA04_30a");
                Check(On(g.Player2, "CS2_186") == 1, "the shortcut meets a War Golem");
            }
            else if (g.Player1.Choice != null) Answer(g);
            if (bossTurns == 8) Check(On(g.Player2, "LOEA04_25") == 0 && On(g.Player2, "LOEA04_23") == 2, "the shortcut skips the Seething Statue");
        }
        Check(bossTurns == 9 && g.Player1.PlayState == PlayState.WON, "the shortcut wins a turn early (" + bossTurns + ")");
    }

    // The other half of each choice, and the Boulder's own rule.
    private static void TempleChoices()
    {
        var g = Start("LOEA04_01", bossDeck: Array.Empty<string>());
        g.Player1.Hero.Armor = 500;
        End(g); End(g);
        int crystals = g.Player1.BaseMana;
        Answer(g, "LOEA04_28b");
        Check(g.Player1.BaseMana == crystals + 1, "Wade Through gains a Mana Crystal");
        End(g); End(g);
        int armor = g.Player1.Hero.Armor;
        Answer(g, "LOEA04_06a");
        Check(g.Player1.Hero.Armor == armor || g.Player1.Hero.Armor == armor - 10, "Swing Across takes 10 or nothing");
        End(g); End(g); End(g);
        g.Player1.Hero.Armor = 0;
        g.Player1.Hero.Damage = 20;
        End(g);
        Answer(g, "LOEA04_29a");
        Check(g.Player1.Hero.Damage == 10, "Touch It restores 10 (" + g.Player1.Hero.Damage + ")");

        var h = Start("LOEA14_1");
        Put(h.Player1, Wisp);
        Put(h.Player1, Yeti);
        Put(h.Player1, "LOE_024t");
        End(h);
        Check(h.Player1.BoardZone.Select(m => m.Card.Id).SequenceEqual(new[] { Wisp, "LOE_024t" }), "the Boulder flattens the minion to its left");
        End(h); End(h);
        Check(h.Player1.BoardZone.Single().Card.Id == "LOE_024t", "and the next one");
        End(h); End(h);
        Check(h.Player1.BoardZone.Single().Card.Id == "LOE_024t", "with nothing to its left it stays put");
    }

    private static void Scarvash()
    {
        var g = Start("LOEA05_01", bossBoard: new[] { "GVG_068", "GVG_067" });
        var minion = Give(g.Player1, Yeti);
        var spell = Give(g.Player1, Fireball);
        Check(minion.Cost == 6 && spell.Cost == 4, "first, minions cost (2) more");
        End(g);
        Check(g.Player2.Hero.HeroPower.Card.Id == "LOEA05_03" && minion.Cost == 4 && spell.Cost == 6, "at the start of his turn it swaps to spells");
        var own = Give(g.Player2, Fireball);
        Check(own.Cost == 4, "his own cards are not taxed");
        End(g); End(g);
        Check(g.Player2.Hero.HeroPower.Card.Id == "LOEA05_02" && minion.Cost == 6 && spell.Cost == 4, "and back to minions");
        End(g); End(g);
        Check(g.Player2.Hero.HeroPower.Card.Id == "LOEA05_03" && minion.Cost == 4 && spell.Cost == 6, "and again");
        var h = Start("LOEA05_01h");
        minion = Give(h.Player1, Yeti);
        spell = Give(h.Player1, Fireball);
        Check(minion.Cost == 11 && spell.Cost == 4, "heroic: minions cost (11)");
        End(h);
        Check(minion.Cost == 4 && spell.Cost == 11, "heroic: then spells cost (11)");
        End(h); End(h);
        Check(minion.Cost == 11 && spell.Cost == 4, "heroic: then minions again");
    }

    private static Game Cart(string boss = "LOEA07_02") =>
        Start(boss, "LOEA07_01", playerDeck: MineDeck, bossDeck: Array.Empty<string>(), first: 2);

    private static void MineCart()
    {
        foreach (bool heroic in new[] { false, true })
        {
            var g = Cart(heroic ? "LOEA07_02h" : "LOEA07_02");
            g.ProcessTasks();
            var seen = new HashSet<string>();
            int bossTurns = 0;
            Check(g.Player1.Hero.HeroPower.Card.Id == "LOEA07_29", "the Mine Cart throws rocks");
            Check(g[GameTag.COST] == LeagueOfExplorersCards.MineTurns, "the client is told 10 turns are left");
            Check(g.CurrentPlayer == g.Player2 && g.Player2.Hero.IsImmune && g.Player2.HandZone.Count == 0, "the boss goes first, Immune and empty-handed");
            while (g.State != State.COMPLETE && bossTurns < 20)
            {
                int expected = bossTurns == 0 ? 3 : 2;
                bossTurns++;
                var arrived = g.Player2.BoardZone.Where(m => m[GameTag.NUM_TURNS_IN_PLAY] == 0).ToList();
                Check(arrived.Count == expected, "boss turn " + bossTurns + " brings " + arrived.Count);
                foreach (var m in arrived) seen.Add(m.Card.Id);
                // Keep room for the next pair.
                foreach (var m in g.Player2.BoardZone.ToArray()) g.Player2.BoardZone.Remove(m);
                End(g);
                if (g.State == State.COMPLETE) break;
                Check(g[GameTag.COST] == LeagueOfExplorersCards.MineTurns - bossTurns, "the count shown goes down (" + g[GameTag.COST] + ")");
                Check(g.Player1.BaseMana == 2 && g.Player1.RemainingMana == 2, "the player is held at 2 Mana (" + g.Player1.BaseMana + ")");
                Check(!g.Player1.HandZone.Any(c => c.Card.Id == "GAME_005"), "no Coin");
                End(g);
            }
            Check(bossTurns == LeagueOfExplorersCards.MineTurns && g.Player1.PlayState == PlayState.WON, "the mine is escaped after 10 boss turns (" + bossTurns + ")");
            Check(seen.Count >= 2 && seen.All(id => id is "LOEA07_09" or "LOEA07_11" or "LOEA07_12" or "LOEA07_14") && (!heroic || !seen.Contains("LOEA07_11")),
                "the pursuers: " + string.Join(",", seen));
        }
        // Barrel Forward is a turn gained, and wins at once when it is the last one.
        var h = Cart();
        End(h);
        Check(Play(h, "LOEA07_21"), "Barrel Forward");
        int turns = 1;
        while (h.State != State.COMPLETE && turns < 20)
        {
            h.Player1.Hero.Armor = 500;
            foreach (var m in h.Player2.BoardZone.ToArray()) h.Player2.BoardZone.Remove(m);
            End(h); turns++;
            End(h);
        }
        Check(turns == 9, "with one Barrel Forward 9 boss turns are enough (" + turns + ")");
        var k = Cart();
        End(k);
        for (int i = 0; i < 8; i++) { Play(k, "LOEA07_21"); }
        Check(k.State != State.COMPLETE, "one turn short");
        Play(k, "LOEA07_21");
        Check(k.State == State.COMPLETE && k.Player1.PlayState == PlayState.WON, "the last Barrel Forward wins at once");
    }

    private static void MineCards()
    {
        var g = Cart();
        End(g);
        foreach (var m in g.Player2.BoardZone.ToArray()) g.Player2.BoardZone.Remove(m);
        Check(!g.Process(HeroPowerTask.Any(g.Player1)), "no rocks without an enemy minion");
        Minion golem = Put(g.Player2, "LOEA07_14");
        Check(Power(g) && golem.Damage == 3, "Throw Rocks deals 3");
        Check(Play(g, "LOEA07_20") && golem.Zone == g.Player2.GraveyardZone, "Boom! deals 3 to enemy minions");
        golem = Put(g.Player2, "LOEA07_14");
        Check(Play(g, "LOEA07_18", golem) && golem.Zone == g.Player2.GraveyardZone, "Dynamite deals 10");
        g.Player1.Hero.Damage = 15;
        Check(Play(g, "LOEA07_28", g.Player1.Hero) && g.Player1.Hero.Damage == 5, "Repairs restores 10");
        EmptyHand(g.Player1);
        Check(Play(g, "LOEA07_26") && g.Player1.HandZone.Count == 3, "Consult Brann draws 3");
        Check(Play(g, "LOEA07_24") && g.Player1.BoardZone[0].HasTaunt && !g.Player1.BoardZone[0].CanAttack, "the Spiked Decoy");
    }

    private static void Archaedas()
    {
        foreach (bool heroic in new[] { false, true })
        {
            var g = Start(heroic ? "LOEA08_01h" : "LOEA08_01");
            End(g);
            Check(Power(g), "Stonesculpting");
            Check(g.Player1.BoardZone.Single().Card.Id == "LOEA06_02t" && g.Player2.BoardZone.Single().Card.Id == (heroic ? "LOEA06_02th" : "LOEA06_02t"),
                "a Statue for both players");
            Minion own = g.Player2.BoardZone[0];
            int each = heroic ? 3 : 1;
            Check(Play(g, heroic ? "LOEA06_03h" : "LOEA06_03") && own.AttackDamage == each && own.HasTaunt && own.Health == (heroic ? 8 : 3)
                && g.Player1.BoardZone[0].AttackDamage == 0, "Animate Earthen helps only his own");
            Minion spare = Put(g.Player2, Yeti);
            Check(Play(g, heroic ? "LOEA06_04h" : "LOEA06_04", g.Player1.Hero) && g.Player1.Hero.Damage == 2 * each
                && g.Player1.BoardZone.Count == 0 && g.Player2.BoardZone.Single() == spare, "Shattering Spree: " + g.Player1.Hero.Damage);
            int damage = g.Player1.Hero.Damage;
            Check(Play(g, "LOEA06_04", g.Player1.Hero) && g.Player1.Hero.Damage == damage, "no Statues, no damage");
        }
    }

    private static void Slitherspear()
    {
        var g = Start("LOEA09_1", bossBoard: new[] { "LOEA09_7" });
        End(g);
        Check(Power(g) && g.Player2.BoardZone.Last().AttackDamage == 1 && g.Player2.BoardZone.Last().Health == 1, "turn 1: a 1/1 Naga");
        End(g); End(g);
        Check(Power(g) && g.Player2.BoardZone.Last().AttackDamage == 2 && g.Player2.BoardZone.Last().Health == 1, "turn 2: a 2/1 Naga");
        End(g);
        EmptyHand(g.Player1);
        Kill(g, g.Player2.BoardZone.First(m => m.Card.Id == "LOEA09_7"));
        Check(g.Player1.HandZone.Single().Card.Id == "LOE_076", "the Cauldron frees Sir Finley");
        Check(g.Player2.Hero.HeroPower.Card.Id == "LOEA09_2", "and Slitherspear is Enraged!");
        End(g);
        Check(Power(g) && g.Player2.Hero.AttackDamage == 2, "Enraged! gives +2 Attack");
        End(g);
        Check(g.Player2.Hero.AttackDamage == 0, "for the turn");

        var h = Start("LOEA09_1H");
        End(h); Power(h); End(h); End(h);
        Check(Power(h) && h.Player2.BoardZone[1].AttackDamage == 2 && h.Player2.BoardZone[1].Health == 2, "Endless Hunger: a 2/2 Naga on turn 2");
        var y = Put(h.Player1, Yeti);
        var own = Put(h.Player2, Yeti);
        Check(Play(h, "LOEA09_6H") && y.Damage == 2 && own.Damage == 0, "the heroic Archer shoots every enemy minion");
        Check(Play(h, "LOEA09_6", y) && y.Damage == 3, "the Archer deals 1");
        Check(Play(h, "LOEA09_9H") && h.Player2.BoardZone.Where(m => m.Card.Id == "LOEA09_5").All(m => m.AttackDamage == 1), "heroic Repellent");
        Check(Play(h, "LOEA09_9") && On(h.Player2, "LOEA09_5") == 0, "Naga Repellent");
        var e = Start("LOEA09_1H");
        End(e);
        new SabberStoneCore.Tasks.SimpleTasks.ReplaceHeroPower(Cards.FromId("LOEA09_2H")).Process(e, e.Player2, e.Player2.Hero, null);
        Check(Power(e) && e.Player2.Hero.AttackDamage == 5, "heroic Enraged! gives +5");
    }

    private static void Giantfin()
    {
        var g = Start("LOEA10_1");
        Give(g.Player1, Wisp); Give(g.Player1, Wisp);
        End(g);
        EmptyHand(g.Player2);
        Check(Power(g) && g.Player2.HandZone.Count == g.Player1.HandZone.Count, "Mrglmrgl draws up to the opponent's hand");
        var h = Start("LOEA10_1H");
        End(h);
        int hand = h.Player2.HandZone.Count;
        Check(Power(h) && h.Player2.HandZone.Count == hand + 2, "heroic: draws 2");
        foreach ((string id, int count) in new[] { ("LOEA10_5", 3), ("LOEA10_5H", 5) })
        {
            var k = Start("LOEA10_1");
            End(k);
            for (int i = 0; i < 4; i++) Kill(k, Put(k.Player2, Murloc));
            for (int i = 0; i < 2; i++) Kill(k, Put(k.Player1, Murloc));
            Kill(k, Put(k.Player1, Yeti));
            Check(Play(k, id) && k.Player2.BoardZone.Count == count && k.Player2.BoardZone.All(m => m.Card.Id == Murloc), id + " summons " + count + " dead Murlocs");
        }
    }

    private static void Nazjar()
    {
        foreach (bool heroic in new[] { false, true })
        {
            var g = Start(heroic ? "LOEA12_1H" : "LOEA12_1", playerBoard: new[] { Yeti }, bossBoard: new[] { Yeti });
            End(g);
            Check(g.Player2.BoardZone[0].Card.Id == Yeti, "nothing changes at the end of the player's turn");
            End(g);
            Minion mine = g.Player2.BoardZone[0], theirs = g.Player1.BoardZone[0];
            Check(mine.Card.Cost == 5 && mine.Card.Id != Yeti, "the boss's minion becomes a 5-Cost one (" + mine.Card.Cost + ")");
            Check(theirs.Card.Cost == (heroic ? 4 : 5) && theirs.Card.Id != Yeti, "the player's is replaced too (" + theirs.Card.Cost + ")");
        }
    }

    private static void Skelesaurus()
    {
        foreach (bool heroic in new[] { false, true })
        {
            var g = Start(heroic ? "LOEA13_1h" : "LOEA13_1");
            End(g);
            EmptyHand(g.Player1); EmptyHand(g.Player2);
            Check(Power(g) && g.Player2.HandZone.Count == 1 && g.Player2.HandZone[0].Cost == 0, "Ancient Power: a card that costs (0)");
            Check(g.Player1.HandZone.Count == (heroic ? 0 : 1) && g.Player1.HandZone.All(c => c.Cost == 0), "the player's share");
        }
    }

    private static void Sentinel()
    {
        var g = Start("LOEA14_1");
        var y = Put(g.Player2, Yeti);
        Check(Play(g, Fireball, g.Player2.Hero) && g.Player2.Hero.Damage == 1, "the Sentinel takes 1 damage at a time");
        Check(Play(g, Fireball, y) && y.Zone == g.Player2.GraveyardZone, "Normal: his minions take it all");
        g.Player2.Hero.Armor = 5;
        Check(Play(g, Fireball, g.Player2.Hero) && g.Player2.Hero.Armor == 4, "Armor loses 1 too");
        var h = Start("LOEA14_1H");
        y = Put(h.Player2, Yeti);
        var z = Put(h.Player1, Yeti);
        Check(Play(h, Fireball, y) && y.Damage == 1, "heroic: minions take 1 as well");
        Check(Play(h, Fireball, h.Player2.Hero) && h.Player2.Hero.Armor == 14, "heroic: the hero too");
        Check(Play(h, Fireball, z) && z.Zone == h.Player1.GraveyardZone, "the player's minions are not armoured");
        End(h);
        Check(Play(h, "LOE_118"), "a Cursed Blade");
        Check(Play(h, Fireball, h.Player2.Hero) && h.Player2.Hero.Armor == 12, "a Cursed Blade doubles the 1 (" + h.Player2.Hero.Armor + ")");
    }

    private static void Rafaam()
    {
        foreach (bool heroic in new[] { false, true })
        {
            string spear = heroic ? "LOEA09_4H" : "LOEA09_4";
            var g = Start(heroic ? "LOEA15_1H" : "LOEA15_1", playerCard: Yeti, bossCard: Wisp);
            Check(g.Player1.HandZone.Concat(g.Player1.DeckZone).Count(c => c.Card.Id == Wisp) == 30, "the player plays the fight's deck");
            Check(g.Player2.HandZone.Concat(g.Player2.DeckZone).Count(c => c.Card.Id == Yeti) == 30, "Rafaam plays the player's deck");
            Check(Play(g, spear) && g.Player1.Hero.Weapon.AttackDamage == 1, "Rare Spear");
            End(g);
            Check(Play(g, "EX1_004"), "Rafaam plays a Rare card");
            if (g.Player2.Choice != null) Answer(g);
            var weapon = g.Player1.Hero.Weapon;
            Check(weapon.AttackDamage == 2 && weapon.Durability == 3, "the Spear grows (" + weapon.AttackDamage + "/" + weapon.Durability + ")");
            Check(Play(g, Yeti) && weapon.AttackDamage == 2, "not from other cards");
            EmptyHand(g.Player2);
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0;
            Check(g.Process(HeroPowerTask.Any(g.Player2)) && g.Player2.HandZone.Count == 1 && g.Player2.HandZone[0] is Minion m
                && m.Cost == Math.Max(0, m.Card.Cost - 3), "Unstable Portal");
            Check(g.Player2.RemainingMana == (heroic ? 10 : 8), "it costs 2, heroic 0");
        }
    }

    private static void Staff()
    {
        foreach (bool heroic in new[] { false, true })
        {
            var g = Start(heroic ? "LOEA16_1H" : "LOEA16_1");
            g.ProcessTasks();
            Check(g.Player1.Hero.HeroPower.Card.Id == (heroic ? "LOEA16_16H" : "LOEA16_16"), "the player's Hero Power is Rummage");
            Check(g.Player2.Hero.IsImmune, "Rafaam starts Immune");
            var immune = new List<bool>();
            var legends = new List<int>();
            for (int turn = 1; turn <= 8; turn++)
            {
                End(g);
                immune.Add(g.Player2.Hero.IsImmune);
                var arrived = g.Player2.BoardZone.Where(m => m[GameTag.NUM_TURNS_IN_PLAY] == 0 && m.Card.Id.StartsWith("LOEA16_")).ToList();
                if (arrived.Count > 0) { legends.Add(turn); Check(arrived[0].AttackDamage >= (heroic ? 10 : 5), "a legend arrives: " + arrived[0].Card.Id); }
                // One that would silence the count (the Steel Sentinel and the rest) is cleared away.
                foreach (var m in g.Player2.BoardZone.ToArray()) g.Player2.BoardZone.Remove(m);
                g.AuraUpdate();
                EmptyHand(g.Player2);
                End(g);
                if (g.Player1.Choice != null) Answer(g);
                Check(g.Player2.Hero.IsImmune == immune[^1], "Immunity holds through the player's turn " + turn);
            }
            Check(immune.SequenceEqual(new[] { true, true, true, false, true, true, true, false }), "the staff charges for 3 turns: " + string.Join(",", immune));
            Check(legends.SequenceEqual(new[] { 4, 8 }), "a legend every fourth turn: " + string.Join(",", legends));
        }
    }

    private static void Artifacts()
    {
        var g = Start("LOEA16_1");
        g.ProcessTasks();
        var found = new List<string>();
        for (int i = 0; i < 12; i++)
        {
            EmptyHand(g.Player1);
            g.Player1.Hero.HeroPower.IsExhausted = false;
            Check(Power(g) && g.Player1.HandZone.Count == 1, "Rummage finds a card");
            found.Add(g.Player1.HandZone[0].Card.Id);
        }
        Check(found.Take(10).Distinct().Count() == 10 && found.Skip(10).All(id => id == "GVG_110t"), "ten artifacts, then Boom Bots: " + string.Join(",", found));
        g.Player1.Hero.HeroPower.IsExhausted = false;

        Game Fresh(out Minion mine, out Minion theirs)
        {
            var f = Start("LOEA14_1");
            mine = Put(f.Player1, Yeti);
            theirs = Put(f.Player2, Yeti);
            return f;
        }
        var a = Fresh(out var m1, out var m2);
        Check(Play(a, "LOEA16_6") && m1.Zone == a.Player1.GraveyardZone && m2.Zone == a.Player2.GraveyardZone && a.Player1.Hero.Damage == 5 && a.Player2.Hero.Damage == 1,
            "Shard of Sulfuras");
        a = Fresh(out m1, out m2);
        m1.Damage = 4; a.Player1.Hero.Damage = 12; a.Player2.Hero.Damage = 12;
        Check(Play(a, "LOEA16_7") && m1.Damage == 0 && a.Player1.Hero.Damage == 2 && a.Player2.Hero.Damage == 2, "Benediction Splinter");
        a = Fresh(out m1, out m2);
        Check(Play(a, "LOEA16_8") && m2.Zone == a.Player2.GraveyardZone && m1.Damage == 0, "Putress' Vial");
        a = Fresh(out m1, out m2);
        Check(Play(a, "LOEA16_9") && m2.Damage == 3 && m1.Damage == 0 && a.Player2.Hero.Damage == 1 && a.Player1.Hero.Damage == 0, "Lothar's Left Greave");
        a = Fresh(out m1, out m2);
        Check(Play(a, "LOEA16_10", m2) && a.Player2.BoardZone[0].Card.Id == "LOE_010", "Hakkari Blood Goblet");
        a = Start("LOEA16_1");
        Check(Play(a, "LOEA16_11") && a.Player1.Hero.Damage + a.Player2.Hero.Damage <= 10 && a.Player1.Hero.Damage > 0, "Crown of Kael'thas splits 10");
        a = Fresh(out m1, out m2);
        EmptyHand(a.Player1); Give(a.Player1, Wisp); Give(a.Player1, Wisp);
        Check(Play(a, "LOEA16_12") && a.Player1.HandZone.Count == 2 && a.Player1.HandZone.All(c => c.Card.Id == "GVG_003"), "Medivh's Locket");
        a = Fresh(out m1, out m2);
        EmptyHand(a.Player1);
        Check(Play(a, "LOEA16_13") && a.Player1.Choice != null, "Eye of Orsis offers minions");
        var offered = Answer(a);
        Check(a.Player1.HandZone.Count == 3 && a.Player1.HandZone.All(c => c.Card.Id == offered[0] && c is Minion), "three copies");
        a = Fresh(out m1, out m2);
        EmptyHand(a.Player1); EmptyHand(a.Player2);
        Check(Play(a, "LOEA16_14") && a.Player1.HandZone.Single() is Spell s && s.Cost == 0 && a.Player2.HandZone.Single() is Spell, "Khadgar's Pipe");
        a = Fresh(out m1, out m2);
        a.Player1.BaseMana = 5; a.Player1.UsedMana = 0;
        var tear = Give(a.Player1, "LOEA16_15");
        Check(a.Process(PlayCardTask.Any(a.Player1, tear)) && a.Player1.RemainingMana == 9, "Ysera's Tear");
    }

    private static void Legends()
    {
        Game WithBoss(string id)
        {
            var g = Start("LOEA14_1", playerBoard: new[] { Yeti, Wisp });
            End(g);
            Put(g.Player2, id);
            EmptyHand(g.Player1); EmptyHand(g.Player2);
            return g;
        }
        // Ancient Power can bring an Unearthed Raptor: a Deathrattle the chosen minion was only given (Soul of the Forest) is not copied.
        var raptor = Start("LOEA13_1", playerBoard: new[] { Yeti });
        Check(Play(raptor, "EX1_158") && Play(raptor, "LOE_019", raptor.Player1.BoardZone[0]), "an Unearthed Raptor picks a minion with a given Deathrattle");
        raptor.Player1.BoardZone.First(m => m.Card.Id == "LOE_019").Destroy();
        raptor.ProcessTasks(); raptor.DeathProcessingAndAuraUpdate();
        Check(On(raptor.Player1, "LOE_019") == 0, "and dies without a fault");
        Check(LeagueOfExplorersCards.LegendIds.Length == 9 && LeagueOfExplorersCards.LegendIds.All(id =>
            Cards.FromId(id).Type == CardType.MINION && Cards.FromId(id + "H").Type == CardType.MINION), "the Staff summons only minions");
        foreach (bool heroic in new[] { false, true })
        {
            string h = heroic ? "H" : "";
            var g = WithBoss("LOEA16_18" + h);
            End(g);
            Check(g.Player2.HandZone.Count == 1 && g.Player2.HandZone[0].Card.Id.StartsWith("LOEA02_"), "Zinaar gains a wish");
            g = WithBoss("LOEA16_19" + h);
            Minion other = Put(g.Player2, Yeti);
            End(g);
            if (heroic) Check(other.IsImmune && !g.Player2.BoardZone[0].IsImmune, "heroic Phaerix: other minions are Immune");
            else
            {
                Check(g.Player2.HandZone.Single().Card.Id == "LOEA16_20", "Phaerix adds a Blessing of the Sun");
                End(g);
                Check(Play(g, "LOEA16_20", other) && other.IsImmune, "the Blessing makes a minion Immune");
                End(g);
                Check(!other.IsImmune, "for the turn");
            }
            g = WithBoss("LOEA16_21" + h);
            Check(Give(g.Player1, Yeti).Cost == (heroic ? 6 : 5) && Give(g.Player2, Yeti).Cost == 4, "Scarvash taxes enemy cards");
            g = WithBoss("LOEA16_22" + h);
            End(g);
            Check(On(g.Player1, "LOEA06_02t") == 1, "Archaedas makes a Statue");
            g = WithBoss("LOEA16_23" + h);
            End(g);
            Check(On(g.Player2, "LOEA09_5") == 2, "Slitherspear brings a Naga for each enemy minion");
            g = WithBoss("LOEA16_24" + h);
            Give(g.Player1, Wisp); Give(g.Player1, Wisp); Give(g.Player1, Wisp);
            End(g);
            Check(g.Player2.HandZone.Count == (heroic ? 2 : 3), "Giantfin draws (" + g.Player2.HandZone.Count + ")");
            g = WithBoss("LOEA16_25" + h);
            Minion boss = g.Player2.BoardZone[0];
            End(g);
            Check(g.Player2.BoardZone[0] == boss && boss.Card.Id == "LOEA16_25" + h && g.Player1.BoardZone[0].Card.Cost == 4 && g.Player1.BoardZone[0].Card.Id != Yeti,
                "Naz'jar replaces the others at the same Cost");
            g = WithBoss("LOEA16_26" + h);
            End(g);
            Check(g.Player2.HandZone.Count == 1 && g.Player2.HandZone[0].Cost == 0, "the Hex gives a card that costs 0");
            g = WithBoss("LOEA16_27" + h);
            Minion steel = g.Player2.BoardZone[0];
            End(g);
            Check(Play(g, Fireball, steel) && steel.Damage == 1, "the Steel Sentinel takes 1 damage at a time");
        }
    }
}
