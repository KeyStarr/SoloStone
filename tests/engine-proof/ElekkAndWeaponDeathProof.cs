using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// Regression proofs for #863 (Augmented Elekk BOT_559) and #864 (Avenge FP1_020 and sibling death triggers).
internal static class ElekkAndWeaponDeathProof
{
    private static void Ok(bool condition, string message) => Core2026Proof.Check(condition, message);

    private static Game Fixture(int seed = 1, CardClass p1 = CardClass.PALADIN, CardClass p2 = CardClass.WARRIOR)
    {
        var g = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            Player1HeroClass = p1,
            Player2HeroClass = p2,
            History = true,
            Logging = true,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild
        });
        g.StartGame();
        foreach (var p in new[] { g.Player1, g.Player2 })
        {
            foreach (var h in p.HandZone.ToArray())
            {
                p.HandZone.Remove(h);
                p.SetasideZone.Add(h);
            }
            p.BaseMana = 10;
        }
        return g;
    }

    private static void ClearDeck(Controller p)
    {
        foreach (var c in p.DeckZone.ToArray())
        {
            p.DeckZone.Remove(c);
            p.SetasideZone.Add(c);
        }
    }

    private static Minion PutMinion(Controller p, string cardId)
    {
        var m = (Minion)Entity.FromCard(p, Cards.FromId(cardId));
        Generic.SummonBlock(p.Game, m, -1, null);
        return m;
    }

    private static Weapon EquipWeapon(Controller p, string cardId)
    {
        new WeaponTask(cardId).Process(p.Game, p, p.Hero, null);
        return p.Hero.Weapon;
    }

    private static void DestroyWeapon(Game g, Controller p)
    {
        // Play Acidic Swamp Ooze from the opponent so weapon destruction matches the reported #864 flow.
        if (g.CurrentPlayer == p) End(g);
        Play(g, p.Opponent, "EX1_066");
    }

    [GroupProof("elekk-and-weapon-death")]
    internal static void Run()
    {
        ElekkOpponentDeckShuffle();
        ElekkFriendlyDeckShuffle();
        ElekkTwoCopiesNoRecursion();
        ElekkSurvivesSnapshotRoundTrip();

        WeaponDeathAvenge();
        WeaponDeathBolvar();
        WeaponDeathMekgineerThermaplugg();
        WeaponDeathSpiritOfTheDead();
        WeaponDeathSpiritOfTheBat();
        WeaponDeathBloodTrollSapper();

        Console.WriteLine("PASS elekk-and-weapon-death (#863, #864)");
    }

    private static void ElekkOpponentDeckShuffle()
    {
        var g = Fixture(11, CardClass.WARRIOR, CardClass.MAGE);
        var p = g.Player1;
        var opp = g.Player2;
        ClearDeck(p);
        ClearDeck(opp);
        PutMinion(p, "BOT_559");

        Play(g, p, "WON_115"); // Blast from the Past shuffles a Bomb (BOT_511t) into opponent's deck.

        Ok(opp.DeckZone.Count(c => c.Card.Id == "BOT_511t") == 2,
            $"#863 opponent deck should have 2 Bombs (got {opp.DeckZone.Count(c => c.Card.Id == "BOT_511t")})");
        Ok(p.DeckZone.Count(c => c.Card.Id == "BOT_511t") == 0,
            $"#863 Elekk owner deck should have 0 Bombs (got {p.DeckZone.Count(c => c.Card.Id == "BOT_511t")})");
    }

    private static void ElekkFriendlyDeckShuffle()
    {
        var g = Fixture(12, CardClass.ROGUE, CardClass.MAGE);
        var p = g.Player1;
        var opp = g.Player2;
        ClearDeck(p);
        ClearDeck(opp);
        PutMinion(p, "BOT_559");
        var minion = PutMinion(p, "CS2_182");

        Play(g, p, "BRM_007", minion); // Gang Up shuffles 3 copies into the friendly deck.

        Ok(p.DeckZone.Count(c => c.Card.Id == "CS2_182") == 6,
            $"#863 friendly deck should have 6 copies (got {p.DeckZone.Count(c => c.Card.Id == "CS2_182")})");
        Ok(opp.DeckZone.Count == 0,
            $"#863 opponent deck should remain empty (got {opp.DeckZone.Count})");
    }

    private static void ElekkTwoCopiesNoRecursion()
    {
        var g = Fixture(13, CardClass.WARRIOR, CardClass.MAGE);
        var p = g.Player1;
        var opp = g.Player2;
        ClearDeck(p);
        ClearDeck(opp);
        PutMinion(p, "BOT_559");
        PutMinion(p, "BOT_559");

        Play(g, p, "WON_115");

        Ok(opp.DeckZone.Count(c => c.Card.Id == "BOT_511t") == 3,
            $"#863 two Elekks should shuffle 3 Bombs into opponent deck without recursing (got {opp.DeckZone.Count(c => c.Card.Id == "BOT_511t")})");
        Ok(p.DeckZone.Count(c => c.Card.Id == "BOT_511t") == 0,
            $"#863 two Elekks should leave owner deck with 0 Bombs (got {p.DeckZone.Count(c => c.Card.Id == "BOT_511t")})");
    }

    private static void ElekkSurvivesSnapshotRoundTrip()
    {
        var g = Fixture(14, CardClass.WARRIOR, CardClass.MAGE);
        ClearDeck(g.Player1);
        ClearDeck(g.Player2);
        Play(g, g.Player1, "BOT_559");
        Add(g.Player1, "WON_115");

        byte[] bytes = g.SaveSnapshot();
        var loaded = Game.LoadSnapshot(bytes);
        var p = loaded.Player1;
        var opp = loaded.Player2;
        var spell = p.HandZone.Single(c => c.Card.Id == "WON_115");
        PlayEntity(loaded, p, spell);

        Ok(opp.DeckZone.Count(c => c.Card.Id == "BOT_511t") == 2,
            $"#863 after snapshot round-trip opponent deck should have 2 Bombs (got {opp.DeckZone.Count(c => c.Card.Id == "BOT_511t")})");
        Ok(p.DeckZone.Count(c => c.Card.Id == "BOT_511t") == 0,
            $"#863 after snapshot round-trip owner deck should have 0 Bombs (got {p.DeckZone.Count(c => c.Card.Id == "BOT_511t")})");
    }

    private static void WeaponDeathAvenge()
    {
        var g = Fixture(21, CardClass.PALADIN, CardClass.WARRIOR);
        var p = g.Player1;
        Play(g, p, "FP1_020"); // Avenge
        var friendly = PutMinion(p, "CS2_182");
        EquipWeapon(p, "AV_146"); // The Immovable Object

        DestroyWeapon(g, p); // Opponent's turn: Acidic Swamp Ooze destroys AV_146.

        Ok(p.Hero.Weapon == null, "#864 AV_146 was destroyed");
        Ok(p.SecretZone.Any(s => s.Card.Id == "FP1_020"), "#864 Avenge did not trigger on weapon destruction");
        Ok(friendly.AppliedEnchantments?.Any(e => e.Card.Id == "FP1_020e") != true, "#864 friendly minion did not receive Avenge buff");

        var victim = PutMinion(p, "CS2_231");
        Kill(g, victim);

        Ok(!p.SecretZone.Any(s => s.Card.Id == "FP1_020"), "#864 Avenge triggered when a friendly minion died");
        Ok(friendly.AppliedEnchantments?.Any(e => e.Card.Id == "FP1_020e") == true, "#864 surviving friendly minion received +3/+2");
    }

    private static void WeaponDeathBolvar()
    {
        var g = Fixture(22, CardClass.PALADIN, CardClass.WARRIOR);
        var p = g.Player1;
        var bolvar = (Minion)Add(p, "GVG_063"); // Bolvar Fordragon in hand
        EquipWeapon(p, "CS2_097");
        int attackBefore = bolvar.AttackDamage;

        DestroyWeapon(g, p);
        Ok(bolvar.AttackDamage == attackBefore, $"#864 Bolvar did not gain Attack on weapon destruction ({bolvar.AttackDamage})");

        var victim = PutMinion(p, "CS2_231");
        Kill(g, victim);
        Ok(bolvar.AttackDamage == attackBefore + 1, $"#864 Bolvar gained +1 Attack on friendly minion death ({bolvar.AttackDamage})");
    }

    private static void WeaponDeathMekgineerThermaplugg()
    {
        var g = Fixture(23, CardClass.WARRIOR, CardClass.PALADIN);
        var p = g.Player1;
        var opp = g.Player2;
        PutMinion(p, "GVG_116"); // Mekgineer Thermaplugg
        EquipWeapon(opp, "CS2_097");

        DestroyWeapon(g, opp);
        Ok(!p.BoardZone.Any(m => m.Card.Id == "EX1_029"), "#864 Mekgineer Thermaplugg did not summon Leper Gnome on enemy weapon destruction");

        var enemyMinion = PutMinion(opp, "CS2_231");
        Kill(g, enemyMinion);
        Ok(p.BoardZone.Count(m => m.Card.Id == "EX1_029") == 1, "#864 Mekgineer Thermaplugg summoned Leper Gnome on enemy minion death");
    }

    private static void WeaponDeathSpiritOfTheDead()
    {
        var g = Fixture(24, CardClass.PRIEST, CardClass.WARRIOR);
        var p = g.Player1;
        ClearDeck(p);
        PutMinion(p, "TRL_502"); // Spirit of the Dead
        EquipWeapon(p, "CS2_097");

        DestroyWeapon(g, p);
        Ok(p.DeckZone.Count == 0, $"#864 Spirit of the Dead did not shuffle destroyed weapon (got {p.DeckZone.Count})");

        var victim = PutMinion(p, "CS2_231");
        Kill(g, victim);
        Ok(p.DeckZone.Count(c => c.Card.Id == "CS2_231") == 1, "#864 Spirit of the Dead shuffled dead friendly minion");
    }

    private static void WeaponDeathSpiritOfTheBat()
    {
        var g = Fixture(25, CardClass.WARLOCK, CardClass.WARRIOR);
        var p = g.Player1;
        PutMinion(p, "TRL_251"); // Spirit of the Bat
        var handMinion = Add(p, "CS2_182");
        EquipWeapon(p, "CS2_097");

        DestroyWeapon(g, p);
        Ok(handMinion.AppliedEnchantments?.Any(e => e.Card.Id == "TRL_251e") != true, "#864 Spirit of the Bat did not buff hand on weapon destruction");

        var victim = PutMinion(p, "CS2_231");
        Kill(g, victim);
        Ok(handMinion.AppliedEnchantments?.Any(e => e.Card.Id == "TRL_251e") == true, "#864 Spirit of the Bat buffed hand minion on friendly minion death");
    }

    private static void WeaponDeathBloodTrollSapper()
    {
        var g = Fixture(26, CardClass.WARLOCK, CardClass.WARRIOR);
        var p = g.Player1;
        var opp = g.Player2;
        PutMinion(p, "TRL_257"); // Blood Troll Sapper
        EquipWeapon(p, "CS2_097");
        int damageBefore = opp.Hero.Damage;

        DestroyWeapon(g, p);
        Ok(opp.Hero.Damage == damageBefore, $"#864 Blood Troll Sapper did not damage enemy hero on weapon destruction ({opp.Hero.Damage})");

        var victim = PutMinion(p, "CS2_231");
        Kill(g, victim);
        Ok(opp.Hero.Damage == damageBefore + 2, $"#864 Blood Troll Sapper dealt 2 damage on friendly minion death ({opp.Hero.Damage})");
    }
}
