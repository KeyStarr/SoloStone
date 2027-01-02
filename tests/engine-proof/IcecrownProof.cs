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

// Engine proofs for the Knights of the Frozen Throne missions (August 2017, adventure 402): each Hero Power and the rules that are the bosses' alone.
internal static class IcecrownProof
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
        foreach (Action proof in new Action[] { Registered, Prologue, PrologueTirion, Marrowgar, SkeletalKnight, Saurfang, Deathwhisper,
            Lanathel, Putricide, Sindragosa, LichKingPowers, Frostmourne, FrostmourneFullHand, FrostmourneEmptyBoard, Challenges, Clones })
            try { proof(); }
            catch (Exception e) { Failures.Add(proof.Method.Name + " threw " + e); }
        foreach (string failure in Failures) Console.WriteLine("IcecrownProof FAIL: " + failure);
        if (Failures.Count > 0) throw new Exception("IcecrownProof: " + Failures.Count + " failures");
        Console.WriteLine("PASS IcecrownProof (" + checks + " checks)");
    }

    private static Game Start(string boss, string player = "HERO_08", string[] playerBoard = null, string[] bossBoard = null,
        string playerCard = Yeti, string bossCard = Yeti, int first = 1)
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
            Player1Deck = Enumerable.Repeat(playerCard, 30).Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat(bossCard, 30).Select(Cards.FromId).ToList(),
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
        Mana(c);
        return g.Process(PlayCardTask.Any(c, Hold(c, id), target));
    }
    private static void Damage(Game g, ICharacter target, int amount, IPlayable source = null)
    {
        target.TakeDamage(source ?? (IPlayable)g.CurrentPlayer.Hero, amount);
        g.ProcessTasks();
        g.DeathProcessingAndAuraUpdate();
    }
    private static void Kill(Game g, Minion m) { m.Destroy(); g.DeathProcessingAndAuraUpdate(); }
    private static int On(Controller c, string id) => c.BoardZone.Count(m => m.Card.Id == id);

    private static void Registered()
    {
        var missing = Cards.All.Where(c => c.Id.StartsWith("ICCA") && !c.Id.EndsWith("_TB") && c.Id != "ICCA04_008p" && c.Type != CardType.ENCHANTMENT && !c.Implemented).Select(c => c.Id).ToArray();
        Check(missing.Length == 0, "every Icecrown mission card is implemented, missing " + string.Join(" ", missing));
    }

    private static void Prologue()
    {
        var g = Start("ICCA01_001", playerCard: "EX1_279", bossCard: "ICCA01_004");
        Controller jaina = g.Player1, king = g.Player2;
        Check(king.Hero.HeroPower.Card.Id == "ICCA08_002p", "the Lich King has The Scourge");
        End(g);
        Check(king.BoardZone.Count == 0, "nothing before his turn ends");
        Check(!king.Options().OfType<HeroPowerTask>().Any(), "he never uses The Scourge here");
        End(g);
        Check(On(king, "ICCA01_004t") == 7 && king.BoardZone.All(m => m.HasTaunt && m.AttackDamage == 3), "turn 1: Army of the Dead, seven Ghouls");
        Check(jaina.Hero.Health == 30, "no attack yet");
        End(g); End(g);
        Check(king.Hero.Weapon?.Card.Id == "ICCA01_005" && jaina.Hero.Health == 30 - 21 - 5, "turn 2: Frostmourne, and everything attacks (" + jaina.Hero.Health + ")");
        Check(g.CurrentPlayer == jaina && jaina.HandZone.Any(c => c.Card.Id == "CS2_118"), "turn 3: Jaina draws a Magma Rager (" + string.Join(",", jaina.HandZone.Select(c => c.Card.Id)) + ")");
        jaina.Hero.Armor = 500;
        // The client plays Jaina's death for the Lich King's trigger effect 0, so only her fall may open a block with it.
        int lichKing = king.Hero.Id;
        int[] Effects() => g.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Where(b => b.Source == lichKing && b.BlockType == BlockType.TRIGGER).Select(b => b.EffectIndex ?? -9).ToArray();
        Check(Effects().Length > 0 && Effects().All(i => i == -1), "his turn triggers show nothing (" + string.Join(",", Effects()) + ")");
        End(g); End(g);
        Check(Effects().Count(i => i == 0) == 1, "her fall is shown once (" + string.Join(",", Effects()) + ")");
        // What the client's scene looks for inside that block, in this order; without Tirion's tag it never frees the End Turn button.
        var sent = g.PowerHistory.Full.ToList();
        int fall = sent.FindIndex(e => e is SabberStoneCore.Kettle.PowerHistoryBlockStart b && b.Source == lichKing && b.BlockType == BlockType.TRIGGER && b.EffectIndex == 0);
        int risen = sent.FindIndex(fall, e => e is SabberStoneCore.Kettle.PowerHistoryFullEntity f && f.Entity.Id == jaina.Hero.Id);
        int enters = sent.FindIndex(fall, e => e is SabberStoneCore.Kettle.PowerHistoryTagChange t && t.EntityId == king.Hero.Id && t.Tag == GameTag.LINKED_ENTITY);
        int ends = sent.FindIndex(Math.Max(enters, 0), e => e is SabberStoneCore.Kettle.PowerHistoryBlockEnd);
        Check(fall < risen && risen < enters && enters < ends, $"Jaina rises, then Tirion enters, in one scene ({fall},{risen},{enters},{ends})");
        Check(g[GameTag.MISSION_EVENT] == 105, "the client is told Tirion has come");
        Check(g.State != State.COMPLETE, "her death does not end the match (" + jaina.PlayState + ")");
        Check(jaina.Hero.Card.Id == "ICC_833" && jaina.Hero.HeroPower.Card.Id == "ICC_833h", "she rises as Frost Lich Jaina (" + jaina.Hero.Card.Id + ")");
        Check(jaina.Hero.Health == 30 && jaina.Hero.Armor == 0, "with 30 Health and no Armor");
        Check(king.Hero.Card.Id == "ICCA01_013" && king.Hero.HeroPower.Card.Id == "AT_132_PALADIN" && king.Hero.Health == 30, "Tirion takes the Lich King's place");
        Check(king.BoardZone.Count == 0 && jaina.BoardZone.Count == 0 && king.Hero.Weapon == null, "the board and Frostmourne are gone");
        Check(g.CurrentPlayer == jaina && jaina.BaseMana == 1, "Jaina moves first with 1 Mana (" + g.CurrentPlayer.Id + "," + jaina.BaseMana + ")");
        Check(jaina.DeckZone.Count + jaina.HandZone.Count == 17 && jaina.HandZone.Count == 4, "her second deck, 3 cards and a draw (" + jaina.HandZone.Count + "/" + jaina.DeckZone.Count + ")");
        Check(new[] { "ICCA01_007", "ICCA01_008", "ICCA01_009" }.All(id => king.HandZone.Any(c => c.Card.Id == id)) && king.HandZone.Count == 3, "Tirion's three cards");
        Check(king.DeckZone.Count == 27, "his deck is 25 cards over the two scripted draws (" + king.DeckZone.Count + ")");
        End(g);
        Check(king.HandZone.Any(c => c.Card.Id == "ICCA01_010") && king.BaseMana == 1, "turn 1 draws A. F. Kay, with 1 Mana");
        End(g);
        Check(jaina.HandZone.Any(c => c.Card.Id == "ICC_314t6"), "turn 2: Obliterate");
        End(g);
        Check(king.HandZone.Any(c => c.Card.Id == "ICCA01_011"), "turn 2 draws Warlock on Fire");
        End(g); End(g); End(g);
        Check(jaina.HandZone.Any(c => c.Card.Id == "ICC_314t5"), "turn 4: Death Coil");
        foreach (string gift in new[] { "ICC_314t7", "ICC_314t1", "ICC_314t8" })
        {
            while (jaina.HandZone.Count > 2) jaina.HandZone.Remove(jaina.HandZone[0]);
            End(g); End(g);
            while (jaina.HandZone.Count > 2) jaina.HandZone.Remove(jaina.HandZone[0]);
            End(g); End(g);
            Check(jaina.HandZone.Any(c => c.Card.Id == gift), "every other turn a Death Knight card: " + gift);
        }
        Check(g.State != State.COMPLETE, "the match goes on");
    }

    private static void PrologueTirion()
    {
        foreach (bool jainaDies in new[] { false, true })
        {
            var g = Start("ICCA01_001", bossCard: "ICCA01_004");
            Damage(g, g.Player1.Hero, 100);
            Check(g.Player1.Hero.Card.Id == "ICC_833" && g.State != State.COMPLETE, "any defeat in the first part raises her, on her own turn too");
            Damage(g, jainaDies ? g.Player1.Hero : g.Player2.Hero, 100);
            Check(g.State == State.COMPLETE && g.Player1.PlayState == (jainaDies ? PlayState.LOST : PlayState.WON), "the second part ends for good: " + jainaDies);
        }
        var k = Start("ICCA01_001", first: 2);
        k.Player1.Hero.Damage = 28;
        Check(Play(k, Fireball, k.Player1.Hero) && k.State != State.COMPLETE && k.Player1.Hero.Card.Id == "ICC_833", "a defeat during the Lich King's own turn raises her");
        Check(k.CurrentPlayer == k.Player1 && k.Player1.BaseMana == 1, "and his turn ends at once (" + k.CurrentPlayer.Id + ")");
        var h = Start("ICCA01_001", first: 1);
        h.Player2.Hero.ToBeDestroyed = true; h.DeathProcessingAndAuraUpdate();
        Check(h.State == State.COMPLETE, "the prologue's Lich King can still be beaten, should anyone manage it");
    }

    private static void Marrowgar()
    {
        var g = Start("ICCA06_001");
        End(g);
        g.Player2.Hero.Damage = 25;
        Check(Power(g) && g.Player2.Hero.Health == 30, "Skeletal Reconstruction restores him to full Health");
        Minion mine = Put(g.Player1, Yeti), own = Put(g.Player2, Yeti);
        int hand = g.Player2.HandZone.Count, health = g.Player1.Hero.Health;
        Check(Play(g, "ICCA06_004") && mine.Damage == 1 && g.Player1.Hero.Health == health - 1 && own.Damage == 0, "Bone Storm hits all enemies only");
        Check(g.Player2.HandZone.Count == hand + 1, "and draws a card");
        Put(g.Player2, "ICCA06_005");
        health = g.Player1.Hero.Health;
        End(g);
        Check(g.Player1.Hero.Health == health, "Bone Spike waits for its owner's turn");
        End(g);
        Check(g.Player1.Hero.Health == health - 15, "Bone Spike deals 15 at the start of his turn");
        Check(Play(g, "ICCA06_003") && g.Player2.Hero.Weapon.IsWindfury && g.Player2.Hero.Weapon.Durability == 6, "Bryn'troll has Windfury");
    }

    private static void SkeletalKnight()
    {
        var g = Start("ICCA06_001");
        Minion knight = Put(g.Player1, "ICCA11_001");
        int hand = g.Player2.HandZone.Count;
        Kill(g, knight); g.ProcessTasks();
        Check(g.Player2.HandZone.Count == hand + 1 && g.Player2.HandZone.Last().Card.Set == CardSet.ICECROWN, "the opponent gets a Frozen Throne card");
    }

    private static void Saurfang()
    {
        var g = Start("ICCA09_002");
        Hero boss = g.Player2.Hero;
        Check(boss.Health == 20, "Saurfang has 20 Health");
        Minion yeti = Put(g.Player1, Yeti);
        End(g); End(g);
        Check(Play(g, Fireball, boss) && boss.Health == 20, "spells do nothing");
        g.Process(MinionAttackTask.Any(g.Player1, yeti, boss));
        Check(boss.Health == 20, "minions do nothing");
        new WeaponTask("CS2_106").Process(g, g.Player1, g.Player1.Hero, null);
        Check(g.Process(HeroAttackTask.Any(g.Player1, boss)) && boss.Health == 17, "a weapon hurts him (" + boss.Health + ")");
        Minion beast = Put(g.Player2, "ICCA09_001t1");
        End(g);
        Check(boss.Health == 20, "Blood Beast restores 3 Health at the start of its owner's turn (" + boss.Health + ")");
        Damage(g, beast, 1);
        Check(beast.Damage == 1, "only the hero is protected");
    }

    private static void Deathwhisper()
    {
        foreach (int first in new[] { 1, 2 })
        {
            var g = Start("ICCA10_009", "HERO_09", playerBoard: new[] { "ICCA10_001" }, first: first);
            Minion dragon = g.Player1.BoardZone[0];
            Check(dragon.Health == 1 && dragon.AttackDamage == 30, "Valithria starts at 1 Health, first " + first + " (" + dragon.Health + ")");
            if (first == 2) End(g);
            End(g);
            Check(!dragon.CanAttack, "she can't attack while damaged");
            Check(!g.CurrentPlayer.Opponent.Hero.IsDead && !dragon.IsDead, "nobody died");
            Minion own = Put(g.Player2, Yeti);
            Check(!own.ValidAttackTargets.Contains(dragon) && !g.Player2.Options().OfType<MinionAttackTask>().Any(t => t.Target == dragon), "nor can she be attacked");
            End(g);
            Check(g.CurrentPlayer == g.Player1, "player's turn");
            Check(Play(g, "CS2_007", dragon) && dragon.Damage == 0 && dragon.CanAttack, "healed, she can attack");
            End(g);
            Check(dragon.Health == 1, "Whisper of Death brings her back to 1 Health");
            // The client is told each time her sleep starts or ends, or it keeps showing the old state.
            string Told() => string.Join(",", g.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>()
                .Where(t => t.EntityId == dragon.Id && t.Tag == GameTag.CANT_ATTACK).Select(t => t.Value));
            Check(Told() == "1,0,1", "asleep, awake and asleep again are sent (" + Told() + ")");
            dragon.Silence();
            Check(!dragon.CantAttack && Told() == "1,0,1,0", "a Silence wakes her (" + Told() + ")");
        }
        var h = Start("ICCA10_009");
        Minion yeti = Put(h.Player1, Yeti), own2 = Put(h.Player2, Yeti);
        End(h);
        Check(yeti.Health == 1 && own2.Health == 5, "Whisper of Death damages all enemy minions to 1");
        Check(!h.Player2.Options().OfType<HeroPowerTask>().Any(), "it is not used by hand");
        var i = Start("ICCA10_009", playerBoard: new[] { "ICCA10_001" });
        End(i); End(i);
        Play(i, "CS2_007", i.Player1.BoardZone[0]);
        i.Process(MinionAttackTask.Any(i.Player1, i.Player1.BoardZone[0], i.Player2.Hero));
        Check(i.State == State.COMPLETE && i.Player1.PlayState == PlayState.WON, "a healed Valithria finishes her");
    }

    private static void Lanathel()
    {
        var g = Start("ICCA05_001", bossBoard: new[] { "ICCA05_003", "ICCA05_003" });
        Controller p = g.Player1, boss = g.Player2;
        Check(p.Hero.HeroPower.Card.Id == "ICCA05_002p", "the player has Vampiric Bite from the start (" + p.Hero.HeroPower.Card.Id + ")");
        Minion acolyte = boss.BoardZone[0], mine = Put(p, Yeti);
        Check(acolyte.Health == 10 && acolyte.AttackDamage == 0, "Sleeping Acolytes are 0/10");
        var bites = p.Options().OfType<HeroPowerTask>().ToList();
        Check(bites.Count == 3, "she can bite any minion (" + bites.Count + ")");
        Check(Power(g, acolyte) && acolyte.AttackDamage == 2 && acolyte.Health == 12, "the bitten get +2/+2");
        p.Hero.HeroPower.IsExhausted = false;
        Check(p.Options().OfType<HeroPowerTask>().Count() == 2 && !Power(g, acolyte), "a Vampire can't be bitten again");
        p.Hero.HeroPower.IsExhausted = true;
        int bitten = Bitten(g);
        End(g);
        Check(Bitten(g) == bitten, "a used Bite does nothing more at the turn's end");
        int health = p.Hero.Health; boss.Hero.Damage = 10;
        Check(Power(g, p.Hero) && p.Hero.Health == health - 3 && boss.Hero.Health == 23, "Vampiric Leech deals 3 with Lifesteal (" + boss.Hero.Health + ")");
        End(g);
        bitten = Bitten(g);
        End(g);
        Check(Bitten(g) == bitten + 1, "a turn ended without biting bites a random minion (" + bitten + " -> " + Bitten(g) + ")");
        Check(boss.Hero.HeroPower.Card.Id == "ICCA05_004p", "the boss keeps her Leech");
        new ReplaceHeroPower(Cards.FromId("CS2_034")).Process(g, p, p.Hero, null);
        End(g);
        Check(p.Hero.HeroPower.Card.Id == "CS2_034", "a new Hero Power is kept through the player's turn");
        End(g);
        Check(p.Hero.HeroPower.Card.Id == "ICCA05_002p", "until her next turn");
        int minions = p.HandZone.Count(c => c is Minion);
        Check(Play(g, "ICCA05_021") && p.HandZone.Count(c => c is Minion) == minions - 2 && p.HandZone.Any(c => c is Spell), "Blood Essence makes 2 minions spells");
    }

    private static int Bitten(Game g) => g.Player1.BoardZone.Concat(g.Player2.BoardZone).Count(m => m.AppliedEnchantments?.Any(e => e.Card.Id == "ICCA05_002e") == true);

    private static void Putricide()
    {
        var g = Start("ICCA07_001", playerCard: Fireball);
        Controller p = g.Player1, boss = g.Player2;
        Check(boss.Hero.Armor == 15 && boss.Hero.Health == 30, "he starts with 15 Armor (" + boss.Hero.Armor + ")");
        var secret = (Spell)Hold(boss, "EX1_287");
        Check(secret.Cost == 0, "Mad Science: Secrets cost 0");
        var mine = Hold(p, "EX1_289");
        Check(mine.Cost == 0, "for both players");
        Damage(g, boss.Hero, 10);
        Check(boss.Hero.Card.Id == "ICCA07_001" && boss.Hero.Armor == 5, "no change while Armor is left");
        Damage(g, boss.Hero, 8);
        Check(boss.Hero.Card.Id == "ICCA07_001h2" && boss.Hero.HeroPower.Card.Id == "ICCA07_003p", "broken Armor: Madder Science (" + boss.Hero.Card.Id + ")");
        Check(boss.Hero.Health == 27 && boss.Hero.Armor == 15, "same Health, 15 new Armor (" + boss.Hero.Health + "/" + boss.Hero.Armor + ")");
        Check(On(boss, "ICCA07_008") == 1, "Festergut comes");
        Check(Hold(boss, "CS2_106").Cost == 1 && secret.Cost == 3, "weapons cost 1, Secrets their own again (" + secret.Cost + ")");
        Minion yeti = Put(p, Yeti);
        End(g); End(g);
        Check(yeti.Damage == 3, "Festergut deals 3 at the end of his turn");
        Damage(g, boss.Hero, 20);
        Check(boss.Hero.Card.Id == "ICCA07_001h3" && boss.Hero.HeroPower.Card.Id == "ICCA07_005p", "then Maddest Science");
        Check(boss.Hero.Health == 22 && boss.Hero.Armor == 0, "the rest of the blow went to Health (" + boss.Hero.Health + ")");
        Check(On(boss, "ICC_405") == 1, "Rotface comes");
        Check(secret.Cost == 5 && yeti.Card.Cost == 4 && Hold(p, Wisp).Cost == 5 && Hold(boss, "CS2_106").Cost == 5, "every card costs 5");
        Damage(g, boss.Hero, 100);
        Check(g.State == State.COMPLETE && p.PlayState == PlayState.WON, "the third phase ends the match");
        var h = Start("ICCA07_001");
        Check(Play(h, "ICCA07_004"), "Growing Ooze is played");
        Minion ooze = h.Player1.BoardZone.Last();
        End(h); End(h);
        Check(ooze.AttackDamage == 2 && ooze.Health == 2, "Growing Ooze grows");
    }

    private static void Sindragosa()
    {
        var g = Start("ICCA04_001");
        Controller p = g.Player1, boss = g.Player2;
        Check(boss.Hero.HeroPower.Card.Id == "ICCA04_009p", "Frost Breath at 20");
        Minion a = Put(p, Yeti), own = Put(boss, Yeti);
        Damage(g, boss.Hero, 9);
        Check(On(p, Yeti) == 1, "nothing at 21");
        Damage(g, boss.Hero, 1);
        Check(On(p, "ICCA04_004") == 1 && On(p, Yeti) == 0 && On(boss, Yeti) == 1, "at 20 the player's minions turn to ice");
        Check(p.BoardZone[0].Health == 7 && p.BoardZone[0].AttackDamage == 0, "a 0/7 Block of Ice");
        Check(boss.Hero.HeroPower.Card.Id == "ICCA04_010p", "Frost Breath at 10");
        Put(p, Yeti);
        Damage(g, boss.Hero, 2);
        Check(On(p, Yeti) == 1, "only once at 20");
        Damage(g, boss.Hero, 10);
        Check(On(p, "ICCA04_004") == 2 && On(p, Yeti) == 0 && boss.Hero.HeroPower.Card.Id == "ICCA04_011p", "at 10 again, then Ice Claw");
        End(g);
        int health = p.Hero.Health;
        Check(Power(g, p.Hero) && p.Hero.Health == health - 2, "Ice Claw deals 2");
        Hold(p, Fireball); Hold(p, Fireball);
        int spells = p.HandZone.Count(c => c is Spell);
        health = p.Hero.Health;
        Check(Play(g, "ICCA04_002") && p.Hero.Health == health - 3 * spells, "Unchained Magic: 3 for each spell (" + spells + ")");

        // The fight opens with four Blocks of Ice on the player's side: three places are left, and nothing touches them.
        var iced = Start("ICCA04_001", playerBoard: new[] { "ICCA04_004", "ICCA04_004", "ICCA04_004", "ICCA04_004" });
        Check(On(iced.Player1, "ICCA04_004") == 4 && iced.Player1.BoardZone.All(m => m.Untouchable), "four Blocks of Ice that can't be touched");
        for (int i = 0; i < 3; i++) Check(Play(iced, Wisp), "room for minion " + (i + 1));
        Check(iced.Player1.BoardZone.IsFull, "and no more than three");
    }

    private static void LichKingPowers()
    {
        var g = Start("ICCA08_001", "HERO_06", bossCard: "OG_081");
        Controller p = g.Player1, boss = g.Player2;
        End(g);
        Check(Power(g) && On(boss, "ICCA08_002t") == 1, "The Scourge summons a 2/2 Ghoul");
        Minion yeti = Put(p, Yeti);
        Put(boss, "ICCA08_017");
        End(g);
        Check(!yeti.IsDead, "Val'kyr waits for her owner's turn");
        End(g);
        Check(yeti.IsDead || yeti.Zone.Type != Zone.PLAY, "Val'kyr takes an enemy minion");
        Check(On(boss, "ICCA08_017") == 0, "and herself");
    }

    // Turns pass until the Lich King's seventh has begun; hands are kept small.
    private static Game UntilBlade()
    {
        var g = Start("ICCA08_001", "HERO_06", bossCard: "OG_081");
        for (int turn = 0; turn < 13; turn++)
        {
            while (g.CurrentPlayer.HandZone.Count > 2) g.CurrentPlayer.HandZone.Remove(g.CurrentPlayer.HandZone[0]);
            if (turn == 12) Check(!g.Player2.HandZone.Any(c => c.Card.Id == "ICCA08_020"), "no Frostmourne before his seventh turn");
            End(g);
        }
        return g;
    }

    private static void Frostmourne()
    {
        var g = UntilBlade();
        Controller p = g.Player1, boss = g.Player2;
        var blade = boss.HandZone.FirstOrDefault(c => c.Card.Id == "ICCA08_020");
        Check(g.CurrentPlayer == boss && blade != null, "on turn 7 he draws Frostmourne");
        Minion yeti = Put(p, Yeti); Put(p, Wisp);
        Mana(boss);
        Check(g.Process(PlayCardTask.Any(boss, blade)), "he plays it");
        Check(p.BoardZone.Count == 0 && On(boss, "ICCA08_033") == 2, "your minions are gone, two Trapped Souls rise (" + On(boss, "ICCA08_033") + ")");
        Check(boss.Hero.HeroPower.Card.Id == "ICCA08_032p" && boss.Hero.IsImmune, "Harvest of Souls: Immune with a Soul");
        int health = boss.Hero.Health;
        Damage(g, boss.Hero, 5, p.Hero);
        Check(boss.Hero.Health == health, "he takes no damage");
        int durability = boss.Hero.Weapon.Durability;
        g.Process(HeroAttackTask.Any(boss, p.Hero));
        Check(boss.Hero.Weapon?.Durability == durability, "attacking does not wear the blade");
        var held = Hold(boss, Wisp);
        Check(!g.Process(PlayCardTask.Any(boss, held)) && !boss.Options().OfType<PlayCardTask>().Any(o => o.Source is not HeroPower), "he plays no cards while he wields it");
        End(g);
        Check(Play(g, "EX1_066") && boss.Hero.Weapon?.Card.Id == "ICCA08_020", "Acidic Swamp Ooze can't break it");
        var souls = boss.BoardZone.Where(m => m.Card.Id == "ICCA08_033").ToList();
        Kill(g, souls[0]); g.ProcessTasks();
        Check(boss.Hero.IsImmune && boss.Hero.Weapon != null, "one Soul left: still Immune");
        Kill(g, souls[1]); g.ProcessTasks(); g.DeathProcessingAndAuraUpdate();
        Check(!boss.Hero.IsImmune && boss.Hero.Weapon == null, "the last Soul breaks Frostmourne");
        Check(On(p, Yeti) == 1 && On(p, Wisp) == 1, "the taken minions return");
        Check(boss.Hero.HeroPower.Card.Id == "ICCA08_030p", "Remorseless Winter");
        health = p.Hero.Health;
        End(g);
        Check(p.Hero.Health == health - 1, "1 damage the first time (" + (health - p.Hero.Health) + ")");
        health = p.Hero.Health;
        End(g); End(g);
        Check(p.Hero.Health == health - 2, "2 the second");
        End(g); health = p.Hero.Health; End(g);
        Check(p.Hero.Health == health - 3, "3 the third");
    }

    private static void FrostmourneFullHand()
    {
        var g = Start("ICCA08_001", "HERO_06", bossCard: "OG_081");
        Controller boss = g.Player2;
        int Blades() => boss.HandZone.Count(c => c.Card.Id == "ICCA08_020");
        for (int turn = 0; turn < 13; turn++)
        {
            if (turn == 12) { while (boss.HandZone.Count < 10) Hold(boss, Wisp); }
            else while (g.CurrentPlayer.HandZone.Count > 2) g.CurrentPlayer.HandZone.Remove(g.CurrentPlayer.HandZone[0]);
            End(g);
        }
        Check(boss.HandZone.Count == 10 && Blades() == 1 && boss.HandZone[9].Card.Id == "ICCA08_020", "with a full hand the rightmost card becomes Frostmourne (" + Blades() + ")");
        boss.HandZone.Remove(boss.HandZone[0]); boss.HandZone.Remove(boss.HandZone[0]);
        End(g); End(g);
        Check(Blades() == 2, "and the next turn brings another (" + Blades() + ")");
        End(g); End(g);
        Check(Blades() == 2, "but no third");
    }

    private static void FrostmourneEmptyBoard()
    {
        var g = UntilBlade();
        Controller boss = g.Player2;
        Mana(boss);
        g.Process(PlayCardTask.Any(boss, boss.HandZone.First(c => c.Card.Id == "ICCA08_020")));
        End(g);
        Check(boss.Hero.Weapon == null && boss.Hero.HeroPower.Card.Id == "ICCA08_030p" && !boss.Hero.IsImmune, "with nothing taken the blade breaks at the turn's end");
    }

    private static void Challenges()
    {
        (string Hero, string Card)[] table = { ("HERO_04", "ICCA08_022"), ("HERO_02", "ICCA08_023"), ("HERO_06", "ICCA08_025"), ("HERO_09", "ICCA08_029"),
            ("HERO_07", "ICCA08_026"), ("HERO_05", "ICCA08_024"), ("HERO_01", "ICCA08_027"), ("HERO_08", "ICCA08_021"), ("HERO_03", "ICCA08_028") };
        foreach (var (hero, card) in table)
        {
            var g = Start("ICCA08_001", hero, first: 2);
            Check(g.Player2.GraveyardZone.Any(c => c.Card.Id == card), hero + ": he casts " + card + " on turn 1");
            Check(table.Count(row => g.Player2.GraveyardZone.Any(c => c.Card.Id == row.Card)) == 1, hero + ": only that one");
        }
        var none = Start("ICCA08_001", "HERO_10", first: 2);
        Check(!none.Player2.GraveyardZone.Any(c => c.Card.Id.StartsWith("ICCA08_02")), "a Demon Hunter gets none");

        var mage = Start("ICCA08_001", first: 2);
        Check(mage.Player1.Hero.Health == 1, "The True Lich: 1 Health");

        var warrior = Start("ICCA08_001", "HERO_01", first: 2);
        Check(warrior.Player2.Hero.Armor == 100, "The True King: 100 Armor");

        var paladin = Start("ICCA08_001", "HERO_04");
        End(paladin);
        Minion yeti = Put(paladin.Player1, Yeti);
        Kill(paladin, yeti); paladin.ProcessTasks();
        Check(On(paladin.Player2, Yeti) == 1, "Fallen Champions: he takes the dead");

        var shaman = Start("ICCA08_001", "HERO_02", first: 2);
        Check(shaman.Player1.DeckZone.Concat(shaman.Player1.HandZone).Where(c => c is Minion).All(c => ((Minion)c).AttackDamage == 1 && ((Minion)c).Health == 1), "Necrotic Plague: 1/1");

        var druid = Start("ICCA08_001", "HERO_06", playerBoard: new[] { Wisp, Yeti }, playerCard: Wisp, first: 2);
        Check(On(druid.Player1, Wisp) == 0 && On(druid.Player1, Yeti) == 1, "Purge the Weak: the board");
        Check(!druid.Player1.DeckZone.Any() && !druid.Player1.HandZone.Any(c => c.Card.Id == Wisp), "and hand and deck");

        var rogue = Start("ICCA08_001", "HERO_03", playerCard: Fireball, first: 2);
        Check(rogue.Player1.DeckZone.Count == 0 && rogue.Player1.HandZone.All(c => c.Card.Id == "GAME_005" || !(c is Spell)), "The Price of Power: no spells");

        var warlock = Start("ICCA08_001", "HERO_07", first: 2);
        Check(warlock.Player1.Hero.Health < 30, "Soul Reaper hurts for duplicates (" + warlock.Player1.Hero.Health + ")");

        var hunter = Start("ICCA08_001", "HERO_05", first: 2);
        Check(hunter.Player1.Hero.Health < 30 || hunter.State == State.COMPLETE, "The Hunted hurts for minions (" + hunter.Player1.Hero.Health + ")");
    }

    // The AI searches on copies of the match, so every boss must survive being copied and played on.
    private static void Clones()
    {
        foreach (string boss in new[] { "ICCA01_001", "ICCA06_001", "ICCA09_002", "ICCA10_009", "ICCA05_001", "ICCA07_001", "ICCA04_001", "ICCA08_001" })
        {
            string[] board = boss == "ICCA10_009" ? new[] { "ICCA10_001" } : null;
            var original = Start(boss, playerBoard: board);
            if (boss == "ICCA01_001") { End(original); End(original); }
            var copy = original.CloneForSimulation(7);
            if (boss == "ICCA01_001")
            {
                End(copy); End(copy);
                Check(copy.Player2.Hero.Weapon?.Card.Id == "ICCA01_005" && original.Player2.Hero.Weapon == null, "the script runs on in a copy");
                End(copy); End(copy);
                Check(copy.Player1.Hero.Card.Id == "ICC_833" && original.Player1.Hero.Card.Id == "HERO_08", "she rises in the copy alone");
                var second = copy.CloneForSimulation(9);
                End(second); End(second); End(second);
                Check(second.Player1.HandZone.Any(c => c.Card.Id == "ICC_314t6"), "Tirion's part goes on in a copy of a copy");
                copy = second;
            }
            if (boss == "ICCA07_001")
            {
                Damage(copy, copy.Player2.Hero, 15);
                Check(copy.Player2.Hero.Card.Id == "ICCA07_001h2" && original.Player2.Hero.Card.Id == "ICCA07_001", "a phase changes in the copy alone");
            }
            var random = new Random(7);
            int moves = 0;
            for (; moves < 250 && copy.State != State.COMPLETE; moves++)
            {
                Controller chooser = copy.Player1.Choice != null ? copy.Player1 : copy.Player2.Choice != null ? copy.Player2 : null;
                if (chooser != null)
                {
                    int pick = chooser.Choice.Choices[random.Next(chooser.Choice.Choices.Count)];
                    if (copy.Process(ChooseTask.Pick(chooser, pick))) continue;
                    var pending = copy.GetPendingDecisions().First(d => d.ControllerId == chooser.Id && d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
                    Check(copy.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(pending.Id, pending.ControllerId, new[] { pick }), out string error), "choice: " + error);
                    continue;
                }
                var options = copy.CurrentPlayer.Options();
                var move = options[random.Next(options.Count)];
                if (!copy.Process(move)) { Check(false, boss + ": an offered move is refused: " + move); break; }
            }
            Check(moves > 0, boss + " plays on in a copy (" + moves + " moves)");
        }
    }
}
