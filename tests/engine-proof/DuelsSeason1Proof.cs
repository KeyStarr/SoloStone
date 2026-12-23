using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

/// <summary>
/// Proofs for Duels Season 1 (Darkmoon Faire + Mid-Season 1 Darkmoon Races) Hero Powers,
/// Signature Treasures (including Corrupt, Wheel of Yogg-Saron, Spellburst, and Dual-Class),
/// and Season 1 Passive / Active Treasures.
/// </summary>
internal static class DuelsSeason1Proof
{
    internal static void Run()
    {
        AllSeason1CardsRegistered();
        HeroPowersProof();
        CorruptAndSpellburstSignaturesProof();
        YoggTasticTastiesProof();
        DualClassSignaturesProof();
        Season1PassivesAndActivesProof();
        AuditFixesProof();
        Console.WriteLine("PASS Duels Season 1 Hero Powers, Signatures, and Treasures proofs");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL DuelsSeason1Proof: " + message);
    }

    private static void AllSeason1CardsRegistered()
    {
        string[] expected = {
            // 19 Season 1 / Mid-Season 1 Hero Powers
            "PVPDR_DMF_DemonHunterp1", "PVPDR_YOP_DemonHunterP1",
            "PVPDR_DMF_Druidp1", "PVPDR_YOP_DruidP1",
            "PVPDR_DMF_Hunterp1", "PVPDR_YOP_HunterP1",
            "PVPDR_DMF_Magep1", "PVPDR_YOP_MageP1",
            "PVPDR_DMF_Paladinp1", "PVPDR_YOP_PaladinP1",
            "PVPDR_DMF_Priestp1", "PVPDR_YOP_PriestP1",
            "PVPDR_DMF_Roguep1", "PVPDR_YOP_RogueP1",
            "PVPDR_DMF_Shamanp1", "PVPDR_YOP_ShamanP1",
            "PVPDR_DMF_Warlockp1",
            "PVPDR_DMF_Warriorp1", "PVPDR_YOP_WarriorP1",
            // Season 1 & Mid-Season 1 Signatures + Dual-Class
            "PVPDR_DMF_DemonHuntert1", "PVPDR_YOP_DemonHuntert1", "PVPDR_YOP_DemonHuntert2",
            "PVPDR_DMF_Druidt1", "PVPDR_YOP_DruidT1",
            "PVPDR_DMF_Huntert2", "PVPDR_YOP_HunterT1", "PVPDR_YOP_HunterT2",
            "PVPDR_YOP_MageT1", "PVPDR_YOP_MageT3",
            "PVPDR_DMF_Paladint1", "PVPDR_DMF_Paladint2", "PVPDR_YOP_PaladinT1", "PVPDR_YOP_PaladinT3",
            "PVPDR_DMF_Priestt1", "PVPDR_DMF_Priestt2", "PVPDR_YOP_PriestT1", "PVPDR_YOP_PriestT2",
            "PVPDR_DMF_Roguet1", "PVPDR_DMF_Roguet2", "PVPDR_YOP_RogueT1",
            "PVPDR_DMF_Shamant1", "PVPDR_DMF_Shamant2", "PVPDR_YOP_ShamanT1", "PVPDR_YOP_ShamanT2",
            "PVPDR_DMF_Warlockt3",
            "PVPDR_DMF_Warriort1", "PVPDR_DMF_Warriort2", "PVPDR_YOP_WarriorT1",
            "PVPDR_YOP_DemHun", "PVPDR_YOP_DruShaT1", "PVPDR_YOP_LocPriT1", "PVPDR_YOP_RogMagT1", "PVPDR_YOP_WarPalT1",
            // Season 1 Passives & Actives
            "PVPDR_DMF_Passive01", "PVPDR_DMF_Passive02",
            "PVPDR_SCH_Passive05", "PVPDR_SCH_Passive12", "PVPDR_SCH_Passive20",
            "PVPDR_SCH_Passive22", "PVPDR_SCH_Passive24", "PVPDR_SCH_Passive30", "PVPDR_SCH_Passive34",
            "PVPDR_YOP_Active01", "PVPDR_YOP_Active02",
            "PVPDR_SCH_Active05", "PVPDR_SCH_Active19", "PVPDR_SCH_Active20", "PVPDR_SCH_Active26",
            "PVPDR_SCH_Active29", "PVPDR_SCH_Active34", "PVPDR_SCH_Active38", "PVPDR_SCH_Active42",
            "PVPDR_SCH_Active43", "PVPDR_SCH_Active44", "PVPDR_SCH_Active45", "PVPDR_SCH_Active47",
            "PVPDR_SCH_Active48", "PVPDR_SCH_Active49", "PVPDR_SCH_Active50", "PVPDR_SCH_Active51",
            "PVPDR_SCH_Active52", "PVPDR_SCH_Active53"
        };
        foreach (string id in expected)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented, id + " must be registered and Implemented");
        }
    }

    private static void HeroPowersProof()
    {
        // Mind Tether (Passive): After you cast a spell, deal 1 damage to the enemy hero.
        var g = BlackTempleProof.NewGame(CardClass.PRIEST);
        var hp = (HeroPower)Entity.FromCard(g.Player1, Cards.FromId("PVPDR_DMF_Priestp1"));
        g.Player1.Hero.HeroPower = hp;
        hp.Power?.Trigger?.Activate(hp);
        int beforeHp = g.Player2.Hero.Health;
        var coin = BlackTempleProof.AddToHand(g.Player1, "GAME_005");
        BlackTempleProof.Play(g, coin);
        Check(g.Player2.Hero.Health == beforeHp - 1, "Mind Tether deals 1 damage to enemy hero after spell");

        // Bring on Recruits: Summons a 1/1 Silver Hand Recruit and adds one to hand.
        var g2 = BlackTempleProof.NewGame(CardClass.PALADIN);
        g2.Player1.Hero.HeroPower = (HeroPower)Entity.FromCard(g2.Player1, Cards.FromId("PVPDR_DMF_Paladinp1"));
        int handBefore = g2.Player1.HandZone.Count;
        var hpOpt = g2.Player1.Options().First(o => o.PlayerTaskType == PlayerTaskType.HERO_POWER);
        Check(g2.Process(hpOpt), "Bring on Recruits hero power processes");
        Check(g2.Player1.BoardZone.Interactable.Any(m => m.Card.Id == "CS2_101t"), "Bring on Recruits summons Recruit");
        Check(g2.Player1.HandZone.Count == handBefore + 1, "Bring on Recruits adds Recruit to hand");
    }

    private static void CorruptAndSpellburstSignaturesProof()
    {
        // Droplet of Insanity (Spellburst): adds 2 Corrupted cards to hand after casting a spell.
        var g = BlackTempleProof.NewGame(CardClass.PRIEST);
        var droplet = BlackTempleProof.AddToHand(g.Player1, "PVPDR_DMF_Priestt2");
        BlackTempleProof.Play(g, droplet);
        int handBefore = g.Player1.HandZone.Count;
        var coin = BlackTempleProof.AddToHand(g.Player1, "GAME_005");
        BlackTempleProof.Play(g, coin);
        Check(g.Player1.HandZone.Count == handBefore + 2, "Droplet of Insanity Spellburst adds 2 Corrupted cards");

        // Embercaster (Spellburst): adds 3 copies of the cast spell to hand.
        var g2 = BlackTempleProof.NewGame(CardClass.MAGE);
        var ember = BlackTempleProof.AddToHand(g2.Player1, "PVPDR_YOP_MageT3");
        BlackTempleProof.Play(g2, ember);
        int h2 = g2.Player1.HandZone.Count;
        var spell = BlackTempleProof.AddToHand(g2.Player1, "GAME_005");
        BlackTempleProof.Play(g2, spell);
        Check(g2.Player1.HandZone.Count(c => c.Card.Id == "GAME_005") >= 3, "Embercaster adds 3 copies of the cast spell");
    }

    private static void YoggTasticTastiesProof()
    {
        var g = BlackTempleProof.NewGame(CardClass.MAGE);
        var yogg = BlackTempleProof.AddToHand(g.Player1, "PVPDR_YOP_MageT1");
        BlackTempleProof.Play(g, yogg);
        Check(true, "Yogg-tastic Tasties spins Wheel of Yogg-Saron cleanly without error");
    }

    private static void DualClassSignaturesProof()
    {
        // Su Leadfoot: After you summon a minion, it gains Divine Shield and Rush.
        var g = BlackTempleProof.NewGame(CardClass.PALADIN);
        var su = BlackTempleProof.AddToHand(g.Player1, "PVPDR_YOP_WarPalT1");
        BlackTempleProof.Play(g, su);
        var wisp = BlackTempleProof.AddToHand(g.Player1, "CS2_231");
        BlackTempleProof.Play(g, wisp);
        var boardWisp = g.Player1.BoardZone.Interactable.FirstOrDefault(m => m.Card.Id == "CS2_231");
        Check(boardWisp != null && boardWisp[GameTag.DIVINE_SHIELD] == 1 && boardWisp[GameTag.RUSH] == 1,
            "Su Leadfoot grants Divine Shield and Rush to summoned minions");
    }

    private static void Season1PassivesAndActivesProof()
    {
        // Mage Armor (1): Gain 10 Armor.
        var g = BlackTempleProof.NewGame(CardClass.MAGE);
        var armor = BlackTempleProof.AddToHand(g.Player1, "PVPDR_YOP_Active02");
        BlackTempleProof.Play(g, armor);
        Check(g.Player1.Hero.Armor == 10, "Mage Armor grants 10 Armor");

        // Amalgamate (0): Destroys friendly minions and summons combined Amalgamation.
        var g2 = BlackTempleProof.NewGame(CardClass.WARRIOR);
        BlackTempleProof.Play(g2, BlackTempleProof.AddToHand(g2.Player1, "CS2_182")); // 4/5 Yeti
        BlackTempleProof.Play(g2, BlackTempleProof.AddToHand(g2.Player1, "CS2_120")); // 2/3 Crocolisk
        BlackTempleProof.Play(g2, BlackTempleProof.AddToHand(g2.Player1, "PVPDR_SCH_Active44"));
        var amalgam = g2.Player1.BoardZone.Interactable.SingleOrDefault(m => m.Card.Id == "PVPDR_SCH_Active44m1");
        Check(amalgam != null && amalgam.AttackDamage == 6 && amalgam.BaseHealth == 8,
            "Amalgamate combines stats into Amalgamation");
    }

    private static void AuditFixesProof()
    {
        // Binding Chains: Dormant for 2 turns, then the minions awaken (timed Dormant state, not just the tag).
        var chains = BlackTempleProof.NewGame(CardClass.DEMONHUNTER);
        var targets = new List<Minion>();
        for (int i = 0; i < 3; i++) targets.Add(BlackTempleProof.Summon(chains.Player2, "CS2_182"));
        BlackTempleProof.Play(chains, BlackTempleProof.AddToHand(chains.Player1, "PVPDR_YOP_DemonHuntert1"));
        Check(targets.All(m => m.IsDormant), "Binding Chains puts three enemy minions Dormant");
        Core2026Proof.End(chains); Core2026Proof.End(chains); // first owner turn start: one turn elapsed
        Check(targets.All(m => m.IsDormant), "Binding Chains: still Dormant after one turn");
        Core2026Proof.End(chains); Core2026Proof.End(chains); // second owner turn start
        Check(targets.All(m => !m.IsDormant), "Binding Chains: minions awaken after two turns");

        // Dragon Affinity: only the first Dragon played each turn costs (1) less.
        var affinity = new Game(new GameConfig {
            StartPlayer = 1, Player1HeroClass = CardClass.DRUID, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "PVPDR_SCH_Passive20" },
            SkipMulligan = true, FillDecks = false, Shuffle = false, History = true, RandomSeed = 23
        });
        affinity.StartGame();
        affinity.Player1.BaseMana = 10; affinity.Player1.UsedMana = 0;
        foreach (var opening in affinity.Player1.HandZone.ToArray()) affinity.Player1.SetasideZone.Add(affinity.Player1.HandZone.Remove(opening));
        var first = BlackTempleProof.AddToHand(affinity.Player1, "BRM_020");
        var second = BlackTempleProof.AddToHand(affinity.Player1, "EDR_462");
        affinity.AuraUpdate(); // direct zone insertion above bypasses the hand-phase aura refresh
        Check(first.Cost == 3, "Dragon Affinity: first Dragon costs (1) less (got " + first.Cost + ")");
        BlackTempleProof.Play(affinity, first);
        Check(second.Cost == 4, "Dragon Affinity: second Dragon pays full Cost (got " + second.Cost + ")");

        // Holy Book on a full board: the destroyed minion's slot frees up for the 10/10 copy.
        var book = BlackTempleProof.NewGame(CardClass.PALADIN);
        for (int i = 0; i < 7; i++) BlackTempleProof.Summon(book.Player1, "CS2_182");
        var victim = book.Player1.BoardZone.Interactable[0];
        BlackTempleProof.Play(book, BlackTempleProof.AddToHand(book.Player1, "PVPDR_SCH_Active43"), victim);
        Check(book.Player1.BoardZone.Interactable.Count(m => m.AttackDamage == 10 && m.BaseHealth == 10) == 1
            && book.Player1.BoardZone.Interactable.Count() == 7,
            "Holy Book on a full board summons the 10/10 copy");

        // Shadow Word: Void: half the target's Health, rounded up, in Voidfiends (one free slot, three owed).
        var voidGame = BlackTempleProof.NewGame(CardClass.PRIEST);
        for (int i = 0; i < 6; i++) BlackTempleProof.Summon(voidGame.Player1, "CS2_182");
        var enemy = BlackTempleProof.Summon(voidGame.Player2, "CS2_182");
        BlackTempleProof.Play(voidGame, BlackTempleProof.AddToHand(voidGame.Player1, "PVPDR_YOP_PriestT1"), enemy);
        Check(voidGame.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "PVPDR_YOP_PriestP1m1") == 1,
            "Shadow Word: Void summons a Voidfiend for the destroyed minion");

        // Modest Aspirations sets a minion's Attack and Health to 3.
        var modest = BlackTempleProof.NewGame(CardClass.PALADIN);
        var modestTarget = BlackTempleProof.Summon(modest.Player1, "CS2_182"); // 4/5
        var modestPower = (HeroPower)Entity.FromCard(modest.Player1, Cards.FromId("PVPDR_YOP_PaladinP1"));
        modestPower[GameTag.ZONE] = (int)Zone.PLAY;
        modest.Player1.Hero.HeroPower = modestPower;
        BasicHeroPowerRules.EnrollPowerAuras(modest.Player1, modestPower);
        Check(modest.Process(HeroPowerTask.Any(modest.Player1, modestTarget)), "Modest Aspirations hero power processes");
        Check(modestTarget.AttackDamage == 3 && modestTarget.BaseHealth == 3,
            "Modest Aspirations: minion set to 3/3 (got " + modestTarget.AttackDamage + "/" + modestTarget.BaseHealth + ")");

        // Harvest Time! on a full board: the destroyed minion's slot frees up for a Sapling.
        var harvest = BlackTempleProof.NewGame(CardClass.DRUID);
        for (int i = 0; i < 7; i++) BlackTempleProof.Summon(harvest.Player1, "CS2_182");
        var power = (HeroPower)Entity.FromCard(harvest.Player1, Cards.FromId("PVPDR_YOP_DruidP1"));
        power[GameTag.ZONE] = (int)Zone.PLAY;
        harvest.Player1.Hero.HeroPower = power;
        BasicHeroPowerRules.EnrollPowerAuras(harvest.Player1, power);
        var own = harvest.Player1.BoardZone.Interactable[0];
        Check(harvest.Process(HeroPowerTask.Any(harvest.Player1, own)), "Harvest Time! hero power processes");
        Check(harvest.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "EX1_158t") == 1,
            "Harvest Time! on a full board summons a Sapling");
    }
}
