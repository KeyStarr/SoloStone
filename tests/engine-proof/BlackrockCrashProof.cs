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

// Engine proofs for Blackrock Crash (July 2019 solo Tavern Brawl, issue #1).
internal static class BlackrockCrashProof
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("BlackrockCrashProof FAIL: " + message);
        checks++;
    }

    internal static void Run()
    {
        checks = 0;
        OvermineAndArchVillainy();
        AmuletAndMirrorVariants();
        OmokkAndGeddon();
        OmnotronCycleAndTrons();
        GarrSimultaneousFiresworn();
        CoreHoundPupRevival();
        AtramedesDragonteeth();
        NefarianAndVaelastrasz();
        RagnarosSulfurasTransition();
        Console.WriteLine("PASS BlackrockCrashProof (" + checks + " checks)");
    }

    private static Game Start(string p1Hero, string p2Hero, IEnumerable<string> p1Deck = null, IEnumerable<string> p2Deck = null)
    {
        var h1 = Cards.FromId(p1Hero);
        var h2 = Cards.FromId(p2Hero);
        var game = new Game(new GameConfig
        {
            RandomSeed = 42,
            StartPlayer = 1,
            Player1HeroClass = h1.Class == CardClass.INVALID ? CardClass.NEUTRAL : h1.Class,
            Player1HeroCard = h1,
            Player2HeroClass = h2.Class == CardClass.INVALID ? CardClass.NEUTRAL : h2.Class,
            Player2HeroCard = h2,
            Player1Deck = (p1Deck ?? Enumerable.Repeat("CS2_182", 15)).Select(Cards.FromId).ToList(),
            Player2Deck = (p2Deck ?? Enumerable.Repeat("CS2_182", 15)).Select(Cards.FromId).ToList(),
            FillDecks = false,
            SkipMulligan = true,
            Shuffle = false,
            Logging = false,
        });
        game.StartGame();
        return game;
    }

    private static void OvermineAndArchVillainy()
    {
        // Dr. Boom Overmine shuffles 2 Bombs (BOT_511t) into opponent's deck.
        var g1 = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Omokk");
        g1.Player1.BaseMana = 10;
        g1.Player1.UsedMana = 0;
        int before = g1.Player2.DeckZone.Count(c => c.Card.Id == "BOT_511t");
        g1.Process(HeroPowerTask.Any(g1.Player1));
        int after = g1.Player2.DeckZone.Count(c => c.Card.Id == "BOT_511t");
        Check(after - before == 2, "Overmine shuffles two BOT_511t Bombs into opponent's deck");

        // Rafaam Arch-Villainy steals a minion from opponent's deck and summons it.
        var g2 = Start("TB_EVILBRM_RafaamH", "TB_EVILBRM_Omokk",
            p2Deck: Enumerable.Repeat("CS2_182", 10));
        g2.Player1.BaseMana = 10;
        g2.Player1.UsedMana = 0;
        int opDeckBefore = g2.Player2.DeckZone.Count;
        g2.Process(HeroPowerTask.Any(g2.Player1));
        Check(g2.Player2.DeckZone.Count == opDeckBefore - 1 && g2.Player1.BoardZone.Count == 1
            && g2.Player1.BoardZone[0].Card.Id == "CS2_182"
            && g2.Player1.BoardZone[0][GameTag.CONTROLLER] == g2.Player1.PlayerId,
            "Arch-Villainy steals a minion from opponent's deck, transfers CONTROLLER tag, and summons it");

        // Rafaam Arch-Villainy steals a spell from opponent's deck into hand.
        var g3 = Start("TB_EVILBRM_RafaamH", "TB_EVILBRM_Omokk",
            p2Deck: Enumerable.Repeat("CS2_029", 10));
        g3.Player1.BaseMana = 10;
        g3.Player1.UsedMana = 0;
        int handBefore = g3.Player1.HandZone.Count;
        g3.Process(HeroPowerTask.Any(g3.Player1));
        Check(g3.Player1.HandZone.Count == handBefore + 1 && g3.Player1.HandZone.Last().Card.Id == "CS2_029"
            && g3.Player1.HandZone.Last()[GameTag.CONTROLLER] == g3.Player1.PlayerId,
            "Arch-Villainy steals a spell from opponent's deck into hand with transferred CONTROLLER tag");
    }

    private static void AmuletAndMirrorVariants()
    {
        var g = Start("TB_EVILBRM_LazulH", "TB_EVILBRM_Omokk");
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        var enemy = (Minion)Entity.FromCard(g.Player2, Cards.FromId("CS2_182"));
        Generic.SummonEntry(g, enemy, 0, g.Player2.Hero);
        var amulet = Entity.FromCard(g.Player1, Cards.FromId("TB_EVILBRM_LOOTA_805"));
        Generic.AddHandPhase(g.Player1, amulet);
        g.Process(PlayCardTask.Any(g.Player1, amulet, enemy));
        Check(g.Player1.BoardZone.Any(m => m.Id == enemy.Id) && RunDeckRules.Of(g.Player1).Contains("CS2_182"),
            "TB_EVILBRM_LOOTA_805 steals enemy minion and adds it to run deck");

        var mirror = Entity.FromCard(g.Player1, Cards.FromId("TB_EVILBRM_LOOTA_813"));
        Generic.AddHandPhase(g.Player1, mirror);
        g.Process(PlayCardTask.Any(g.Player1, mirror, enemy));
        Check(g.Player1.BoardZone.Count == 2 && RunDeckRules.Of(g.Player1).Count(id => id == "CS2_182") == 2,
            "TB_EVILBRM_LOOTA_813 copies target minion and adds it to run deck");
    }

    private static void OmokkAndGeddon()
    {
        // Highlord Omokk ME SMASH destroys a damaged enemy minion, leaves undamaged alone.
        var g1 = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Omokk");
        var healthy = (Minion)Entity.FromCard(g1.Player1, Cards.FromId("CS2_182"));
        var damaged = (Minion)Entity.FromCard(g1.Player1, Cards.FromId("CS2_182"));
        Generic.SummonEntry(g1, healthy, 0, g1.Player1.Hero);
        Generic.SummonEntry(g1, damaged, 1, g1.Player1.Hero);
        damaged.Damage = 1;
        g1.Process(EndTurnTask.Any(g1.Player1));
        g1.Player2.BaseMana = 10;
        g1.Player2.UsedMana = 0;
        g1.Process(HeroPowerTask.Any(g1.Player2));
        Check(g1.Player1.BoardZone.Count == 1 && g1.Player1.BoardZone[0].Id == healthy.Id,
            "Omokk ME SMASH destroys the damaged minion and leaves the healthy minion");

        // Baron Geddon Ignite Mana deals 5 damage when opponent ended turn with unspent mana.
        var g2 = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Geddon");
        int hpBefore = g2.Player1.Hero.Health;
        g2.Process(EndTurnTask.Any(g2.Player1)); // P1 ends turn 1 with 1 unspent mana
        g2.Process(HeroPowerTask.Any(g2.Player2));
        Check(g2.Player1.Hero.Health == hpBefore - 5, "Geddon Ignite Mana deals 5 when opponent left unspent mana");

        // Living Bomb deals 5 to all enemies on Geddon's next turn if enchanted minion survives.
        var victim = (Minion)Entity.FromCard(g2.Player1, Cards.FromId("CS2_182"));
        Generic.SummonEntry(g2, victim, 0, g2.Player1.Hero);
        var bomb = Entity.FromCard(g2.Player2, Cards.FromId("BRMA05_3"));
        Generic.AddHandPhase(g2.Player2, bomb);
        g2.Player2.BaseMana = 10;
        g2.Player2.UsedMana = 0;
        g2.Process(PlayCardTask.Any(g2.Player2, bomb, victim));
        int hpBeforeBomb = g2.Player1.Hero.Health;
        g2.Process(EndTurnTask.Any(g2.Player2));
        g2.Process(EndTurnTask.Any(g2.Player1)); // Now Geddon's turn starts -> Living Bomb detonates
        Check(g2.Player1.Hero.Health == hpBeforeBomb - 5 && victim.IsDead,
            "Living Bomb deals 5 to all enemies on Geddon's next turn");
    }

    private static void OmnotronCycleAndTrons()
    {
        var g = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Omnotron01");
        g.Process(EndTurnTask.Any(g.Player1));
        string[] expectedPowers = { "BRMA14_4", "BRMA14_6", "BRMA14_8", "BRMA14_10" };
        string[] expectedTrons = { "BRMA14_3", "BRMA14_5", "BRMA14_7", "BRMA14_9" };
        for (int i = 0; i < 4; i++)
        {
            g.Player2.BaseMana = 10;
            g.Player2.UsedMana = 0;
            g.Player2.Hero.HeroPower.IsExhausted = false;
            g.Process(HeroPowerTask.Any(g.Player2));
            Check(g.Player2.Hero.HeroPower.Card.Id == expectedPowers[i]
                && g.Player2.BoardZone.Any(m => m.Card.Id == expectedTrons[i]),
                "Omnotron step " + (i + 1) + " summons " + expectedTrons[i] + " and swaps to " + expectedPowers[i]);
        }
        // Arcanotron gives both players Spell Damage +2.
        Check(g.Player1.CurrentSpellPower == 2 && g.Player2.CurrentSpellPower == 2,
            "Arcanotron gives both players Spell Damage +2");
    }

    private static void GarrSimultaneousFiresworn()
    {
        var g = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Garr");
        for (int i = 0; i < 3; i++)
        {
            var fs = (Minion)Entity.FromCard(g.Player2, Cards.FromId("BRMA04_3"));
            Generic.SummonEntry(g, fs, i, g.Player2.Hero);
            fs.Damage = 4; // 1 HP remaining
        }
        g.Process(EndTurnTask.Any(g.Player1));
        int hpBefore = g.Player1.Hero.Health;
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        g.Process(HeroPowerTask.Any(g.Player2)); // Magma Pulse deals 1 to all minions -> all 3 Firesworn die simultaneously
        Check(g.Player1.Hero.Health == hpBefore - 9,
            "Three simultaneous Firesworn deaths deal 3x3 = 9 damage (got " + (hpBefore - g.Player1.Hero.Health) + ")");
    }

    private static void CoreHoundPupRevival()
    {
        var g = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Garr");
        for (int i = 0; i < 2; i++)
            Generic.SummonEntry(g, (Minion)Entity.FromCard(g.Player1, Cards.FromId("BRMC_95he")), i, g.Player1.Hero);
        var pup = g.Player1.BoardZone[0];
        pup.Destroy();
        g.DeathProcessingAndAuraUpdate();
        Check(g.Player1.BoardZone.Count == 1, "One pup survives");
        g.Process(EndTurnTask.Any(g.Player1));
        Check(g.Player1.BoardZone.Count(m => m.Card.Id == "BRMC_95he") == 2, "Survivor revives the fallen pup");
        g.Process(EndTurnTask.Any(g.Player2));
        Check(g.Player1.BoardZone.Count == 2, "Pups ignore earlier deaths");
    }

    private static void AtramedesDragonteeth()
    {
        var g = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Atramedes", p1Deck: Enumerable.Repeat("CS2_189", 15));
        g.Process(EndTurnTask.Any(g.Player1));
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        g.Process(HeroPowerTask.Any(g.Player2)); // Echolocate equips Dragonteeth (0/6)
        Check(g.Player2.Hero.Weapon?.Card.Id == "BRMA16_5" && g.Player2.Hero.Weapon.AttackDamage == 0,
            "Atramedes Echolocate equips 0/6 Dragonteeth");
        g.Process(EndTurnTask.Any(g.Player2));
        g.Player1.BaseMana = 10;
        g.Player1.UsedMana = 0;
        var card1 = Entity.FromCard(g.Player1, Cards.FromId("CS2_182"));
        Generic.AddHandPhase(g.Player1, card1);
        g.Process(PlayCardTask.Any(g.Player1, card1));
        Check(g.Player2.Hero.Weapon.AttackDamage == 1, "Dragonteeth gains +1 Attack when opponent plays a card");
        g.Process(EndTurnTask.Any(g.Player1));
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        var tron = (Minion)Entity.FromCard(g.Player2, Cards.FromId("BRMA14_3"));
        Generic.SummonEntry(g, tron, 0, g.Player2.Hero);
        var breath = Entity.FromCard(g.Player2, Cards.FromId("BRMA16_3"));
        Generic.AddHandPhase(g.Player2, breath);
        g.Process(PlayCardTask.Any(g.Player2, breath, tron));
        Check(tron.Damage == 5 && g.Player2.Hero.Weapon.AttackDamage == 4,
            "Sonic Breath scales with Spell Damage and adds three weapon Attack");
    }

    private static void NefarianAndVaelastrasz()
    {
        // Nefarian Wild Magic adds an opponent-class spell (Warrior for Dr. Boom).
        var g1 = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Nefarian");
        g1.Process(EndTurnTask.Any(g1.Player1));
        int handBefore = g1.Player2.HandZone.Count;
        g1.Player2.BaseMana = 10;
        g1.Player2.UsedMana = 0;
        g1.Process(HeroPowerTask.Any(g1.Player2));
        Check(g1.Player2.HandZone.Count == handBefore + 1
            && g1.Player2.HandZone.Last().Card.Type == CardType.SPELL
            && g1.Player2.HandZone.Last().Card.Class == CardClass.WARRIOR,
            "Nefarian Wild Magic adds a Warrior spell against Dr. Boom");

        // Vaelastrasz Essence of the Red draws 2 cards for both players.
        var g2 = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Vaelastrasz");
        g2.Process(EndTurnTask.Any(g2.Player1));
        int p1Hand = g2.Player1.HandZone.Count;
        int p2Hand = g2.Player2.HandZone.Count;
        g2.Process(HeroPowerTask.Any(g2.Player2));
        Check(g2.Player1.HandZone.Count == p1Hand + 2 && g2.Player2.HandZone.Count == p2Hand + 2,
            "Vaelastrasz Essence of the Red draws 2 cards for both players");
    }

    private static void RagnarosSulfurasTransition()
    {
        var g = Start("TB_EVILBRM_BoomH", "TB_EVILBRM_Ragnaros01");
        g.Process(EndTurnTask.Any(g.Player1));
        g.Player2.BaseMana = 10;
        g.Player2.UsedMana = 0;
        // Molten Rage summons 5/1 Magma Rager.
        g.Process(HeroPowerTask.Any(g.Player2));
        Check(g.Player2.BoardZone.Any(m => m.Card.Id == "CS2_118"), "Ragnaros Molten Rage summons a 5/1 Magma Rager");

        // Equip Sulfuras (BRMC_94) and destroy it -> Hero Power becomes BRM_027p (DIE, INSECT!).
        new WeaponTask("BRMC_94").Process(g, g.Player2, g.Player2.Hero, null);
        Check(g.Player2.Hero.Weapon?.Card.Id == "BRMC_94", "Ragnaros equips BRMC_94 Sulfuras");
        new DestroyTask(EntityType.WEAPON).Process(g, g.Player2, g.Player2.Hero, null);
        g.DeathProcessingAndAuraUpdate();
        Check(g.Player2.Hero.HeroPower.Card.Id == "BRM_027p", "Sulfuras Deathrattle replaces Hero Power with BRM_027p DIE, INSECT!");
    }
}
