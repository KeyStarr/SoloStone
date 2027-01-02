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
using SabberStoneCore.Tasks.SimpleTasks;

// Engine proofs for One Night in Karazhan's bosses (August 2016): each Hero Power and the rules that are theirs alone.
internal static class KarazhanProof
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
        foreach (Action proof in new Action[] { Registered, Prologue, Golem, Mirror, Chess, Julianne, Wolf, Crone, Curator, Nightbane, Illhoof, Shade, Netherspite, FreeMedivh, Atiesh, Clones })
            try { proof(); }
            catch (Exception e) { Failures.Add(proof.Method.Name + " threw " + e); }
        foreach (string failure in Failures) Console.WriteLine("KarazhanProof FAIL: " + failure);
        if (Failures.Count > 0) throw new Exception("KarazhanProof: " + Failures.Count + " failures");
        Console.WriteLine("PASS KarazhanProof (" + checks + " checks)");
    }

    private static Game Start(string boss, string player = "HERO_08", string[] playerBoard = null, string[] bossBoard = null, string playerCard = Yeti, string bossCard = Yeti)
    {
        Card h1 = Cards.FromId(player), h2 = Cards.FromId(boss);
        var game = new Game(new GameConfig
        {
            RandomSeed = 42,
            StartPlayer = 1,
            Player1HeroClass = h1.Class == CardClass.INVALID ? CardClass.NEUTRAL : h1.Class,
            Player1HeroCard = h1,
            Player2HeroClass = h2.Class == CardClass.INVALID ? CardClass.NEUTRAL : h2.Class,
            Player2HeroCard = h2,
            Player1Deck = Enumerable.Repeat(playerCard, 20).Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat(bossCard, 20).Select(Cards.FromId).ToList(),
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
    private static bool Play(Game g, string id, ICharacter target = null, int position = -1)
    {
        Controller c = g.CurrentPlayer;
        Mana(c);
        if (c.HandZone.IsFull) c.HandZone.Remove(c.HandZone[0]);
        var card = Entity.FromCard(c, Cards.FromId(id));
        Generic.AddHandPhase(c, card);
        g.AuraUpdate();
        return g.Process(PlayCardTask.Any(c, card, target, position));
    }
    private static void Answer(Game g, int pick)
    {
        Controller c = g.Player1.Choice != null ? g.Player1 : g.Player2;
        if (g.Process(ChooseTask.Pick(c, pick))) return;
        var pending = g.GetPendingDecisions().First(d => d.ControllerId == c.Id && d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
        Check(g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(pending.Id, pending.ControllerId, new[] { pick }), out string error), "a choice is accepted: " + error);
    }
    private static int On(Controller c, string id) => c.BoardZone.Count(m => m.Card.Id == id);

    private static void Registered()
    {
        string[] ids = Cards.All.Where(c => c.Id.StartsWith("KARA_") || c.Id.StartsWith("KAR_A")).Where(c => c.Implemented).Select(c => c.Id).ToArray();
        Check(ids.Length > 130, "the bosses' cards are playable (" + ids.Length + ")");
        var missing = Cards.All.Where(c => (c.Id.StartsWith("KARA_") || c.Id.StartsWith("KAR_A")) && !c.Implemented).Select(c => c.Id).ToArray();
        Console.WriteLine("Karazhan cards without rules: " + string.Join(" ", missing));
    }

    private static void Prologue()
    {
        var g = Start("KARA_00_01", "KARA_00_03");
        int hand = g.Player1.HandZone.Count;
        Check(Power(g) && g.Player1.HandZone.Count == hand + 3, "Brilliance draws 3 cards");
        Check(g.Player1.Hero.Armor == 30 && g.Player2.Hero.Armor == 30, "both start with 30 Armor");
        Check(Play(g, "KARA_00_09") && g.Player1.Hero.Armor == 40, "Mage Armor gives 10 Armor");
        Check(Play(g, "KARA_00_10") && g.Player1.SecretZone.Count == 5, "Mysterious Rune puts 5 Secrets into play (" + g.Player1.SecretZone.Count + ")");
        Check(Play(g, "KARA_00_06") && g.Player1.CurrentSpellPower == 5, "Arcane Power gives Spell Damage +5");
        End(g);
        Check(g.Player1.CurrentSpellPower == 0, "Arcane Power lasts one turn");
        Check(Power(g) && On(g.Player2, "KARA_00_02a") == 1, "Legion summons an Abyssal");
    }

    private static void Golem()
    {
        var g = Start("KAR_A02_12");
        End(g);
        Check(Power(g) && On(g.Player2, "KAR_A02_01") == 1, "Be Our Guest summons a Plate");
        Minion plate = g.Player2.BoardZone[0];
        Check(!plate.HasTaunt && !plate.HasCharge && plate.AttackDamage == 1, "a lone Plate is a plain 1/1");
        Put(g.Player2, "KAR_A02_03"); Put(g.Player2, "KAR_A02_04"); Minion cup = Put(g.Player2, "KAR_A02_05");
        Check(plate.HasCharge && plate.HasTaunt && plate.AttackDamage == 2, "Fork, Knife and Cup give Plates Charge, Taunt and +1 Attack");
        Check(!cup.HasTaunt && !cup.HasCharge, "only Plates are helped");
        Check(Play(g, "KAR_A02_09") && plate.AttackDamage == 3 && plate.Health == 2, "Set the Table gives Plates +1/+1");
        int hand = g.Player2.HandZone.Count;
        Check(Play(g, "KAR_A02_10") && g.Player2.HandZone.Count == hand + 1, "Pour a Round draws a card for each Plate");
        Check(Play(g, "KAR_A02_06", plate) && plate.AttackDamage == 5, "Pitcher gives a minion +2/+2");
        cup.Destroy(); g.DeathProcessingAndAuraUpdate();
        Check(plate.AttackDamage == 4, "a dead Cup stops helping");
        var h = Start("KAR_A02_12H"); End(h);
        Check(Power(h) && h.Player2.BoardZone.Count == 2, "heroic: two Plates");
    }

    private static void Mirror()
    {
        var g = Start("KAR_A01_01");
        Check(Play(g, Yeti) && g.Player1.BoardZone.Count == 2 && g.Player2.BoardZone.Count == 0, "Normal: the player who played the minion gets the copy");
        Check(g.Player1.BoardZone.Any(m => m.AttackDamage == 1 && m.Health == 1) && g.Player1.BoardZone.Any(m => m.AttackDamage == 4), "the copy is 1/1, the original is not");
        End(g);
        Check(Play(g, Yeti) && g.Player2.BoardZone.Count == 2, "the boss's own minions are copied for the boss");
        var h = Start("KAR_A01_01H");
        Check(g.Player2.Hero.Armor == 0 && h.Player2.Hero.Armor == 15 && h.Player1.Hero.Armor == 0, "the Heroic Mirror starts with 15 Armor, the Normal one and the player with none");
        Check(h.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryFullEntity>().Any(e => e.Entity.Id == h.Player2.Hero.Id
            && e.Entity.Tags.TryGetValue(GameTag.ARMOR, out int armor) && armor == 15), "and the client is told as his hero is created");
        Check(Play(h, Yeti) && h.Player1.BoardZone.Count == 1 && h.Player2.BoardZone.Count == 1 && h.Player2.BoardZone[0].AttackDamage == 1, "Heroic: the Mirror gets the copy");
        // The copy comes before the Battlecry: Argus (a 2/3) stands beside it and gives it +1/+1 and Taunt.
        var before = Start("KAR_A01_01");
        Check(Play(before, "EX1_093") && before.Player1.BoardZone.Any(m => m.AttackDamage == 2 && m.Health == 2 && m.HasTaunt), "the copy is there before the Battlecry");
    }

    private static void Chess()
    {
        var g = Start("KAR_a10_Boss2", "KAR_a10_Boss1");
        Minion pawn = Put(g.Player1, "KAR_A10_02");
        int health = g.Player2.Hero.Health;
        g.Process(EndTurnTask.Any(g.Player1));
        Check(g.Player2.Hero.Health == health - 1, "a White Pawn with nothing opposite hits the King for 1");
        Minion a = Put(g.Player2, Yeti), b = Put(g.Player2, Yeti), c3 = Put(g.Player2, Yeti);
        End(g);
        Check(!pawn.CanAttack, "Auto-Attack pieces can't attack themselves");
        health = g.Player2.Hero.Health;
        End(g);
        Check(a.Damage == 0 && b.Damage == 1 && c3.Damage == 0 && g.Player2.Hero.Health == health, "one piece against three hits the middle one");
        c3.Destroy(); g.DeathProcessingAndAuraUpdate();
        End(g); End(g);
        Check(a.Damage == 1 && b.Damage == 2, "one piece against two hits both (" + a.Damage + "," + b.Damage + ")");
        Minion bishop = Put(g.Player2, "KAR_A10_06");
        End(g);
        Check(b.Damage == 0 && a.Damage == 1, "a Bishop heals its neighbours");
        End(g);
        Check(g.CurrentPlayer == g.Player2 && Power(g) && g.Player1.BoardZone.Count == 0, "Cheat destroys the left-most enemy minion");
        End(g);
        while (g.Player1.HandZone.Count > 2) g.Player1.HandZone.Remove(g.Player1.HandZone[0]);
        Check(Power(g) && g.Player1.Choice != null && g.Player1.Choice.Choices.Count == 3, "Castle offers three pieces");
        Answer(g, g.Player1.Choice.Choices[0]);
        Check(g.Player1.HandZone.Any(x => x.Card.Id.StartsWith("KAR_A10_")), "the picked piece goes to the hand");
        Put(g.Player1, "KAR_A10_08");
        Check(g.Player1.BoardZone[0].CanAttack && !g.Player1.BoardZone[0].ValidAttackTargets.Contains(g.Player2.Hero), "a Knight has Charge and can't attack heroes");
        Check(g.Player2.DeckZone.Count(x => x.Card.Id == "KAR_A10_01") == 0, "no extra Pawns in Normal");
        var h = Start("KAR_a10_Boss2H", "KAR_a10_Boss1H");
        Check(h.Player2.DeckZone.Take(15).All(x => x.Card.Id == "KAR_A10_01") && h.Player2.DeckZone.Count(x => x.Card.Id == "KAR_A10_01") == 15,
            "the heroic Black King has 15 more Pawns under his deck");
        Put(h.Player1, Wisp); Minion y = Put(h.Player1, Yeti);
        Check(Power(h, y) && y.ZonePosition == 0 && Power(h, h.Player1.BoardZone[1]) && y.ZonePosition == 1, "heroic Castle moves a minion left, more than once a turn");
    }

    private static void Julianne()
    {
        var g = Start("KARA_06_02", bossBoard: new[] { "KARA_06_01" });
        int health = g.Player2.Hero.Health;
        Check(g.Player2.Hero.IsImmune, "Romulo makes Julianne Immune");
        End(g);
        Check(!Power(g), "True Love waits while Romulo lives");
        End(g);
        g.Player2.BoardZone[0].Destroy(); g.DeathProcessingAndAuraUpdate();
        Check(!g.Player2.Hero.IsImmune, "without Romulo she can be hurt");
        Check(Play(g, Fireball, g.Player2.Hero) && g.Player2.Hero.Health == health - 6, "a Fireball hurts her");
        End(g);
        Check(Power(g) && On(g.Player2, "KARA_06_01") == 1 && g.Player2.Hero.IsImmune, "True Love brings Romulo back");
    }

    private static void Wolf()
    {
        var g = Start("KARA_05_01h");
        Check(g.Player1.HandZone.All(c => c.Cost == 1), "the player's minions cost (1)");
        Check(g.Player2.HandZone.Where(c => c is Minion).All(c => c.Cost == 4), "Normal: the Wolf's own do not");
        g.Player1.UsedMana = 0;
        Check(g.Process(PlayCardTask.Any(g.Player1, g.Player1.HandZone[0])), "a Yeti is played for 1 Mana");
        Check(g.Player1.BoardZone[0].AttackDamage == 1 && g.Player1.BoardZone[0].Health == 1, "the player's minions are 1/1");
        Check(Put(g.Player2, Yeti).AttackDamage == 4, "the Wolf's minions keep their stats");
        Check(Start("KARA_05_01hheroic").Player2.HandZone.Where(c => c is Minion).All(c => c.Cost == 1), "Heroic: all minions cost (1)");
    }

    private static void Crone()
    {
        var g = Start("KARA_04_01h", playerBoard: new[] { "KARA_04_01" });
        Minion left = Put(g.Player1, Yeti);
        Check(Play(g, Yeti, position: 0), "a minion is played left of Dorothee");
        Minion first = g.Player1.BoardZone[0];
        Check(first.HasCharge && !first.HasTaunt && first.CanAttack, "left of Dorothee: Charge");
        Check(left.HasTaunt && !left.HasCharge, "right of Dorothee: Taunt");
        End(g);
        Check(!Power(g), "no Twister while Dorothee lives");
        End(g);
        g.Player1.BoardZone.First(m => m.Card.Id == "KARA_04_01").Destroy(); g.DeathProcessingAndAuraUpdate();
        Check(!left.HasTaunt, "her effects end with her");
        End(g);
        Check(Power(g) && g.State == State.COMPLETE && g.Player1.PlayState == PlayState.LOST, "Twister ends the match when Dorothee is dead");
        foreach (string hero in new[] { "KARA_04_01h", "KARA_04_01heroic" })
        {
            var h = Start(hero, playerBoard: new[] { "KARA_04_01" });
            for (int turn = 1; turn <= 10; turn++)
            {
                End(h);
                h.Player1.Hero.Damage = 0;
                bool drew = h.Player2.HandZone.Any(c => c.Card.Id == "EX1_312");
                Check(drew == (hero == "KARA_04_01heroic" && turn >= 8), hero + " turn " + turn + (drew ? " holds" : " has no") + " Twisting Nether");
                foreach (var card in h.Player2.HandZone.ToArray()) h.Player2.HandZone.Remove(card);
                End(h);
            }
        }
    }

    private static void Curator()
    {
        var g = Start("KARA_07_01");
        Minion attacker = Put(g.Player1, Yeti), target = Put(g.Player2, Yeti);
        End(g); End(g);
        Check(g.Player2.Hero.HasTaunt, "The Curator has Taunt");
        Check(attacker.ValidAttackTargets.Single() == g.Player2.Hero, "only he can be attacked");
        Check(g.Player1.Options().OfType<MinionAttackTask>().All(t => t.Target == g.Player2.Hero) && g.Player1.Options().OfType<MinionAttackTask>().Any(), "the move list agrees");
        Check(!g.Process(MinionAttackTask.Any(g.Player1, attacker, target)), "his minion can't be attacked");
        Check(Play(g, "GIL_113"), "a Rush minion arrives");
        Minion rusher = g.Player1.BoardZone.First(m => m.Card.Id == "GIL_113");
        Check(rusher.ValidAttackTargets.Single() == target && g.Player1.Options().OfType<MinionAttackTask>().Count(t => t.Source == rusher) == 1
            && g.Player1.Options().OfType<MinionAttackTask>().Single(t => t.Source == rusher).Target == target, "on its first turn it may attack his minion instead");
        g.Player1.BoardZone.Remove(rusher);
        Minion wall = Put(g.Player2, "CS2_179");
        Check(attacker.ValidAttackTargets.Count() == 2 && attacker.ValidAttackTargets.Contains(wall), "a Taunt minion beside him can be attacked too");
        Check(g.Process(MinionAttackTask.Any(g.Player1, attacker, g.Player2.Hero)), "attacking him works");
        End(g);
        Check(Play(g, "KARA_07_03") && g.Player2.BoardZone.Last().IsRace(Race.MURLOC), "Murlocs Escaping! summons a Murloc");
    }

    private static void Nightbane()
    {
        var g = Start("KARA_11_01");
        Check(g.Player1.BaseMana == 10 && g.Player1.RemainingMana == 10, "the player starts with 10 Mana (" + g.Player1.BaseMana + "/" + g.Player1.RemainingMana + ")");
        End(g);
        Check(g.Player2.BaseMana == 10 && g.Player2.RemainingMana == 10, "so does Nightbane");
    }

    private static void Illhoof()
    {
        var g = Start("KARA_09_01");
        int health = g.Player2.Hero.Health;
        Check(g.Player2.Hero.IsImmune, "Illhoof is Immune");
        End(g);
        Check(Play(g, "KARA_09_03") && On(g.Player2, "KARA_09_03a") == 2, "Many Imps! summons two Icky Imps");
        End(g);
        g.Player2.BoardZone[0].Destroy(); g.DeathProcessingAndAuraUpdate();
        Check(On(g.Player2, "KARA_09_03a") == 2 && g.Player2.Hero.Health == health - 2, "a dead Imp comes back and costs him 2 Health (" + g.Player2.Hero.Health + ")");
        Minion yeti = Put(g.Player1, Yeti);
        End(g);
        Check(Play(g, "KARA_09_06") && yeti.Damage == 3 && g.Player2.BoardZone.All(m => m.Damage == 0), "Shadow Volley spares Demons");
        g.Player2.Hero.Damage = g.Player2.Hero.BaseHealth - 2;
        End(g);
        Play(g, Fireball, g.Player2.BoardZone[0]);
        Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON, "the last 2 Health ends the match");
    }

    private static void Shade()
    {
        var g = Start("KARA_12_01");
        Check(g.Player1.CurrentSpellPower == 3 && g.Player2.CurrentSpellPower == 3, "Ley Lines: both players have Spell Damage +3");
        Minion attacker = Put(g.Player1, Yeti), other = Put(g.Player1, Yeti);
        End(g);
        Check(Play(g, "KARA_12_03") && g.Player2.SecretZone.Count == 1, "Flame Wreath is a Secret");
        End(g);
        int health = g.Player1.Hero.Health;
        g.Process(MinionAttackTask.Any(g.Player1, attacker, g.Player2.Hero));
        Check(attacker.Damage == 0 && other.IsDead && g.Player1.Hero.Health == health - 8, "Flame Wreath hits everyone but the attacker for 5 (+3)");
    }

    private static void Netherspite()
    {
        var g = Start("KARA_08_01", playerBoard: new[] { "KARA_08_08", "KARA_08_06" });
        Hero boss = g.Player2.Hero;
        Check(KarazhanCards.InBeam(g, "KARA_08_06") == boss && KarazhanCards.InBeam(g, "KARA_08_08") == boss, "with no minions both beams rest on Netherspite");
        int health = boss.Health;
        Check(Play(g, Fireball, boss) && boss.Health == health - 1, "in the blue beam he takes 1 damage at a time");
        Check(boss.Controller.Hero[GameTag.WINDFURY] == 1, "in the red beam he has Windfury");
        Check(Play(g, Yeti, position: 1), "a minion fits between the portals");
        Minion yeti = g.Player1.BoardZone.First(m => m.Card.Id == Yeti);
        Check(yeti.HasWindfury && boss[GameTag.WINDFURY] == 0, "alone between them it takes the red beam");
        health = boss.Health;
        Check(Play(g, Fireball, boss) && boss.Health == health - 6, "and the blue beam, so Netherspite takes full damage");
        Play(g, Fireball, yeti);
        Check(yeti.Damage == 1, "the minion takes 1 at a time");
        End(g);
        Check(Power(g) && boss.AttackDamage == 3, "Nether Rage gives +3 Attack");
        Check(Play(g, "KARA_08_03") && yeti.Health == 1, "Nether Breath sets enemy minions to 1 Health");
        Check(g.Player1.BoardZone.Count(m => m.Card.Id.StartsWith("KARA_08_0")) == 2, "the portals stay");
        var two = Start("KARA_08_01", playerBoard: new[] { "KARA_08_08", "KARA_08_06" });
        Play(two, Yeti, position: 1); two.Player1.BaseMana = 10; two.Player1.UsedMana = 0;
        Play(two, "CS2_179", position: 2);
        Check(KarazhanCards.InBeam(two, "KARA_08_08")?.Card.Id == Yeti && KarazhanCards.InBeam(two, "KARA_08_06")?.Card.Id == "CS2_179", "the red beam is on the left, the blue one on the right");
    }

    private static void FreeMedivh()
    {
        foreach (bool heroic in new[] { false, true })
        {
            string tail = heroic ? "H" : "";
            var g = Start("KARA_13_01" + tail);
            Minion yeti = Put(g.Player1, Yeti);
            End(g);
            Check(Power(g) && On(g.Player2, "KARA_13_03" + tail) == 1, "The Horde summons an Orc");
            new WeaponTask("CS2_106").Process(g, g.Player2, g.Player2.Hero, null);
            Put(g.Player2, "EX1_029");
            End(g);
            g.Player2.BaseMana = 3;
            g.Player2.Hero.Damage = g.Player2.Hero.BaseHealth - 1;
            int mine = g.Player1.Hero.Health;
            Play(g, Fireball, g.Player2.Hero);
            Check(g.State != State.COMPLETE && g.Player2.Hero.Card.Id == "KARA_13_06" + tail, "Nazra's defeat brings Malchezaar (" + g.Player2.Hero.Card.Id + ", " + g.State + ")");
            Check(g[GameTag.MISSION_EVENT] == 9, "and the client plays his arrival");
            Check(g.Player2.Hero.Health == g.Player2.Hero.BaseHealth && g.Player2.Hero.Weapon == null && g.Player2.BoardZone.Count == 0, "he starts fresh");
            Check(g.Player1.Hero.Health == mine, "the Leper Gnome's Deathrattle did not trigger");
            Check(g.Player1.Hero.Weapon?.Card.Id == "KARA_13_26" && g.Player1.BoardZone.Contains(yeti), "the player gets Atiesh and keeps the board");
            Check(g.CurrentPlayer == g.Player2, "the player's turn ends");
            Check(g.Player2.HandZone.Count == 5 && g.Player2.HandZone.Any(c => c.Card.Id == "EX1_312"), "he holds five cards, Twisting Nether among them (" + g.Player2.HandZone.Count + ")");
            Check(g.Player2.BaseMana == (heroic ? 10 : 9), "he has his Mana (" + g.Player2.BaseMana + ")");
            Check(g.Player2.DeckZone.Count == 25, "the rest is his deck (" + g.Player2.DeckZone.Count + ")");
            Check(Power(g) && On(g.Player2, "KARA_00_02a") == (heroic ? 2 : 1), "Legion summons Abyssals");
            g.Player2.Hero.Damage = g.Player2.Hero.BaseHealth - 1;
            g.Player2.Hero.Armor = 0;
            End(g);
            Play(g, Fireball, g.Player2.Hero);
            Check(g.State == State.COMPLETE && g.Player1.PlayState == PlayState.WON, "beating Malchezaar wins");
        }
    }

    private static void Atiesh()
    {
        var g = Start("KARA_13_06");
        new WeaponTask("KARA_13_26").Process(g, g.Player1, g.Player1.Hero, null);
        int durability = g.Player1.Hero.Weapon.Durability;
        Play(g, Fireball, g.Player2.Hero);
        Check(g.Player1.BoardZone.Count == 1 && g.Player1.BoardZone[0].Card.Cost == 4, "Atiesh summons a minion of the spell's Cost");
        Check(g.Player1.Hero.Weapon.Durability == durability - 1, "and loses 1 Durability");
    }

    // The AI searches on copies of the match, so every boss must survive being copied and played on.
    private static void Clones()
    {
        foreach (string boss in new[] { "KARA_00_01", "KAR_A02_12", "KAR_A01_01", "KAR_a10_Boss2", "KARA_06_02", "KARA_05_01h", "KARA_04_01h", "KARA_07_01", "KARA_11_01", "KARA_09_01", "KARA_12_01", "KARA_08_01", "KARA_13_01", "KARA_13_06" })
            foreach (string id in new[] { boss, Cards.All.Any(c => c.Id == boss + "H") ? boss + "H" : Cards.All.Any(c => c.Id == boss + "heroic") ? boss + "heroic" : boss })
            {
                string[] board = id.StartsWith("KARA_08") ? new[] { "KARA_08_08", "KARA_08_06" } : id.StartsWith("KARA_04") ? new[] { "KARA_04_01" } : null;
                var copy = Start(id, playerBoard: board).CloneForSimulation(7);
                var random = new Random(7);
                int moves = 0;
                for (; moves < 250 && copy.State != State.COMPLETE; moves++)
                {
                    Controller chooser = copy.Player1.Choice != null ? copy.Player1 : copy.Player2.Choice != null ? copy.Player2 : null;
                    if (chooser != null) { Answer(copy, chooser.Choice.Choices[random.Next(chooser.Choice.Choices.Count)]); continue; }
                    var options = copy.CurrentPlayer.Options();
                    Check(copy.Process(options[random.Next(options.Count)]), id + ": an offered move is accepted");
                }
                Check(moves > 5, id + " plays on in a copy (" + moves + " moves)");
            }
    }
}
