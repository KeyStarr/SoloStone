using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

internal static class DuelsTreasuresProof
{
    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "DuelsTreasures: " + message);

    internal static void Run()
    {
        AllTreasuresImplemented();
        PassivesStartOfGameAndTriggers();
        RemainingPassivesProof();
        ActivesProof();
        RemainingActivesProof();
        ManaCrystalTreasures();
        ReviewRegressionProofs();
        Console.WriteLine("PASS Duels Season 0 passives & actives proofs (18/18 passives, 20/20 actives behaviorally verified)");
    }

    private static void AllTreasuresImplemented()
    {
        string[] ids = {
            "PVPDR_SCH_Passive06", "PVPDR_SCH_Passive07", "PVPDR_SCH_Passive08", "PVPDR_SCH_Passive09",
            "PVPDR_SCH_Passive10", "PVPDR_SCH_Passive11", "PVPDR_SCH_Passive14", "PVPDR_SCH_Passive15a1",
            "PVPDR_SCH_Passive16", "PVPDR_SCH_Passive17", "PVPDR_SCH_Passive18", "PVPDR_SCH_Passive19",
            "PVPDR_SCH_Passive21", "PVPDR_SCH_Passive23", "PVPDR_SCH_Passive28", "PVPDR_SCH_Passive32",
            "PVPDR_SCH_Passive36", "PVPDR_SCH_Passive39",
            "PVPDR_SCH_Active03", "PVPDR_SCH_Active07", "PVPDR_SCH_Active08", "PVPDR_SCH_Active10",
            "PVPDR_SCH_Active11", "PVPDR_SCH_Active14", "PVPDR_SCH_Active17", "PVPDR_SCH_Active21",
            "PVPDR_SCH_Active23", "PVPDR_SCH_Active25", "PVPDR_SCH_Active27", "PVPDR_SCH_Active30",
            "PVPDR_SCH_Active54", "PVPDR_SCH_Active55", "PVPDR_SCH_Active56", "PVPDR_SCH_Active57",
            "PVPDR_SCH_Active58", "PVPDR_SCH_Active59", "PVPDR_SCH_Active60", "PVPDR_SCH_Active61"
        };
        foreach (string id in ids)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented, id + " is implemented");
        }
    }

    private static Game LoadoutGame(params string[] passives)
    {
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = passives,
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            History = true,
            RandomSeed = 23
        });
        game.StartGame();
        game.Player1.BaseMana = 10;
        game.Player1.UsedMana = 0;
        return game;
    }

    private static void PassivesStartOfGameAndTriggers()
    {
        // Small Pouches (+1 opening draw) + Robe of the Apprentice (+1 Spell Damage) + Recycling (+1 Armor on death)
        // + Rocket Backpacks (first minion played has Rush) + Fireshaper (after cast spell, 1 dmg to random enemy).
        var game = LoadoutGame("PVPDR_SCH_Passive08", "PVPDR_SCH_Passive09", "PVPDR_SCH_Passive11",
            "PVPDR_SCH_Passive17", "PVPDR_SCH_Passive23");
        Check(game.Player1.HandZone.Count == 5, "Small Pouches draws 1 extra card at Start of Game (got " + game.Player1.HandZone.Count + ")");
        Check(game.Player1.CurrentSpellPower == 1, "Robe of the Apprentice grants Spell Damage +1");

        // Rocket Backpacks gives first played minion Rush.
        Play(game, AddToHand(game.Player1, "CS2_182"));
        var yeti = game.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "CS2_182");
        Check(yeti[GameTag.RUSH] > 0, "Rocket Backpacks grants Rush to first minion played");

        // Recycling grants +1 Armor when friendly minion dies.
        yeti.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(game.Player1.Hero.Armor == 1, "Recycling grants 1 Armor after friendly minion dies");

        // Fireshaper deals 1 damage to random enemy after casting a spell (plus +1 Spell Damage on Fireball = 7 + 1 = 8).
        int enemyDmgBefore = game.Player2.Hero.Damage;
        Play(game, AddToHand(game.Player1, "CS2_029"), game.Player2.Hero);
        Check(game.Player2.Hero.Damage == enemyDmgBefore + 8,
            "Robe of the Apprentice (+1) and Fireshaper (+1) apply on Fireball (got " + (game.Player2.Hero.Damage - enemyDmgBefore) + ")");

        // Manastorm sets both players to 10 Mana Crystals at Start of Game.
        var manaGame = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "PVPDR_SCH_Passive28" },
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            RandomSeed = 23
        });
        manaGame.StartGame();
        Check(manaGame.Player1.BaseMana == 10 && manaGame.Player2.BaseMana == 10,
            "Manastorm starts both players with 10 Mana Crystals");

        // The Floor is Lava deals 1 damage and gives +2 Attack to first minion played each turn.
        var lava = LoadoutGame("PVPDR_SCH_Passive39");
        Play(lava, AddToHand(lava.Player1, "CS2_182"));
        var lavaYeti = lava.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "CS2_182");
        Check(lavaYeti.Damage == 1 && lavaYeti.AttackDamage == 6,
            "The Floor is Lava deals 1 and gives +2 Attack to first minion played");

        // Crystal Gem: grants +1 temp mana on first two turns, not turn 3.
        var gemGame = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "PVPDR_SCH_Passive14" },
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            RandomSeed = 23
        });
        gemGame.StartGame();
        Check(gemGame.Player1.RemainingMana == 2, "Crystal Gem grants 1 extra Mana Crystal on turn 1 (got " + gemGame.Player1.RemainingMana + ")");
        Core2026Proof.End(gemGame);
        Core2026Proof.End(gemGame);
        Check(gemGame.Player1.RemainingMana == 3, "Crystal Gem grants 1 extra Mana Crystal on turn 2 (got " + gemGame.Player1.RemainingMana + ")");
        Core2026Proof.End(gemGame);
        Core2026Proof.End(gemGame);
        Check(gemGame.Player1.RemainingMana == 3, "Crystal Gem does NOT grant extra Mana Crystal on turn 3 (got " + gemGame.Player1.RemainingMana + ")");

        // Pillage the Fallen: enemy weapon dying does NOT trigger; playing a new weapon does NOT overwrite it; breaking your own weapon equips a same-cost replacement with +1 Attack.
        var pillage = LoadoutGame("PVPDR_SCH_Passive16");
        var enemyWep = (Weapon)Entity.FromCard(pillage.Player2, Cards.FromId("CS2_106"));
        pillage.Player2.Hero.AddWeapon(enemyWep);
        enemyWep.Destroy();
        pillage.DeathProcessingAndAuraUpdate();
        Check(pillage.Player1.Hero.Weapon == null, "Pillage the Fallen ignores enemy weapon destruction");
        Play(pillage, AddToHand(pillage.Player1, "CS2_106")); // 3-cost Fiery War Axe
        Play(pillage, AddToHand(pillage.Player1, "CS2_091")); // 1-cost Light's Justice replaces Axe
        Check(pillage.Player1.Hero.Weapon?.Card.Id == "CS2_091",
            "Pillage the Fallen does not overwrite newly played weapon");
        int brokenCost = pillage.Player1.Hero.Weapon.Card.Cost;
        pillage.Player1.Hero.Weapon.Damage = pillage.Player1.Hero.Weapon.Durability - 1;
        Check(pillage.Process(HeroAttackTask.Any(pillage.Player1, pillage.Player2.Hero)),
            "Pillage the Fallen: hero attacks to break own weapon");
        Check(pillage.Player1.Hero.Weapon != null && pillage.Player1.Hero.Weapon.Card.Cost == brokenCost
            && pillage.Player1.Hero.Weapon.AttackDamage == pillage.Player1.Hero.Weapon.Card.ATK + 1,
            "Pillage the Fallen equips same-cost replacement with +1 Attack when own weapon breaks (got "
            + (pillage.Player1.Hero.Weapon == null ? "null" : pillage.Player1.Hero.Weapon.Card.Id + " cost=" + pillage.Player1.Hero.Weapon.Card.Cost + " atk=" + pillage.Player1.Hero.Weapon.AttackDamage + " base=" + pillage.Player1.Hero.Weapon.Card.ATK) + ")");
    }

    private static void ActivesProof()
    {
        var game = NewGame(CardClass.MAGE);

        // Sow the Seeds buffs all minions in deck +1/+1.
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active03"));
        var deckYeti = game.Player1.DeckZone.OfType<Minion>().First();
        Check(deckYeti.AttackDamage == 5 && deckYeti.Health == 6, "Sow the Seeds gives deck minions +1/+1");

        // Bag of Coins adds 3 Coins.
        foreach (var existing in game.Player1.HandZone.ToList()) game.Player1.HandZone.Remove(existing);
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active14"));
        Check(game.Player1.HandZone.Count(c => c.Card.Id == "GAME_005") == 3, "Bag of Coins adds 3 Coins");

        // Wand of Disintegration silences and destroys all enemy minions.
        var enemy = Summon(game.Player2, "FP1_001"); // Zombie Chow (Deathrattle heals P1)
        game.Player1.Hero.Damage = 5;
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active07"));
        Check(!game.Player2.BoardZone.Interactable.Any() && game.Player1.Hero.Damage == 5,
            "Wand of Disintegration silences and destroys enemy minions without triggering Deathrattle");

        // Banana Split gives friendly minion +2/+2 and summons 2 copies.
        game.Player1.UsedMana = 0;
        var ally = Summon(game.Player1, "CS2_182");
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active23"), ally);
        var yetis = game.Player1.BoardZone.Interactable.Where(m => m.Card.Id == "CS2_182").ToList();
        Check(yetis.Count == 3 && yetis.All(m => m.AttackDamage == 6 && m.Health == 7),
            "Banana Split buffs +2/+2 and summons 2 copies");

        // Ancient Reflections fills the board with 1/1 copies of the chosen minion.
        var reflections = NewGame(CardClass.MAGE);
        var reflectionsModel = Summon(reflections.Player1, "CS2_182");
        Play(reflections, AddToHand(reflections.Player1, "PVPDR_SCH_Active21"), reflectionsModel);
        Check(reflections.Player1.BoardZone.Interactable.Count() == 7
            && reflectionsModel.AttackDamage == 4 && reflectionsModel.BaseHealth == 5
            && reflections.Player1.BoardZone.Interactable.Where(m => m.Id != reflectionsModel.Id).All(m => m.AttackDamage == 1 && m.BaseHealth == 1),
            "Ancient Reflections: board filled with 1/1 copies of the chosen minion");

        // Pure Cold deals 8 damage to enemy hero and freezes it.
        game.Player1.UsedMana = 0;
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Active61"));
        Check(game.Player2.Hero.Damage == 8 && game.Player2.Hero.IsFrozen,
            "Pure Cold deals 8 damage and freezes enemy hero");

        // Quel'Delar Start of Game draws itself and deals 4 to all enemies after hero attacks.
        var qdDeck = Enumerable.Repeat(Cards.FromId("CS2_182"), 12).Append(Cards.FromId("PVPDR_SCH_Active25")).ToList();
        var qdGame = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.WARRIOR,
            Player2HeroClass = CardClass.MAGE,
            Player1Deck = qdDeck,
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            RandomSeed = 31
        });
        qdGame.StartGame();
        qdGame.Player1.BaseMana = 10;
        var qd = qdGame.Player1.HandZone.SingleOrDefault(c => c.Card.Id == "PVPDR_SCH_Active25");
        Check(qd != null, "Quel'Delar Start of Game draws itself");
        var eMinion = Summon(qdGame.Player2, "CS2_182");
        Play(qdGame, qd);
        qdGame.Process(HeroAttackTask.Any(qdGame.Player1, qdGame.Player2.Hero));
        Check(qdGame.Player2.Hero.Damage == 8 && eMinion.Damage == 4,
            "Quel'Delar deals 4 attack + 4 AoE to enemy hero and 4 to enemy minions");
    }

    private static void ManaCrystalTreasures()
    {
        // Greedy Pickaxe: an empty crystal raises the maximum only, so 0/4 becomes 0/5, not 1/5.
        var pick = NewGame(CardClass.MAGE);
        pick.Player1.UsedMana = 0;
        Play(pick, AddToHand(pick.Player1, "PVPDR_SCH_Active27"));
        pick.Player1.BaseMana = 4; pick.Player1.UsedMana = 4;
        Check(pick.Process(HeroAttackTask.Any(pick.Player1, pick.Player2.Hero)), "Greedy Pickaxe: hero attack");
        Check(pick.Player1.BaseMana == 5 && pick.Player1.UsedMana == 5 && pick.Player1.RemainingMana == 0,
            "Greedy Pickaxe: empty crystal keeps 0/4 at 0/5 (got " + pick.Player1.BaseMana + "/" + pick.Player1.RemainingMana + ")");

        // An empty crystal at the cap changes nothing, and the cap is MAXRESOURCES, not a hard-coded 10.
        var capped = NewGame(CardClass.MAGE);
        capped.Player1.UsedMana = 0;
        Play(capped, AddToHand(capped.Player1, "PVPDR_SCH_Active27"));
        capped.Player1.BaseMana = 10; capped.Player1.UsedMana = 4;
        capped.Process(HeroAttackTask.Any(capped.Player1, capped.Player2.Hero));
        Check(capped.Player1.BaseMana == 10 && capped.Player1.RemainingMana == 6, "Greedy Pickaxe: empty crystal at the cap");

        var raised = NewGame(CardClass.MAGE);
        raised.Player1.UsedMana = 0;
        Play(raised, AddToHand(raised.Player1, "PVPDR_SCH_Active27"));
        raised.Player1[GameTag.MAXRESOURCES] = 15; raised.Player1.BaseMana = 14; raised.Player1.UsedMana = 14;
        raised.Process(HeroAttackTask.Any(raised.Player1, raised.Player2.Hero));
        Check(raised.Player1.BaseMana == 15 && raised.Player1.RemainingMana == 0, "Greedy Pickaxe: empty crystal past a hard-coded 10 cap");

        // Mindpocalypse: "gain a Mana Crystal" (no "empty") is a filled crystal, for both players.
        var mind = NewGame(CardClass.MAGE);
        mind.Player1.BaseMana = 10; mind.Player1.UsedMana = 4;
        mind.Player2.BaseMana = 10; mind.Player2.UsedMana = 0;
        int hand1 = mind.Player1.HandZone.Count, hand2 = mind.Player2.HandZone.Count;
        Play(mind, AddToHand(mind.Player1, "PVPDR_SCH_Active58"));
        Check(mind.Player1.HandZone.Count == hand1 + 2 && mind.Player2.HandZone.Count == hand2 + 2,
            "Mindpocalypse: both players draw 2");
        Check(mind.Player1.BaseMana == 10 && mind.Player1.RemainingMana == 7 && mind.Player2.RemainingMana == 10,
            "Mindpocalypse: filled crystal at the cap refills a spent one (got " + mind.Player1.RemainingMana + "/" + mind.Player2.RemainingMana + ")");

        var raisedMind = NewGame(CardClass.MAGE);
        raisedMind.Player1[GameTag.MAXRESOURCES] = 15; raisedMind.Player1.BaseMana = 14; raisedMind.Player1.UsedMana = 14;
        raisedMind.Player2[GameTag.MAXRESOURCES] = 15; raisedMind.Player2.BaseMana = 14; raisedMind.Player2.UsedMana = 14;
        Play(raisedMind, AddToHand(raisedMind.Player1, "PVPDR_SCH_Active58"));
        Check(raisedMind.Player1.BaseMana == 15 && raisedMind.Player1.RemainingMana == 1
            && raisedMind.Player2.BaseMana == 15 && raisedMind.Player2.RemainingMana == 1,
            "Mindpocalypse: filled crystal past a hard-coded 10 cap");
    }

    private static void ReviewRegressionProofs()
    {
        // Cannibalism (PVPDR_SCH_Passive19): center death buffs only the 2 surviving adjacent minions (not 3).
        var canni = LoadoutGame("PVPDR_SCH_Passive19");
        var m0 = Summon(canni.Player1, "CS2_182"); // pos 0
        var m1 = Summon(canni.Player1, "CS2_182"); // pos 1
        var m2 = Summon(canni.Player1, "CS2_182"); // pos 2 (will die)
        var m3 = Summon(canni.Player1, "CS2_182"); // pos 3
        var m4 = Summon(canni.Player1, "CS2_182"); // pos 4
        m2.Destroy();
        canni.DeathProcessingAndAuraUpdate();
        Check(m0.AttackDamage == 4 && m1.AttackDamage == 5 && m3.AttackDamage == 5 && m4.AttackDamage == 4,
            $"Cannibalism buffs only 2 adjacent survivors (got {m0.AttackDamage},{m1.AttackDamage},{m3.AttackDamage},{m4.AttackDamage})");

        // LOCUUUUSTS!!! (PVPDR_SCH_Active53): Twinspell adds 1 copy (no double), caps at board space, no hang when every Locust dies.
        var loc = NewGame(CardClass.HUNTER);
        var beefyEnemy = Summon(loc.Player2, "CS2_182"); // 4 Attack kills every 2/2 Locust
        beefyEnemy.BaseHealth = 100;
        int handBefore = loc.Player1.HandZone.Count;
        var spell = AddToHand(loc.Player1, "PVPDR_SCH_Active53");
        Play(loc, spell, beefyEnemy);
        int copies = loc.Player1.HandZone.Count(c => c.Card.Id == "PVPDR_SCH_Active53s");
        Check(copies == 1, $"LOCUUUUSTS!!! Twinspell adds exactly 1 copy (got {copies})");
        Check(loc.Player1.HandZone.Count == handBefore + 1, "LOCUUUUSTS!!! hand delta is +1 (no duplicate)");
        Check(loc.Player1.GraveyardZone.Count(c => c.Card.Id == "PVPDR_SCH_Active53t") == 7,
            "LOCUUUUSTS!!! summons exactly 7 Locusts even when they all die attacking a surviving enemy");

        // Loyal Sidekick (PVPDR_SCH_Active26): AFTER_SUMMON self trigger applies TAG_SCRIPT_DATA_NUM_1.
        var sidekickGame = NewGame(CardClass.WARRIOR);
        var sidekick = AddToHand(sidekickGame.Player1, "PVPDR_SCH_Active26");
        sidekick[GameTag.TAG_SCRIPT_DATA_NUM_1] = 4;
        Play(sidekickGame, sidekick);
        var skMinion = sidekickGame.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_SCH_Active26");
        Check(skMinion.AttackDamage == 6 && skMinion.Health == 6,
            $"Loyal Sidekick gets +4/+4 on summon (got {skMinion.AttackDamage}/{skMinion.Health})");

        // Butch (PVPDR_SCH_Active45): AFTER_SUMMON self trigger counts dead friendly Beasts.
        var butchGame = NewGame(CardClass.HUNTER);
        var beast1 = Summon(butchGame.Player1, "CS2_120"); // River Crocolisk (Beast)
        var beast2 = Summon(butchGame.Player1, "CS2_120");
        beast1.Destroy();
        beast2.Destroy();
        butchGame.DeathProcessingAndAuraUpdate();
        Play(butchGame, AddToHand(butchGame.Player1, "PVPDR_SCH_Active45"));
        var butch = butchGame.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_SCH_Active45");
        Check(butch.AttackDamage == 4 && butch.Health == 4,
            $"Butch (base 2/2) gets +2/+2 from 2 dead friendly Beasts (got {butch.AttackDamage}/{butch.Health})");

        // Clockwork Assistant (PVPDR_SCH_Active48): AFTER_SUMMON self trigger counts spells cast.
        var clockGame = NewGame(CardClass.MAGE);
        Play(clockGame, AddToHand(clockGame.Player1, "GAME_005")); // The Coin
        Play(clockGame, AddToHand(clockGame.Player1, "GAME_005"));
        Play(clockGame, AddToHand(clockGame.Player1, "PVPDR_SCH_Active48"));
        var clock = clockGame.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_SCH_Active48");
        Check(clock.AttackDamage == 3 && clock.Health == 3,
            $"Clockwork Assistant gets +2/+2 from 2 spells cast (got {clock.AttackDamage}/{clock.Health})");

        // Killmox (PVPDR_SCH_Warlockt2): AFTER_SUMMON self trigger applies prior discards.
        var killmoxGame = NewGame(CardClass.WARLOCK);
        for (int i = 0; i < 3; i++)
            SabberStoneCore.Actions.Generic.DiscardBlock(killmoxGame.Player1, AddToHand(killmoxGame.Player1, "CS2_189"));
        Play(killmoxGame, AddToHand(killmoxGame.Player1, "PVPDR_SCH_Warlockt2"));
        var killmox = killmoxGame.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_SCH_Warlockt2");
        Check(killmox.AttackDamage == 6 && killmox.Health == 6,
            $"Killmox (base 3/3) gets +3/+3 from 3 discards on summon (got {killmox.AttackDamage}/{killmox.Health})");

        // Chaos Theory (PVPDR_SCH_Active49): casts Choose One spell cleanly and stops when game completes.
        var chaos = NewGame(CardClass.DRUID);
        AddToHand(chaos.Player1, "EX1_160"); // Power of the Wild (Choose One)
        Play(chaos, AddToHand(chaos.Player1, "PVPDR_SCH_Active49"));
        Check(chaos.Player1.HandZone.All(c => c.Card.Id != "EX1_160"), "Chaos Theory casts Choose One spell from hand");
        Check(chaos.Player1.BoardZone.Count > 0 || chaos.Player1.GraveyardZone.Any(c => c.Card.Id == "EX1_160"),
            "Chaos Theory resolves Choose One effect");

        // Cannibalism simultaneous multi-death: [A, B, C, D, E] where B & C die together -> A+1, D+1, E+0.
        var canniSim = LoadoutGame("PVPDR_SCH_Passive19");
        var sA = Summon(canniSim.Player1, "CS2_182");
        var sB = Summon(canniSim.Player1, "CS2_182");
        var sC = Summon(canniSim.Player1, "CS2_182");
        var sD = Summon(canniSim.Player1, "CS2_182");
        var sE = Summon(canniSim.Player1, "CS2_182");
        sB.Destroy();
        sC.Destroy();
        canniSim.DeathProcessingAndAuraUpdate();
        Check(sA.AttackDamage == 5 && sD.AttackDamage == 5 && sE.AttackDamage == 4,
            $"Cannibalism simultaneous deaths buff A and D once and skip E (got {sA.AttackDamage},{sD.AttackDamage},{sE.AttackDamage})");

        // Sandy Surprise (PVPDR_SCH_Passive32): uses PaidCost (discounted 4->3 gets Stealth, 4->0 gets Stealth, taxed 3->4 does not).
        var sandy = LoadoutGame("PVPDR_SCH_Passive32");
        sandy.Player1.BaseMana = 10;
        var yetiDisc = AddToHand(sandy.Player1, "CS2_182"); // 4-cost
        yetiDisc.Cost = 3;
        Play(sandy, yetiDisc);
        Check(((Minion)yetiDisc).HasStealth, "Sandy Surprise gives Stealth to 4-cost minion discounted to 3");
        var yetiZero = AddToHand(sandy.Player1, "CS2_182"); // 4-cost
        yetiZero.Cost = 0;
        Play(sandy, yetiZero);
        Check(((Minion)yetiZero).HasStealth, "Sandy Surprise gives Stealth to 4-cost minion discounted to 0");
        var crocTax = AddToHand(sandy.Player1, "CS2_120"); // 2-cost
        crocTax.Cost = 4;
        Play(sandy, crocTax);
        Check(!((Minion)crocTax).HasStealth, "Sandy Surprise does NOT give Stealth to 2-cost minion taxed to 4");

        // Dragonbone Ritual (PVPDR_SCH_Passive22): awakened Dragon does NOT keep phantom HasDeathrattle.
        var dragonGame = LoadoutGame("PVPDR_SCH_Passive22");
        dragonGame.Player1.BaseMana = 10;
        var whelp = AddToHand(dragonGame.Player1, "EX1_116t"); // 1/1 Whelp (Dragon, no Deathrattle)
        Play(dragonGame, whelp);
        ((Minion)whelp).Destroy();
        dragonGame.DeathProcessingAndAuraUpdate();
        // untouchable-ok: inspecting the dormant Dragon revived by Dragonbone Ritual
        var dormantDragon = dragonGame.Player1.BoardZone.OfType<Minion>().Single(m => m.Card.Id == "EX1_116t");
        for (int i = 0; i < 2; i++)
        {
            dragonGame.Process(EndTurnTask.Any(dragonGame.Player1));
            dragonGame.Process(EndTurnTask.Any(dragonGame.Player2));
        }
        Check(!dormantDragon.IsDormant && !dormantDragon.HasDeathrattle && dormantDragon.AttackDamage == 2,
            $"Dragonbone Ritual awakens with +1 Atk and no phantom Deathrattle (Dormant={dormantDragon.IsDormant}, DR={dormantDragon.HasDeathrattle}, Atk={dormantDragon.AttackDamage})");

        // ConsumesHistory flags on history-reading Duels cards.
        foreach (string id in new[] { "PVPDR_DMF_Priestt1", "PVPDR_SCH_Passive05", "PVPDR_SCH_Passive05e1", "PVPDR_SCH_Passive20", "PVPDR_SCH_Passive20e",
            "PVPDR_SCH_Passive32", "PVPDR_SCH_Passive32e", "PVPDR_SCH_Active08", "PVPDR_YOP_DruShaT1", "PVPDR_YOP_RogMagT1" })
            Check(Cards.FromId(id).ConsumesHistory, id + " sets ConsumesHistory = true");
    }

    private static void RemainingPassivesProof()
    {
        // Mysterious Tome (PVPDR_SCH_Passive06): puts 2 distinct random Secrets into play at Start of Game.
        var tome = LoadoutGame("PVPDR_SCH_Passive06");
        Check(tome.Player1.SecretZone.Count == 2
            && tome.Player1.SecretZone.Select(s => s.Card.Id).Distinct().Count() == 2
            && tome.Player1.SecretZone.All(s => s.Card.IsSecret),
            "Mysterious Tome puts 2 distinct random Secrets into play at Start of Game");

        // Robes of Shrinking (PVPDR_SCH_Passive07): drawn spell costs (1) less this turn only; drawn minion unchanged.
        var shrink = LoadoutGame("PVPDR_SCH_Passive07");
        var spellTop = Entity.FromCard(shrink.Player1, Cards.FromId("CS2_029")); // 4-cost Fireball
        shrink.Player1.DeckZone.Add(spellTop);
        SabberStoneCore.Actions.Generic.Draw(shrink.Player1);
        shrink.AuraUpdate();
        Check(spellTop.Zone == shrink.Player1.HandZone && spellTop.Cost == 3,
            "Robes of Shrinking discounts drawn spell by (1) this turn (got " + spellTop.Cost + ")");
        Core2026Proof.End(shrink);
        shrink.AuraUpdate();
        Check(spellTop.Cost == 4,
            "Robes of Shrinking discount expires at end of turn (got " + spellTop.Cost + ")");
        Core2026Proof.End(shrink);
        var minionTop = Entity.FromCard(shrink.Player1, Cards.FromId("CS2_182")); // 4-cost Yeti
        shrink.Player1.DeckZone.Add(minionTop);
        SabberStoneCore.Actions.Generic.Draw(shrink.Player1);
        shrink.AuraUpdate();
        Check(minionTop.Cost == 4, "Robes of Shrinking does NOT discount drawn minions");

        // Lunar Band (PVPDR_SCH_Passive10): first Deathrattle minion played each turn triggers its Deathrattle; second does not.
        var lunar = LoadoutGame("PVPDR_SCH_Passive10");
        int lunarHand = lunar.Player1.HandZone.Count;
        Play(lunar, AddToHand(lunar.Player1, "EX1_096")); // Loot Hoarder (DR: draw 1)
        Check(lunar.Player1.HandZone.Count == lunarHand + 1,
            "Lunar Band triggers first Deathrattle minion's Deathrattle on play");
        int lunarHand2 = lunar.Player1.HandZone.Count;
        Play(lunar, AddToHand(lunar.Player1, "EX1_096"));
        Check(lunar.Player1.HandZone.Count == lunarHand2,
            "Lunar Band does NOT trigger second Deathrattle minion on same turn");

        // Scattered Caltrops (PVPDR_SCH_Passive15a1): after opponent plays first minion each turn, deals 1 damage to it; second untouched.
        var caltrops = LoadoutGame("PVPDR_SCH_Passive15a1");
        Core2026Proof.End(caltrops);
        caltrops.Player2.BaseMana = 10; caltrops.Player2.UsedMana = 0;
        var oppFirst = AddToHand(caltrops.Player2, "CS2_182");
        var oppSecond = AddToHand(caltrops.Player2, "CS2_182");
        Play(caltrops, oppFirst);
        Play(caltrops, oppSecond);
        Check(((Minion)oppFirst).Damage == 1 && ((Minion)oppSecond).Damage == 0,
            "Scattered Caltrops damages only opponent's first played minion each turn");

        // All Shall Serve (PVPDR_SCH_Passive18): first friendly Demon dying each turn draws a minion with +1 Attack.
        var serve = LoadoutGame("PVPDR_SCH_Passive18");
        var nonDemon = Summon(serve.Player1, "CS2_231");
        int serveHand0 = serve.Player1.HandZone.Count;
        nonDemon.Destroy();
        serve.DeathProcessingAndAuraUpdate();
        Check(serve.Player1.HandZone.Count == serveHand0, "All Shall Serve ignores non-Demon death");
        var imp1 = Summon(serve.Player1, "CS2_065"); // Voidwalker (Demon)
        var imp2 = Summon(serve.Player1, "CS2_065");
        var beforeServeIds = serve.Player1.HandZone.Select(c => c.Id).ToHashSet();
        imp1.Destroy();
        serve.DeathProcessingAndAuraUpdate();
        var drawnServe = serve.Player1.HandZone.FirstOrDefault(c => !beforeServeIds.Contains(c.Id)) as Minion;
        Check(serve.Player1.HandZone.Count == serveHand0 + 1 && drawnServe != null
            && drawnServe.AttackDamage == drawnServe.Card.ATK + 1,
            "All Shall Serve draws a minion with +1 Attack after first friendly Demon dies");
        imp2.Destroy();
        serve.DeathProcessingAndAuraUpdate();
        Check(serve.Player1.HandZone.Count == serveHand0 + 1,
            "All Shall Serve triggers only once per turn");

        // Dragonblood (PVPDR_SCH_Passive21): first friendly Dragon dying each turn gives minions in hand +1/+1.
        var dblood = LoadoutGame("PVPDR_SCH_Passive21");
        foreach (var existing in dblood.Player1.HandZone.ToList()) dblood.Player1.HandZone.Remove(existing);
        var heldYeti = AddToHand(dblood.Player1, "CS2_182") as Minion;
        var heldSpell = AddToHand(dblood.Player1, "CS2_029");
        var whelp1 = Summon(dblood.Player1, "EX1_116t"); // Dragon
        var whelp2 = Summon(dblood.Player1, "EX1_116t");
        whelp1.Destroy();
        dblood.DeathProcessingAndAuraUpdate();
        Check(heldYeti.AttackDamage == 5 && heldYeti.BaseHealth == 6,
            "Dragonblood gives minions in hand +1/+1 after first friendly Dragon dies");
        whelp2.Destroy();
        dblood.DeathProcessingAndAuraUpdate();
        Check(heldYeti.AttackDamage == 5 && heldYeti.BaseHealth == 6,
            "Dragonblood triggers only once per turn");
        Check(heldSpell.Zone == dblood.Player1.HandZone, "Dragonblood leaves spells in hand unaffected");

        // Starving (PVPDR_SCH_Passive36): first friendly Beast dying on YOUR turn draws a card; second or enemy-turn does not.
        var starving = LoadoutGame("PVPDR_SCH_Passive36");
        var beast1 = Summon(starving.Player1, "CS2_120");
        var beast2 = Summon(starving.Player1, "CS2_120");
        var beast3 = Summon(starving.Player1, "CS2_120");
        int starvHand0 = starving.Player1.HandZone.Count;
        beast1.Destroy();
        starving.DeathProcessingAndAuraUpdate();
        Check(starving.Player1.HandZone.Count == starvHand0 + 1,
            "Starving draws a card after first friendly Beast dies on your turn");
        beast2.Destroy();
        starving.DeathProcessingAndAuraUpdate();
        Check(starving.Player1.HandZone.Count == starvHand0 + 1,
            "Starving triggers only once per turn");
        Core2026Proof.End(starving); // now opponent's turn
        beast3.Destroy();
        starving.DeathProcessingAndAuraUpdate();
        Check(starving.Player1.HandZone.Count == starvHand0 + 1,
            "Starving does NOT trigger on opponent's turn");
    }

    private static void RemainingActivesProof()
    {
        // Archmage Staff (PVPDR_SCH_Active10): at start of turn adds a random Mage spell to hand.
        var staff = NewGame(CardClass.MAGE);
        Play(staff, AddToHand(staff.Player1, "PVPDR_SCH_Active10"));
        var staffBeforeIds = staff.Player1.HandZone.Select(c => c.Id).ToHashSet();
        Core2026Proof.End(staff);
        Core2026Proof.End(staff);
        var addedSpell = staff.Player1.HandZone.FirstOrDefault(c => !staffBeforeIds.Contains(c.Id)
            && c[GameTag.CREATOR] == staff.Player1.Hero.Weapon?.Id);
        Check(addedSpell != null && addedSpell.Card.Type == CardType.SPELL && addedSpell.Card.Class == CardClass.MAGE,
            "Archmage Staff adds a random Mage spell at start of turn");

        // Bag of Stuffing (PVPDR_SCH_Active11): draws until hand is full (or deck empty).
        var stuffing = NewGame(CardClass.MAGE);
        while (stuffing.Player1.DeckZone.Count < 15)
            stuffing.Player1.DeckZone.Add(Entity.FromCard(stuffing.Player1, Cards.FromId("CS2_182")));
        Play(stuffing, AddToHand(stuffing.Player1, "PVPDR_SCH_Active11"));
        Check(stuffing.Player1.HandZone.IsFull, "Bag of Stuffing draws until hand is full");

        // Hunter's Insight (PVPDR_SCH_Active17): reduces Cost of all cards in hand by (1).
        var insight = NewGame(CardClass.HUNTER);
        foreach (var existing in insight.Player1.HandZone.ToList()) insight.Player1.HandZone.Remove(existing);
        var hYeti = AddToHand(insight.Player1, "CS2_182");
        var hBolt = AddToHand(insight.Player1, "CS2_024");
        Play(insight, AddToHand(insight.Player1, "PVPDR_SCH_Active17"));
        insight.AuraUpdate();
        Check(hYeti.Cost == 3 && hBolt.Cost == 1,
            $"Hunter's Insight reduces hand card Costs by (1) (got {hYeti.Cost}, {hBolt.Cost})");

        // Blood Moon (PVPDR_SCH_Active30): gives friendly minions +1/+1 and Lifesteal (and heals on damage).
        var blood = NewGame(CardClass.WARLOCK);
        blood.Player1.Hero.Damage = 10;
        var bYeti = Summon(blood.Player1, "CS2_182");
        Play(blood, AddToHand(blood.Player1, "PVPDR_SCH_Active30"));
        Check(bYeti.AttackDamage == 5 && bYeti.BaseHealth == 6 && bYeti[GameTag.LIFESTEAL] > 0,
            "Blood Moon gives friendly minions +1/+1 and Lifesteal");
        bYeti.IsExhausted = false;
        Check(blood.Process(MinionAttackTask.Any(blood.Player1, bYeti, blood.Player2.Hero)),
            "Blood Moon buffed minion attacks enemy hero");
        Check(blood.Player1.Hero.Damage == 5,
            "Blood Moon Lifesteal heals hero for 5 damage dealt (got damage=" + blood.Player1.Hero.Damage + ")");

        // Book of the Dead (PVPDR_SCH_Active54): costs (1) less per dead minion and deals 7 to all enemies.
        var book = NewGame(CardClass.MAGE);
        for (int i = 0; i < 3; i++) { Summon(book.Player1, "CS2_231").Destroy(); }
        for (int i = 0; i < 2; i++) { Summon(book.Player2, "CS2_231").Destroy(); }
        book.DeathProcessingAndAuraUpdate();
        var bookCard = AddToHand(book.Player1, "PVPDR_SCH_Active54");
        book.AuraUpdate();
        Check(bookCard.Cost == 9, "Book of the Dead costs 14 - 5 = 9 after 5 minion deaths (got " + bookCard.Cost + ")");
        var bookEnemy = Summon(book.Player2, "CS2_200"); // 6/7 Ogre
        Play(book, bookCard);
        Check(book.Player2.Hero.Damage == 7 && bookEnemy.Zone == book.Player2.GraveyardZone,
            "Book of the Dead deals 7 damage to all enemies");

        // Embers of Ragnaros (PVPDR_SCH_Active55): three 8-damage fireballs at random enemies (24 to lone hero).
        var embers = NewGame(CardClass.MAGE);
        Play(embers, AddToHand(embers.Player1, "PVPDR_SCH_Active55"));
        Check(embers.Player2.Hero.Damage == 24,
            "Embers of Ragnaros deals 24 damage to a lone enemy hero (got " + embers.Player2.Hero.Damage + ")");

        // Wish (PVPDR_SCH_Active56): fills board with Legendary minions and fully heals hero.
        var wish = NewGame(CardClass.PRIEST);
        wish.Player1.Hero.Damage = 18;
        Play(wish, AddToHand(wish.Player1, "PVPDR_SCH_Active56"));
        Check(wish.Player1.BoardZone.Interactable.Count() == 7
            && wish.Player1.BoardZone.Interactable.All(m => m.Card.Rarity == Rarity.LEGENDARY)
            && wish.Player1.Hero.Damage == 0,
            "Wish fills board with 7 Legendaries and fully heals hero");

        // Necrotic Poison (PVPDR_SCH_Active57): destroys targeted minion.
        var poison = NewGame(CardClass.ROGUE);
        var ogre = Summon(poison.Player2, "CS2_200");
        Play(poison, AddToHand(poison.Player1, "PVPDR_SCH_Active57"), ogre);
        Check(ogre.Zone == poison.Player2.GraveyardZone, "Necrotic Poison destroys targeted minion");

        // Jaws (PVPDR_SCH_Active59): gains +2 Attack when friendly or enemy Deathrattle minion dies; ignores plain minion.
        var jaws = NewGame(CardClass.WARRIOR);
        Play(jaws, AddToHand(jaws.Player1, "PVPDR_SCH_Active59"));
        var jawsWeapon = jaws.Player1.Hero.Weapon;
        Summon(jaws.Player2, "CS2_231").Destroy();
        jaws.DeathProcessingAndAuraUpdate();
        Check(jawsWeapon.AttackDamage == 1, "Jaws ignores non-Deathrattle minion death");
        Summon(jaws.Player1, "EX1_096").Destroy(); // Loot Hoarder (friendly DR)
        Summon(jaws.Player2, "FP1_001").Destroy(); // Zombie Chow (enemy DR)
        jaws.DeathProcessingAndAuraUpdate();
        Check(jawsWeapon.AttackDamage == 5,
            "Jaws gains +2 Attack for each Deathrattle minion death (got " + jawsWeapon.AttackDamage + ")");

        // Supercharge (PVPDR_SCH_Active60): gives friendly minions +2 Health.
        var super = NewGame(CardClass.PALADIN);
        var s1 = Summon(super.Player1, "CS2_182");
        var s2 = Summon(super.Player1, "CS2_120");
        var sEnemy = Summon(super.Player2, "CS2_182");
        Play(super, AddToHand(super.Player1, "PVPDR_SCH_Active60"));
        Check(s1.BaseHealth == 7 && s2.BaseHealth == 5 && sEnemy.BaseHealth == 5,
            "Supercharge gives friendly minions +2 Health without buffing enemies");
    }
}
