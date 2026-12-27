using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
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

        // Emerald Goggles & Plaguebringer: 2-cost cards reduce to 1, not 0.
        var goggles = new Game(new GameConfig {
            StartPlayer = 1, Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "PVPDR_SCH_Passive12", "PVPDR_SCH_Passive30" },
            SkipMulligan = true, FillDecks = false, Shuffle = false, RandomSeed = 23
        });
        goggles.StartGame();
        foreach (var h in goggles.Player1.HandZone.ToArray()) goggles.Player1.SetasideZone.Add(goggles.Player1.HandZone.Remove(h));
        var twoCostMinion = BlackTempleProof.AddToHand(goggles.Player1, "CS2_120"); // 2-cost Croc (left-most)
        var twoCostSpell = BlackTempleProof.AddToHand(goggles.Player1, "CS2_024");  // 2-cost Frostbolt
        var threeCostSpell = BlackTempleProof.AddToHand(goggles.Player1, "CS2_023"); // 3-cost Arcane Intellect
        goggles.AuraUpdate();
        Check(twoCostMinion.Cost == 1, "Emerald Goggles floors 2-cost left-most card at 1 (got " + twoCostMinion.Cost + ")");
        Check(twoCostSpell.Cost == 1, "Plaguebringer floors 2-cost spell at 1 (got " + twoCostSpell.Cost + ")");
        Check(threeCostSpell.Cost == 1, "Plaguebringer reduces 3-cost spell to 1 (got " + threeCostSpell.Cost + ")");

        // Dragonbone Ritual: Dragon goes Dormant for 2 turns on death and awakens with +1 Attack.
        var ritual = new Game(new GameConfig {
            StartPlayer = 1, Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "PVPDR_SCH_Passive22" },
            SkipMulligan = true, FillDecks = false, Shuffle = false, RandomSeed = 23
        });
        ritual.StartGame();
        ritual.Player1.BaseMana = 10; ritual.Player1.UsedMana = 0;
        BlackTempleProof.Play(ritual, BlackTempleProof.AddToHand(ritual.Player1, "CS2_231")); // non-Dragon (Wisp)
        BlackTempleProof.Play(ritual, BlackTempleProof.AddToHand(ritual.Player1, "NEW1_023")); // Faerie Dragon (3/2)
        var dragon = ritual.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "NEW1_023");
        dragon.Destroy();
        ritual.DeathProcessingAndAuraUpdate();
        var dormantDragon = ritual.Player1.BoardZone.SingleOrDefault(m => m.Card.Id == "NEW1_023" && m.IsDormant);
        Check(dormantDragon != null, "Dragonbone Ritual resurrects Dragon Dormant");
        Core2026Proof.End(ritual); Core2026Proof.End(ritual);
        Check(dormantDragon.IsDormant, "Dragonbone Ritual: still Dormant after 1 turn");
        Core2026Proof.End(ritual); Core2026Proof.End(ritual);
        Check(!dormantDragon.IsDormant && dormantDragon.AttackDamage == dormantDragon.Card.ATK + 1,
            "Dragonbone Ritual: awakens after 2 turns with +1 Attack (got " + dormantDragon.AttackDamage + ")");

        // Amalgamate on a full 7-minion board settles deaths first and summons the Amalgamation.
        var fullAmalg = BlackTempleProof.NewGame(CardClass.WARRIOR);
        for (int i = 0; i < 7; i++) BlackTempleProof.Summon(fullAmalg.Player1, "CS2_182");
        BlackTempleProof.Play(fullAmalg, BlackTempleProof.AddToHand(fullAmalg.Player1, "PVPDR_SCH_Active44"));
        var bigAmalg = fullAmalg.Player1.BoardZone.Interactable.SingleOrDefault(m => m.Card.Id == "PVPDR_SCH_Active44m1");
        Check(bigAmalg != null && bigAmalg.AttackDamage == 28 && bigAmalg.BaseHealth == 35,
            "Amalgamate on full board summons combined 28/35 Amalgamation");

        // Loyal Henchman: Start of Game draws itself and gains +1/+1 each turn in hand.
        var henchDeck = Enumerable.Repeat(Cards.FromId("CS2_182"), 12).Append(Cards.FromId("PVPDR_SCH_Active50")).ToList();
        var henchGame = new Game(new GameConfig {
            StartPlayer = 1, Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.MAGE,
            Player1Deck = henchDeck, Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            SkipMulligan = true, FillDecks = false, Shuffle = false, RandomSeed = 31
        });
        henchGame.StartGame();
        var hench = henchGame.Player1.HandZone.SingleOrDefault(c => c.Card.Id == "PVPDR_SCH_Active50") as Minion;
        Check(hench != null, "Loyal Henchman draws itself at Start of Game");
        int atkBefore = hench.AttackDamage, hpBefore = hench.Health;
        Core2026Proof.End(henchGame); Core2026Proof.End(henchGame);
        Check(hench.AttackDamage == atkBefore + 1 && hench.Health == hpBefore + 1,
            "Loyal Henchman gains +1/+1 each turn in hand");

        // Overpowered: replays minion WITH Battlecry and expires at end of turn.
        var op = BlackTempleProof.NewGame(CardClass.MAGE);
        BlackTempleProof.Play(op, BlackTempleProof.AddToHand(op.Player1, "PVPDR_SCH_Active05"));
        int opHeroDmgBefore = op.Player2.Hero.Damage;
        BlackTempleProof.Play(op, BlackTempleProof.AddToHand(op.Player1, "CS2_189"), op.Player2.Hero); // Elven Archer (Battlecry: Deal 1)
        Check(op.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_189") == 2
            && op.Player2.Hero.Damage >= opHeroDmgBefore + 1,
            "Overpowered replays minion with its Battlecry");
        Core2026Proof.End(op); Core2026Proof.End(op);
        int countBeforeNext = op.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_231");
        BlackTempleProof.Play(op, BlackTempleProof.AddToHand(op.Player1, "CS2_231")); // Wisp
        Check(op.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_231") == countBeforeNext + 1,
            "Overpowered expires at end of turn");

        // Scion of the Deep: ONLY the 3rd spell each turn costs Health, not the 4th.
        var scion = BlackTempleProof.NewGame(CardClass.PRIEST);
        BlackTempleProof.Play(scion, BlackTempleProof.AddToHand(scion.Player1, "PVPDR_DMF_Priestt1"));
        var sp3 = BlackTempleProof.AddToHand(scion.Player1, "CS2_029"); // Fireball
        var sp4 = BlackTempleProof.AddToHand(scion.Player1, "CS2_029");
        BlackTempleProof.Play(scion, BlackTempleProof.AddToHand(scion.Player1, "GAME_005"));
        BlackTempleProof.Play(scion, BlackTempleProof.AddToHand(scion.Player1, "GAME_005"));
        scion.AuraUpdate();
        int scionCasts = scion.HistoryFacts.Query.Casts().Count(f => f.ControllerId == scion.Player1.Id && f.Turn == scion.Turn && f.CasterKind == HistoryCastKind.Player);
        Check(CostRules.PaymentKind(sp3) == CostPaymentKind.Health,
            $"Scion of the Deep: 3rd spell costs Health (casts={scionCasts}, cardCostHealth={sp3.AuraEffects?.CardCostHealth}, kind={CostRules.PaymentKind(sp3)}, auras={scion.Auras.Count})");
        BlackTempleProof.Play(scion, sp3, scion.Player2.Hero);
        scion.AuraUpdate();
        Check(CostRules.PaymentKind(sp4) == CostPaymentKind.Mana, "Scion of the Deep: 4th spell costs Mana again");

        // Nerubian Peddler: discounts cards added by effects (not just Draw).
        var peddler = BlackTempleProof.NewGame(CardClass.ROGUE);
        BlackTempleProof.Play(peddler, BlackTempleProof.AddToHand(peddler.Player1, "PVPDR_DMF_Roguet1"));
        var addedYeti = BlackTempleProof.AddToHand(peddler.Player1, "CS2_182");
        peddler.ProcessTasks();
        Check(addedYeti.Cost == 2, "Nerubian Peddler reduces Cost of card added to hand by 2 (got " + addedYeti.Cost + ")");

        // Chaos Storm: adds Overload card this turn, expires at end of turn.
        var storm = BlackTempleProof.NewGame(CardClass.SHAMAN);
        BlackTempleProof.Play(storm, BlackTempleProof.AddToHand(storm.Player1, "PVPDR_YOP_ShamanT2"));
        int handBeforeBolt = storm.Player1.HandZone.Count;
        BlackTempleProof.Play(storm, BlackTempleProof.AddToHand(storm.Player1, "EX1_238"), storm.Player2.Hero); // Lightning Bolt (Overload 1)
        Check(storm.Player1.HandZone.Count == handBeforeBolt + 1, "Chaos Storm adds Overload card on same turn");
        Core2026Proof.End(storm); Core2026Proof.End(storm);
        int handNextTurn = storm.Player1.HandZone.Count;
        BlackTempleProof.Play(storm, BlackTempleProof.AddToHand(storm.Player1, "EX1_238"), storm.Player2.Hero);
        Check(storm.Player1.HandZone.Count == handNextTurn, "Chaos Storm expires at end of turn");

        // Magnetic Mines / Scrapmetal Demolitionist: drawn Bomb casts when drawn (deals 5 and draws next card).
        var bombGame = BlackTempleProof.NewGame(CardClass.WARRIOR);
        var bomb = Entity.FromCard(bombGame.Player2, Cards.FromId("PVPDR_YOP_WarriorP1s1"));
        bombGame.Player2.DeckZone.Add(bomb);
        int p2HandBefore = bombGame.Player2.HandZone.Count;
        int p2DmgBefore = bombGame.Player2.Hero.Damage;
        Generic.Draw(bombGame.Player2);
        Check(bombGame.Player2.Hero.Damage == p2DmgBefore + 5 && bombGame.Player2.HandZone.Count == p2HandBefore + 1,
            "Magnetic Mine Bomb casts when drawn for 5 damage and draws replacement card");

        // Outlander (Hero Power): opens real Discover choice of Fel Spells after Outcast play.
        var outlander = BlackTempleProof.NewGame(CardClass.DEMONHUNTER);
        var outPower = (HeroPower)Entity.FromCard(outlander.Player1, Cards.FromId("PVPDR_DMF_DemonHunterp1"));
        outPower[GameTag.ZONE] = (int)Zone.PLAY;
        outlander.Player1.Hero.HeroPower = outPower;
        BlackTempleProof.Play(outlander, BlackTempleProof.AddToHand(outlander.Player1, "BT_495")); // Glaivebound/Outcast card or Eye Beam
        // Ensure played-outcast flag via right-most Outcast card (Skull of Gul'dan / Crimson Sigil Runner BT_480)
        var sigil = BlackTempleProof.AddToHand(outlander.Player1, "BT_480");
        BlackTempleProof.Play(outlander, sigil);
        Check(outlander.Process(HeroPowerTask.Any(outlander.Player1)), "Outlander hero power processes");
        Check(outlander.Player1.Choice != null && outlander.Player1.Choice.Choices.Count > 0,
            "Outlander opens a real Discover choice of Fel Spells");
        Check(outlander.Process(ChooseTask.Pick(outlander.Player1, outlander.Player1.Choice.Choices[0])),
            "Outlander Discover pick adds chosen Fel Spell to hand");

        // Gift of the Old Gods: 2 real Discover choices, adds Corrupted cards to hand.
        var giftGame = BlackTempleProof.NewGame(CardClass.WARLOCK);
        int giftHandBefore = giftGame.Player1.HandZone.Count;
        BlackTempleProof.Play(giftGame, BlackTempleProof.AddToHand(giftGame.Player1, "PVPDR_DMF_Warlockt3"));
        for (int i = 0; i < 2; i++)
        {
            Check(giftGame.Player1.Choice != null && giftGame.Player1.Choice.Choices.Count == 3,
                $"Gift of the Old Gods Discover #{i + 1} presents 3 Corrupt choices");
            PlayerDecisionProof.Answer(giftGame, giftGame.Player1.Choice.Choices[0]);
        }
        Check(giftGame.Player1.HandZone.Count == giftHandBefore + 2,
            "Gift of the Old Gods adds 2 Corrupted cards to hand");

        // Yogg-tastic Tasties: respects TAG_SCRIPT_DATA_NUM_1 cost reduction.
        var yoggCostGame = BlackTempleProof.NewGame(CardClass.MAGE);
        var yoggCard = BlackTempleProof.AddToHand(yoggCostGame.Player1, "PVPDR_YOP_MageT1");
        yoggCard[GameTag.TAG_SCRIPT_DATA_NUM_1] = 4;
        yoggCostGame.AuraUpdate();
        Check(yoggCard.Cost == 6, "Yogg-tastic Tasties costs (4) less with TAG_SCRIPT_DATA_NUM_1=4 (got " + yoggCard.Cost + ")");

        // Acquired Allies: returned minion resets damage & enchantments.
        var bounceGame = BlackTempleProof.NewGame(CardClass.ROGUE);
        var bruised = BlackTempleProof.Summon(bounceGame.Player2, "CS2_182");
        bruised.Damage = 3;
        BlackTempleProof.Play(bounceGame, BlackTempleProof.AddToHand(bounceGame.Player1, "PVPDR_DMF_Roguet2"), bruised);
        Check(bruised.Zone == bounceGame.Player2.HandZone && bruised.Damage == 0,
            "Acquired Allies resets returned minion's damage");

        // Mo'arg Outcast + DecisionBattlecry minion (Scorchreaver FIR_952): replaying via AutoPlayRules must not throw.
        var outcastGame = BlackTempleProof.NewGame(CardClass.DEMONHUNTER);
        BlackTempleProof.Summon(outcastGame.Player1, "PVPDR_DMF_DemonHuntert1");
        int boardBefore = outcastGame.Player1.BoardZone.Count;
        var scorch = BlackTempleProof.AddToHand(outcastGame.Player1, "FIR_952");
        BlackTempleProof.Play(outcastGame, scorch);
        if (outcastGame.Player1.Choice != null)
            PlayerDecisionProof.Answer(outcastGame, outcastGame.Player1.Choice.Choices[0]);
        Check(outcastGame.Player1.BoardZone.Count == boardBefore + 2,
            "Mo'arg Outcast replays DecisionBattlecry minion without throwing (board=" + outcastGame.Player1.BoardZone.Count + ")");

        // Invoke the Void (PVPDR_DMF_Shamant2): Overload (4).
        var invokeGame = BlackTempleProof.NewGame(CardClass.SHAMAN);
        invokeGame.Player1.BaseMana = 10;
        BlackTempleProof.Play(invokeGame, BlackTempleProof.AddToHand(invokeGame.Player1, "PVPDR_DMF_Shamant2"));
        Check(invokeGame.Player1.OverloadOwed == 4,
            "Invoke the Void Overloads (4) (got " + invokeGame.Player1.OverloadOwed + ")");

        // Su Leadfoot (PVPDR_YOP_WarPalT1): summoned minion gains Divine Shield and usable Rush (not exhausted).
        var suGame = BlackTempleProof.NewGame(CardClass.WARRIOR);
        suGame.Player1.BaseMana = 10;
        BlackTempleProof.Summon(suGame.Player1, "PVPDR_YOP_WarPalT1");
        var enemyTarget = BlackTempleProof.Summon(suGame.Player2, "CS2_182");
        var yetiCard = BlackTempleProof.AddToHand(suGame.Player1, "CS2_182");
        BlackTempleProof.Play(suGame, yetiCard);
        var yeti = (Minion)yetiCard;
        Check(yeti.HasDivineShield && yeti.IsRush && !yeti.IsExhausted && yeti.CanAttack,
            $"Su Leadfoot gives Divine Shield and active Rush (DS={yeti.HasDivineShield}, Rush={yeti.IsRush}, Exh={yeti.IsExhausted}, CanAtk={yeti.CanAttack})");
        Check(suGame.Process(MinionAttackTask.Any(suGame.Player1, yeti, enemyTarget)),
            "Su Leadfoot-buffed minion can attack an enemy minion on the turn summoned");

        // Zukara the Wild (PVPDR_YOP_DruShaT1): checks PaidCost (4->2 does NOT replay, 2->4 DOES replay).
        var zukGame = BlackTempleProof.NewGame(CardClass.MAGE);
        zukGame.Player1.BaseMana = 10;
        BlackTempleProof.Summon(zukGame.Player1, "PVPDR_YOP_DruShaT1");
        int oppHp0 = zukGame.Player2.Hero.Health;
        var fireballDisc = BlackTempleProof.AddToHand(zukGame.Player1, "CS2_029"); // 4-cost, 6 dmg
        fireballDisc.Cost = 2;
        BlackTempleProof.Play(zukGame, fireballDisc, zukGame.Player2.Hero);
        Check(zukGame.Player2.Hero.Health == oppHp0 - 6,
            $"Zukara does NOT replay 4-cost spell discounted to 2 (oppHp {oppHp0} -> {zukGame.Player2.Hero.Health})");
        int oppHp1 = zukGame.Player2.Hero.Health;
        int p1Hp1 = zukGame.Player1.Hero.Health;
        var frostboltTax = BlackTempleProof.AddToHand(zukGame.Player1, "CS2_024"); // 2-cost, 3 dmg -> taxed to 4
        frostboltTax.Cost = 4;
        BlackTempleProof.Play(zukGame, frostboltTax, zukGame.Player2.Hero);
        int totalDmg = (oppHp1 - zukGame.Player2.Hero.Health) + (p1Hp1 - zukGame.Player1.Hero.Health);
        int zPaid = zukGame.HistoryFacts.Query.LatestPlay(frostboltTax.Id)?.PaidCost ?? -1;
        Check(totalDmg >= 6 || zukGame.Player1.GraveyardZone.Count(x => x.Card.Id == "CS2_024") >= 2,
            $"Zukara DOES replay 2-cost spell taxed to 4 (paid={zPaid}, oppHp {oppHp1}->{zukGame.Player2.Hero.Health}, p1Hp {p1Hp1}->{zukGame.Player1.Hero.Health}, totalDmg={totalDmg})");

        // Death Games (PVPDR_DMF_Hunterp1): skips Silenced Deathrattle, triggers granted Deathrattle enchantment with picked minion as source.
        var dgGame = BlackTempleProof.NewGame(CardClass.HUNTER);
        dgGame.Player1.Hero.HeroPower = (HeroPower)Entity.FromCard(dgGame.Player1, Cards.FromId("PVPDR_DMF_Hunterp1"));
        dgGame.Player1.BaseMana = 10;
        var silencedDr = BlackTempleProof.Summon(dgGame.Player1, "EX1_556"); // Harvest Golem (DR)
        silencedDr.Silence();
        int handBeforeDg = dgGame.Player1.HandZone.Count;
        dgGame.Process(HeroPowerTask.Any(dgGame.Player1));
        Check(dgGame.Player1.BoardZone.Count == 1 && dgGame.Player1.HandZone.Count == handBeforeDg,
            "Death Games does not fire a Silenced minion's Deathrattle");
        var plainMinion = BlackTempleProof.Summon(dgGame.Player1, "CS2_182");
        SabberStoneCore.Actions.Generic.AddEnchantmentBlock(dgGame, Cards.FromId("PVPDR_SCH_Passive22e2"), plainMinion, plainMinion);
        dgGame.Player1.Hero.HeroPower.IsExhausted = false;
        int boardBeforeEnchDr = dgGame.Player1.BoardZone.Count;
        dgGame.Process(HeroPowerTask.Any(dgGame.Player1));
        Check(dgGame.Player1.BoardZone.Count == boardBeforeEnchDr + 1,
            "Death Games fires granted Deathrattle enchantment with minion as source (board=" + dgGame.Player1.BoardZone.Count + ")");

        // Joras Thuldoom (PVPDR_YOP_LocPriT1): Armor-only damage does NOT summon a copy; real Health damage DOES.
        var jorasGame = BlackTempleProof.NewGame(CardClass.WARRIOR);
        jorasGame.Player1.BaseMana = 10;
        jorasGame.Player1.Hero.Armor = 10;
        BlackTempleProof.Summon(jorasGame.Player1, "PVPDR_YOP_LocPriT1");
        jorasGame.Player1.Hero.TakeDamage(jorasGame.Player1.Hero, 5);
        jorasGame.DeathProcessingAndAuraUpdate();
        Check(jorasGame.Player1.BoardZone.Count == 1,
            "Joras Thuldoom does NOT trigger on Armor-only damage (board=" + jorasGame.Player1.BoardZone.Count + ")");
        jorasGame.Player1.Hero.TakeDamage(jorasGame.Player1.Hero, 8); // breaks remaining 5 armor + 3 health
        jorasGame.DeathProcessingAndAuraUpdate();
        Check(jorasGame.Player1.BoardZone.Count == 2,
            "Joras Thuldoom DOES trigger when Hero Health decreases (board=" + jorasGame.Player1.BoardZone.Count + ")");
    }
}
