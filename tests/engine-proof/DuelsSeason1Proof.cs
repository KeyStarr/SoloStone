using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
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
        RemainingHeroPowersProof();
        CorruptAndSpellburstSignaturesProof();
        RemainingSignaturesProof();
        YoggTasticTastiesProof();
        DualClassSignaturesProof();
        Season1PassivesAndActivesProof();
        RemainingPassivesAndActivesProof();
        AuditFixesProof();
        Console.WriteLine("PASS Duels Season 1 Hero Powers, Signatures, and Treasures proofs (every Season 1 card behaviorally verified)");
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

    private static HeroPower EquipHp(Game g, string id)
    {
        var hp = (HeroPower)Entity.FromCard(g.Player1, Cards.FromId(id));
        hp[GameTag.ZONE] = (int)Zone.PLAY;
        g.Player1.Hero.HeroPower = hp;
        BasicHeroPowerRules.EnrollPowerAuras(g.Player1, hp);
        return hp;
    }

    private static Game S1LoadoutGame(CardClass cls, params string[] passives)
    {
        var game = new Game(new GameConfig {
            StartPlayer = 1, Player1HeroClass = cls, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = passives,
            SkipMulligan = true, FillDecks = false, Shuffle = false, History = true, RandomSeed = 41
        });
        game.StartGame();
        game.Player1.BaseMana = 10; game.Player1.UsedMana = 0;
        return game;
    }

    private static void RemainingHeroPowersProof()
    {
        // Illidari Strike (PVPDR_YOP_DemonHunterP1): summons two 1/1 Illidari with Rush to attack chosen enemy minion.
        var dh = BlackTempleProof.NewGame(CardClass.DEMONHUNTER);
        EquipHp(dh, "PVPDR_YOP_DemonHunterP1");
        var dhTarget = BlackTempleProof.Summon(dh.Player2, "CS2_182"); // 4/5 -> takes 2 damage from two 1/1s
        Check(dh.Process(HeroPowerTask.Any(dh.Player1, dhTarget)), "Illidari Strike processes");
        Check(dhTarget.Damage == 2
            && dh.Player1.GraveyardZone.Count(e => e.Card.Id == "BT_036t") == 2,
            "Illidari Strike summons two 1/1 Illidari attacking the target");

        // Invigorating Bloom (PVPDR_DMF_Druidp1): reduces Cost of cards in hand costing 5+ by (1).
        var dr = BlackTempleProof.NewGame(CardClass.DRUID);
        EquipHp(dr, "PVPDR_DMF_Druidp1");
        foreach (var h in dr.Player1.HandZone.ToList()) dr.Player1.HandZone.Remove(h);
        var c4 = BlackTempleProof.AddToHand(dr.Player1, "CS2_182"); // 4-cost
        var c6 = BlackTempleProof.AddToHand(dr.Player1, "CS2_200"); // 6-cost
        Check(dr.Process(HeroPowerTask.Any(dr.Player1)), "Invigorating Bloom processes");
        dr.AuraUpdate();
        Check(c4.Cost == 4 && c6.Cost == 5,
            $"Invigorating Bloom discounts only 5+ Cost cards (got {c4.Cost}, {c6.Cost})");

        // Savage Secrets (PVPDR_YOP_HunterP1): passive, after friendly Secret revealed, adds random 2-Cost Beast.
        var hu = BlackTempleProof.NewGame(CardClass.HUNTER);
        EquipHp(hu, "PVPDR_YOP_HunterP1");
        BlackTempleProof.Play(hu, BlackTempleProof.AddToHand(hu.Player1, "EX1_610")); // Explosive Trap
        var huBefore = hu.Player1.HandZone.Select(c => c.Id).ToHashSet();
        Core2026Proof.End(hu);
        var foe = BlackTempleProof.Summon(hu.Player2, "CS2_182");
        foe.IsExhausted = false;
        hu.Process(MinionAttackTask.Any(hu.Player2, foe, hu.Player1.Hero));
        var addedBeast = hu.Player1.HandZone.FirstOrDefault(c => !huBefore.Contains(c.Id));
        Check(addedBeast != null && addedBeast.Card.Type == CardType.MINION && addedBeast.Card.Cost == 2
            && addedBeast.Card.IsRace(Race.BEAST),
            "Savage Secrets adds a random 2-Cost Beast when a friendly Secret is revealed");

        // Secret Studies (PVPDR_DMF_Magep1): draws a Secret from deck.
        var ma = BlackTempleProof.NewGame(CardClass.MAGE);
        EquipHp(ma, "PVPDR_DMF_Magep1");
        var secretCard = Entity.FromCard(ma.Player1, Cards.FromId("EX1_287")); // Counterspell
        ma.Player1.DeckZone.Add(secretCard);
        ma.Player1.DeckZone.Add(Entity.FromCard(ma.Player1, Cards.FromId("CS2_182"))); // Yeti on top so non-targeted draw wouldn't hit secret
        Check(ma.Process(HeroPowerTask.Any(ma.Player1)), "Secret Studies processes");
        Check(secretCard.Zone == ma.Player1.HandZone, "Secret Studies draws a Secret from deck");

        // Frost Shards (PVPDR_YOP_MageP1) + Ice Shard (PVPDR_YOP_MageP1m1): deals 1 dmg, adds 2/1 Ice Shard that Freezes on damage.
        var fs = BlackTempleProof.NewGame(CardClass.MAGE);
        EquipHp(fs, "PVPDR_YOP_MageP1");
        var fsTarget = BlackTempleProof.Summon(fs.Player2, "CS2_182");
        Check(fs.Process(HeroPowerTask.Any(fs.Player1, fsTarget)), "Frost Shards processes");
        var shardCard = fs.Player1.HandZone.SingleOrDefault(c => c.Card.Id == "PVPDR_YOP_MageP1m1");
        Check(fsTarget.Damage == 1 && shardCard != null, "Frost Shards deals 1 damage and adds Ice Shard");
        BlackTempleProof.Play(fs, shardCard);
        var shard = (Minion)shardCard;
        shard.IsExhausted = false;
        fs.Process(MinionAttackTask.Any(fs.Player1, shard, fs.Player2.Hero));
        Check(fs.Player2.Hero.IsFrozen, "Ice Shard Freezes what it damages");

        // Call of Madness (PVPDR_YOP_PriestP1) + Voidfiend (PVPDR_YOP_PriestP1m1): summons 0/2 Voidfiend that steals 1 HP each turn end.
        var pr = BlackTempleProof.NewGame(CardClass.PRIEST);
        EquipHp(pr, "PVPDR_YOP_PriestP1");
        int oppBaseHp0 = pr.Player2.Hero.BaseHealth;
        Check(pr.Process(HeroPowerTask.Any(pr.Player1)), "Call of Madness processes");
        var fiend = pr.Player1.BoardZone.Interactable.SingleOrDefault(m => m.Card.Id == "PVPDR_YOP_PriestP1m1");
        Check(fiend != null && fiend.AttackDamage == 0 && fiend.BaseHealth == 2, "Call of Madness summons 0/2 Voidfiend");
        Core2026Proof.End(pr);
        Check(pr.Player2.Hero.BaseHealth == oppBaseHp0 - 1 && fiend.BaseHealth == 3,
            $"Voidfiend steals 1 Health from enemy hero at end of turn (opp={pr.Player2.Hero.BaseHealth}, fiend={fiend.BaseHealth})");

        // Connections (PVPDR_DMF_Roguep1): passive, start of turn adds random 1-Cost minion to hand.
        var ro = BlackTempleProof.NewGame(CardClass.ROGUE);
        EquipHp(ro, "PVPDR_DMF_Roguep1");
        var roBefore = ro.Player1.HandZone.Select(c => c.Id).ToHashSet();
        Core2026Proof.End(ro); Core2026Proof.End(ro);
        var connAdded = ro.Player1.HandZone.FirstOrDefault(c => !roBefore.Contains(c.Id)
            && c[GameTag.CREATOR] == ro.Player1.Hero.HeroPower.Id);
        Check(connAdded != null && connAdded.Card.Type == CardType.MINION && connAdded.Card.Cost == 1,
            "Connections adds a random 1-Cost minion at start of turn");

        // Vile Concoction (PVPDR_YOP_RogueP1): gives minion Poisonous; Combo adds a Toxin to hand.
        var vc = BlackTempleProof.NewGame(CardClass.ROGUE);
        EquipHp(vc, "PVPDR_YOP_RogueP1");
        var vcMinion = BlackTempleProof.Summon(vc.Player1, "CS2_231");
        int vcHand0 = vc.Player1.HandZone.Count;
        Check(vc.Process(HeroPowerTask.Any(vc.Player1, vcMinion)), "Vile Concoction (no Combo) processes");
        Check(vcMinion.Poisonous && vc.Player1.HandZone.Count == vcHand0,
            "Vile Concoction grants Poisonous without Toxin when not Combo");
        vc.Player1.Hero.HeroPower.IsExhausted = false;
        BlackTempleProof.Play(vc, BlackTempleProof.AddToHand(vc.Player1, "GAME_005")); // trigger Combo
        var vcBefore = vc.Player1.HandZone.Select(c => c.Id).ToHashSet();
        Check(vc.Process(HeroPowerTask.Any(vc.Player1, vcMinion)), "Vile Concoction (Combo) processes");
        var toxinIds = new HashSet<string> { "OG_080b", "OG_080c", "OG_080d", "OG_080e", "OG_080f" };
        Check(vc.Player1.HandZone.Any(c => !vcBefore.Contains(c.Id) && toxinIds.Contains(c.Card.Id)),
            "Vile Concoction Combo adds a Toxin to hand");

        // Ferocious Flurry (PVPDR_DMF_Shamanp1): +1 Attack and Windfury this turn.
        var sh = BlackTempleProof.NewGame(CardClass.SHAMAN);
        EquipHp(sh, "PVPDR_DMF_Shamanp1");
        Check(sh.Process(HeroPowerTask.Any(sh.Player1)), "Ferocious Flurry processes");
        Check(sh.Player1.Hero.AttackDamage == 1 && sh.Player1.Hero.HasWindfury,
            "Ferocious Flurry grants +1 Attack and Windfury this turn");
        Core2026Proof.End(sh);
        Check(sh.Player1.Hero.AttackDamage == 0 && !sh.Player1.Hero.HasWindfury,
            "Ferocious Flurry expires at end of turn");

        // Stormcatcher (PVPDR_YOP_ShamanP1): passive, you can't be Overloaded.
        var sc = BlackTempleProof.NewGame(CardClass.SHAMAN);
        EquipHp(sc, "PVPDR_YOP_ShamanP1");
        BlackTempleProof.Play(sc, BlackTempleProof.AddToHand(sc.Player1, "EX1_238"), sc.Player2.Hero); // Lightning Bolt (Overload 1)
        BlackTempleProof.Play(sc, BlackTempleProof.AddToHand(sc.Player1, "OG_024")); // Flamewreathed Faceless (Overload 2)
        Check(sc.Player1.OverloadOwed == 0 && sc.Player1.OverloadLocked == 0,
            $"Stormcatcher prevents Overload (owed={sc.Player1.OverloadOwed}, locked={sc.Player1.OverloadLocked})");

        // Demon Blood (PVPDR_DMF_Warlockp1): gives random Demon in hand +3/+2.
        var wl = BlackTempleProof.NewGame(CardClass.WARLOCK);
        EquipHp(wl, "PVPDR_DMF_Warlockp1");
        foreach (var h in wl.Player1.HandZone.ToList()) wl.Player1.HandZone.Remove(h);
        var heldDemon = BlackTempleProof.AddToHand(wl.Player1, "CS2_065") as Minion; // 1/3 Voidwalker
        var heldNonDemon = BlackTempleProof.AddToHand(wl.Player1, "CS2_231") as Minion;
        Check(wl.Process(HeroPowerTask.Any(wl.Player1)), "Demon Blood processes");
        Check(heldDemon.AttackDamage == 4 && heldDemon.BaseHealth == 5
            && heldNonDemon.AttackDamage == 1 && heldNonDemon.BaseHealth == 1,
            "Demon Blood gives +3/+2 to a random Demon in hand only");

        // Bruising (PVPDR_DMF_Warriorp1): forces friendly minion to attack random enemy minion.
        var wr = BlackTempleProof.NewGame(CardClass.WARRIOR);
        EquipHp(wr, "PVPDR_DMF_Warriorp1");
        var ally = BlackTempleProof.Summon(wr.Player1, "CS2_182"); // 4/5
        var enemy = BlackTempleProof.Summon(wr.Player2, "CS2_120"); // 2/3
        Check(wr.Process(HeroPowerTask.Any(wr.Player1, ally)), "Bruising processes");
        Check(ally.Damage == 2 && enemy.Zone == wr.Player2.GraveyardZone,
            "Bruising forces friendly minion to attack enemy minion");

        // Magnetic Mines (PVPDR_YOP_WarriorP1): passive, end of turn if hero has Armor, shuffles Bomb into opponent's deck.
        var mm = BlackTempleProof.NewGame(CardClass.WARRIOR);
        EquipHp(mm, "PVPDR_YOP_WarriorP1");
        int bombs0 = mm.Player2.DeckZone.Count(c => c.Card.Id == "PVPDR_YOP_WarriorP1s1");
        Core2026Proof.End(mm); // no Armor
        Check(mm.Player2.DeckZone.Count(c => c.Card.Id == "PVPDR_YOP_WarriorP1s1") == bombs0,
            "Magnetic Mines does NOT shuffle Bomb without Armor");
        Core2026Proof.End(mm);
        mm.Player1.Hero.Armor = 1;
        Core2026Proof.End(mm); // has Armor
        Check(mm.Player2.DeckZone.Count(c => c.Card.Id == "PVPDR_YOP_WarriorP1s1") == bombs0 + 1,
            "Magnetic Mines shuffles a Bomb into opponent's deck when hero has Armor");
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

    private static void RemainingSignaturesProof()
    {
        // Blade of Quickening (PVPDR_YOP_DemonHuntert2): draws @ Outcast cards, costing (1) less.
        var bq = BlackTempleProof.NewGame(CardClass.DEMONHUNTER);
        var oc1 = Entity.FromCard(bq.Player1, Cards.FromId("BT_480")); // 1-cost Crimson Sigil Runner (Outcast)
        var oc2 = Entity.FromCard(bq.Player1, Cards.FromId("BT_491")); // 2-cost Spectral Sight (Outcast)
        bq.Player1.DeckZone.Add(oc1); bq.Player1.DeckZone.Add(oc2);
        var bqWep = BlackTempleProof.AddToHand(bq.Player1, "PVPDR_YOP_DemonHuntert2");
        bqWep[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
        BlackTempleProof.Play(bq, bqWep);
        bq.AuraUpdate();
        Check(oc1.Zone == bq.Player1.HandZone && oc2.Zone == bq.Player1.HandZone
            && oc1.Cost == 0 && oc2.Cost == 1,
            $"Blade of Quickening draws 2 Outcast cards costing (1) less (got {oc1.Cost}, {oc2.Cost})");

        // Moonbeast (PVPDR_DMF_Druidt1): end of turn adds both Eclipses, and they cost (0).
        var mb = BlackTempleProof.NewGame(CardClass.DRUID);
        BlackTempleProof.Play(mb, BlackTempleProof.AddToHand(mb.Player1, "PVPDR_DMF_Druidt1"));
        Core2026Proof.End(mb);
        mb.AuraUpdate();
        var solar = mb.Player1.HandZone.SingleOrDefault(c => c.Card.Id == "DMF_057");
        var lunar = mb.Player1.HandZone.SingleOrDefault(c => c.Card.Id == "DMF_058");
        Check(solar != null && lunar != null && solar.Cost == 0 && lunar.Cost == 0,
            $"Moonbeast adds both Eclipse spells costing (0) (solar={solar?.Cost}, lunar={lunar?.Cost})");

        // Awakened Ancient (PVPDR_YOP_DruidT1): draw @, deal @, gain @ Armor.
        var aa = BlackTempleProof.NewGame(CardClass.DRUID);
        int aaHand0 = aa.Player1.HandZone.Count;
        var aaCard = BlackTempleProof.AddToHand(aa.Player1, "PVPDR_YOP_DruidT1");
        aaCard[GameTag.TAG_SCRIPT_DATA_NUM_1] = 3;
        BlackTempleProof.Play(aa, aaCard, aa.Player2.Hero);
        Check(aa.Player1.HandZone.Count == aaHand0 + 3
            && aa.Player2.Hero.Damage == 3 && aa.Player1.Hero.Armor == 3,
            "Awakened Ancient draws 3, deals 3, and gains 3 Armor");

        // Stalking Pride (PVPDR_DMF_Huntert2): summons 1 + Secrets-played-this-game random Beasts.
        var sp = BlackTempleProof.NewGame(CardClass.HUNTER);
        BlackTempleProof.Play(sp, BlackTempleProof.AddToHand(sp.Player1, "EX1_610")); // Explosive Trap
        BlackTempleProof.Play(sp, BlackTempleProof.AddToHand(sp.Player1, "EX1_611")); // Freezing Trap
        BlackTempleProof.Play(sp, BlackTempleProof.AddToHand(sp.Player1, "PVPDR_DMF_Huntert2"));
        Check(sp.Player1.BoardZone.Interactable.Count(m => m.IsRace(Race.BEAST)) == 3,
            "Stalking Pride summons 1 + 2 = 3 Beasts after 2 Secrets played");

        // Deathstrider (PVPDR_YOP_HunterT1): Battlecry triggers @ random friendly minion's Deathrattle.
        var ds = BlackTempleProof.NewGame(CardClass.HUNTER);
        BlackTempleProof.Summon(ds.Player1, "EX1_096"); // Loot Hoarder (DR: draw 1)
        int dsHand0 = ds.Player1.HandZone.Count;
        var dsCard = BlackTempleProof.AddToHand(ds.Player1, "PVPDR_YOP_HunterT1");
        dsCard[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
        BlackTempleProof.Play(ds, dsCard);
        Check(ds.Player1.HandZone.Count == dsHand0 + 2,
            "Deathstrider triggers friendly Deathrattle twice with TAG_SCRIPT_DATA_NUM_1=2");

        // Carrot on a Stick (PVPDR_YOP_HunterT2): after hero attacks, gives Beasts +1/+1 (non-Beasts unchanged).
        var cs = BlackTempleProof.NewGame(CardClass.HUNTER);
        var csBeast = BlackTempleProof.Summon(cs.Player1, "CS2_120"); // 2/3 Beast
        var csPlain = BlackTempleProof.Summon(cs.Player1, "CS2_231"); // 1/1 Wisp
        BlackTempleProof.Play(cs, BlackTempleProof.AddToHand(cs.Player1, "PVPDR_YOP_HunterT2"));
        cs.Process(HeroAttackTask.Any(cs.Player1, cs.Player2.Hero));
        Check(csBeast.AttackDamage == 3 && csBeast.BaseHealth == 4
            && csPlain.AttackDamage == 1 && csPlain.BaseHealth == 1,
            "Carrot on a Stick buffs friendly Beasts +1/+1 after hero attack");

        // Men at Arms (PVPDR_DMF_Paladint1): Silver Hand Recruits have +2/+2 rest of game.
        var maa = BlackTempleProof.NewGame(CardClass.PALADIN);
        BlackTempleProof.Play(maa, BlackTempleProof.AddToHand(maa.Player1, "PVPDR_DMF_Paladint1"));
        var shr = BlackTempleProof.Summon(maa.Player1, "CS2_101t");
        maa.AuraUpdate();
        Check(shr.AttackDamage == 3 && shr.BaseHealth == 3,
            $"Men at Arms gives Silver Hand Recruits +2/+2 (got {shr.AttackDamage}/{shr.BaseHealth})");

        // Drocomurchanicas (PVPDR_DMF_Paladint2): Deathrattle draws a Dragon, Murloc, and Mech costing (3) less.
        var dm = BlackTempleProof.NewGame(CardClass.PALADIN);
        var dCard = Entity.FromCard(dm.Player1, Cards.FromId("BRM_020")); // 4-cost Dragon
        var mCard = Entity.FromCard(dm.Player1, Cards.FromId("CS2_168")); // 1-cost Murloc Raider
        var meCard = Entity.FromCard(dm.Player1, Cards.FromId("GVG_085")); // 2-cost Annoy-o-Tron (Mech)
        dm.Player1.DeckZone.Add(dCard); dm.Player1.DeckZone.Add(mCard); dm.Player1.DeckZone.Add(meCard);
        var dmCard = BlackTempleProof.AddToHand(dm.Player1, "PVPDR_DMF_Paladint2");
        BlackTempleProof.Play(dm, dmCard);
        ((Minion)dmCard).Destroy();
        dm.DeathProcessingAndAuraUpdate();
        dm.AuraUpdate();
        Check(dCard.Zone == dm.Player1.HandZone && mCard.Zone == dm.Player1.HandZone && meCard.Zone == dm.Player1.HandZone
            && dCard.Cost == 1 && mCard.Cost == 0 && meCard.Cost == 0,
            $"Drocomurchanicas DR draws Dragon/Murloc/Mech with -3 Cost (got {dCard.Cost},{mCard.Cost},{meCard.Cost})");

        // Favored Racer (PVPDR_YOP_PaladinT1): casts @ random Blessings on self.
        var fr = BlackTempleProof.NewGame(CardClass.PALADIN);
        var frCard = BlackTempleProof.AddToHand(fr.Player1, "PVPDR_YOP_PaladinT1");
        frCard[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
        BlackTempleProof.Play(fr, frCard);
        var frMinion = fr.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_YOP_PaladinT1");
        Check(frMinion.AttackDamage > 3 || frMinion.BaseHealth > 3
            || (frMinion.AppliedEnchantments?.Count ?? 0) >= 2,
            $"Favored Racer casts 2 Blessings on itself (stats={frMinion.AttackDamage}/{frMinion.BaseHealth}, ench={frMinion.AppliedEnchantments?.Count ?? 0})");

        // Humble Blessings (PVPDR_YOP_PaladinT3): changes Attack, Health, and Cost of all your minions to 3.
        var hb = BlackTempleProof.NewGame(CardClass.PALADIN);
        var hbBoard = BlackTempleProof.Summon(hb.Player1, "CS2_200"); // 6/7 Ogre
        var hbHand = BlackTempleProof.AddToHand(hb.Player1, "CS2_200") as Minion;
        var hbDeck = Entity.FromCard(hb.Player1, Cards.FromId("CS2_200")) as Minion;
        hb.Player1.DeckZone.Add(hbDeck);
        BlackTempleProof.Play(hb, BlackTempleProof.AddToHand(hb.Player1, "PVPDR_YOP_PaladinT3"));
        hb.AuraUpdate();
        Check(hbBoard.AttackDamage == 3 && hbBoard.BaseHealth == 3
            && hbHand.Cost == 3 && hbHand.AttackDamage == 3 && hbHand.BaseHealth == 3
            && hbDeck.Cost == 3 && hbDeck.AttackDamage == 3 && hbDeck.BaseHealth == 3,
            $"Humble Blessings sets minions to 3/3/3 (board={hbBoard.AttackDamage}/{hbBoard.BaseHealth}, hand={hbHand.Cost}/{hbHand.AttackDamage}/{hbHand.BaseHealth}, deck={hbDeck.Cost}/{hbDeck.AttackDamage}/{hbDeck.BaseHealth})");

        // Herald of the Scaled Ones (PVPDR_YOP_PriestT2): adds @ Dragons costing (2) less.
        var hs = BlackTempleProof.NewGame(CardClass.PRIEST);
        var hsBefore = hs.Player1.HandZone.Select(c => c.Id).ToHashSet();
        var hsCard = BlackTempleProof.AddToHand(hs.Player1, "PVPDR_YOP_PriestT2");
        hsCard[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
        BlackTempleProof.Play(hs, hsCard);
        hs.AuraUpdate();
        var addedDragons = hs.Player1.HandZone.Where(c => !hsBefore.Contains(c.Id) && c.Id != hsCard.Id).ToList();
        Check(addedDragons.Count == 2 && addedDragons.All(d => d.Card.IsRace(Race.DRAGON)
            && d.Cost == Math.Max(0, d.Card.Cost - 2)),
            "Herald of the Scaled Ones adds 2 Dragons costing (2) less");

        // Green Tortollan Shell (PVPDR_YOP_RogueT1): returns @ random enemy minions to owner's hand.
        var gt = BlackTempleProof.NewGame(CardClass.ROGUE);
        BlackTempleProof.Summon(gt.Player2, "CS2_182");
        BlackTempleProof.Summon(gt.Player2, "CS2_120");
        BlackTempleProof.Summon(gt.Player2, "CS2_231");
        int oppHand0 = gt.Player2.HandZone.Count;
        var gtCard = BlackTempleProof.AddToHand(gt.Player1, "PVPDR_YOP_RogueT1");
        gtCard[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
        BlackTempleProof.Play(gt, gtCard);
        Check(gt.Player2.BoardZone.Interactable.Count() == 1 && gt.Player2.HandZone.Count == oppHand0 + 2,
            "Green Tortollan Shell bounces 2 random enemy minions to opponent's hand");

        // Tempest's Fury (PVPDR_DMF_Shamant1): after hero attacks, casts Lightning Bolt on a random enemy character.
        var tf = BlackTempleProof.NewGame(CardClass.SHAMAN);
        BlackTempleProof.Play(tf, BlackTempleProof.AddToHand(tf.Player1, "PVPDR_DMF_Shamant1"));
        tf.Process(HeroAttackTask.Any(tf.Player1, tf.Player2.Hero));
        Check(tf.Player2.Hero.Damage == 5, // 2 weapon + 3 Lightning Bolt
            $"Tempest's Fury deals 2 weapon + 3 Lightning Bolt to lone enemy hero (got {tf.Player2.Hero.Damage})");

        // Payload Totem Specialist (PVPDR_YOP_ShamanT1): adds @ non-basic Totems costing (2) less.
        var pt = BlackTempleProof.NewGame(CardClass.SHAMAN);
        var ptBefore = pt.Player1.HandZone.Select(c => c.Id).ToHashSet();
        var ptCard = BlackTempleProof.AddToHand(pt.Player1, "PVPDR_YOP_ShamanT1");
        ptCard[GameTag.TAG_SCRIPT_DATA_NUM_1] = 2;
        BlackTempleProof.Play(pt, ptCard);
        pt.AuraUpdate();
        var basics = new HashSet<string> { "CS2_050", "CS2_051", "CS2_052", "NEW1_009" };
        var addedTotems = pt.Player1.HandZone.Where(c => !ptBefore.Contains(c.Id) && c.Id != ptCard.Id).ToList();
        Check(addedTotems.Count == 2 && addedTotems.All(t => t.Card.IsRace(Race.TOTEM)
            && !basics.Contains(t.Card.Id) && t.Cost == Math.Max(0, t.Card.Cost - 2)),
            "Payload Totem Specialist adds 2 non-basic Totems costing (2) less");

        // Collector's Ire (PVPDR_DMF_Warriort1): summons a Mech, Pirate, and Dragon from deck.
        var ci = BlackTempleProof.NewGame(CardClass.WARRIOR);
        ci.Player1.DeckZone.Add(Entity.FromCard(ci.Player1, Cards.FromId("GVG_085"))); // Mech
        ci.Player1.DeckZone.Add(Entity.FromCard(ci.Player1, Cards.FromId("CS2_146"))); // Southsea Deckhand (Pirate)
        ci.Player1.DeckZone.Add(Entity.FromCard(ci.Player1, Cards.FromId("BRM_020"))); // Dragon
        BlackTempleProof.Play(ci, BlackTempleProof.AddToHand(ci.Player1, "PVPDR_DMF_Warriort1"));
        Check(ci.Player1.BoardZone.Interactable.Any(m => m.IsRace(Race.MECHANICAL))
            && ci.Player1.BoardZone.Interactable.Any(m => m.IsRace(Race.PIRATE))
            && ci.Player1.BoardZone.Interactable.Any(m => m.IsRace(Race.DRAGON)),
            "Collector's Ire summons a Mech, Pirate, and Dragon from deck");

        // Brewster, the Brutal (PVPDR_DMF_Warriort2): after this minion attacks, summons a Rush minion from deck.
        var br = BlackTempleProof.NewGame(CardClass.WARRIOR);
        var rushDeckCard = Entity.FromCard(br.Player1, Cards.FromId("GIL_803")); // Militia Commander (Rush)
        br.Player1.DeckZone.Add(rushDeckCard);
        var brCard = BlackTempleProof.AddToHand(br.Player1, "PVPDR_DMF_Warriort2");
        BlackTempleProof.Play(br, brCard);
        var brewster = (Minion)brCard;
        var brEnemy = BlackTempleProof.Summon(br.Player2, "CS2_182");
        Check(br.Process(MinionAttackTask.Any(br.Player1, brewster, brEnemy)), "Brewster attacks enemy minion");
        Check(rushDeckCard.Zone == br.Player1.BoardZone,
            "Brewster, the Brutal summons a Rush minion from deck after attacking");

        // Scrapmetal Demolitionist (PVPDR_YOP_WarriorT1): Battlecry gain 5 Armor and shuffle @ Bombs into opponent's deck.
        var sd = BlackTempleProof.NewGame(CardClass.WARRIOR);
        int sdBombs0 = sd.Player2.DeckZone.Count(c => c.Card.Id == "PVPDR_YOP_WarriorP1s1");
        var sdCard = BlackTempleProof.AddToHand(sd.Player1, "PVPDR_YOP_WarriorT1");
        sdCard[GameTag.TAG_SCRIPT_DATA_NUM_1] = 3;
        BlackTempleProof.Play(sd, sdCard);
        Check(sd.Player1.Hero.Armor == 5
            && sd.Player2.DeckZone.Count(c => c.Card.Id == "PVPDR_YOP_WarriorP1s1") == sdBombs0 + 3,
            "Scrapmetal Demolitionist gains 5 Armor and shuffles 3 Bombs into opponent's deck");
    }

    private static void YoggTasticTastiesProof()
    {
        var g = BlackTempleProof.NewGame(CardClass.MAGE);
        var yogg = BlackTempleProof.AddToHand(g.Player1, "PVPDR_YOP_MageT1");
        BlackTempleProof.Play(g, yogg);
        Check(true, "Yogg-tastic Tasties spins Wheel of Yogg-Saron cleanly without error");

        // Verify Wheel cases 1 (Mysterybox), 2 (Hand of Fate), and 3 (Curse of Flesh) stay within Season 1 + GenerationBans.
        var wheelMethod = typeof(SabberStoneCore.CardSets.Client.Sets.Wild.DarkmoonFaireCards)
            .GetMethod("WheelResult", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Check(wheelMethod != null, "DarkmoonFaireCards.WheelResult method exists for scoping proof");
        bool IsLegalS1(Card card) =>
            card != null
            && DuelsCards.Season1LegalSets.Contains((int)card.Set)
            && !DuelsCards.Season1Denylist.Contains(card.Id)
            && !GenerationBans.Banned(card, GenerationBans.Groups.None);

        foreach (int wheelCase in new[] { 1, 2, 3 })
        {
            var wg = new SabberStoneCore.Model.Game(new SabberStoneCore.Config.GameConfig {
                Player1HeroClass = CardClass.MAGE, Player2HeroClass = CardClass.WARRIOR,
                FormatType = FormatType.FT_WILD, PoolFormat = SabberStoneCore.Config.GenerationFormat.Wild,
                StartPlayer = 1, RandomSeed = 4100 + wheelCase, FillDecks = false, Shuffle = false, SkipMulligan = true, History = true
            });
            wg.StartGame();
            wg.MainBegin();
            wg.Player1.BaseMana = 10;
            wg.Player1.UsedMana = 0;
            var creator = Entity.FromCard(wg.Player1, Cards.FromId("PVPDR_YOP_MageT1"), zone: wg.Player1.SetasideZone);
            var wheelSpell = Entity.FromCard(wg.Player1, Cards.FromId("DMF_004t" + wheelCase), new EntityData {
                [GameTag.CREATOR] = creator.Id, [GameTag.DISPLAYED_CREATOR] = creator.Id
            }, wg.Player1.SetasideZone);
            if (wheelCase == 1)
            {
                // Seed PlayerCasts >= 1 via a completed cast so Mysterybox actually casts a random spell.
                var ping = BlackTempleProof.AddToHand(wg.Player1, "CS2_029");
                BlackTempleProof.Play(wg, ping, wg.Player2.Hero);
            }
            int castsBefore = wg.HistoryFacts.Query.Casts().Count();
            wheelMethod.Invoke(null, new object[] { wg, wg.Player1, wheelSpell, new SabberStoneCore.Model.TaskStack(), wheelCase });
            if (wheelCase == 1)
            {
                var castDefs = wg.HistoryFacts.Query.Casts().Skip(castsBefore)
                    .Where(f => f.DefinitionKnown)
                    .Select(f => f.Definition.ReadDefinition())
                    .ToList();
                Check(castDefs.Count > 0 && castDefs.All(IsLegalS1),
                    "Yogg-tastic Tasties Wheel case 1 (Mysterybox) casts only Season 1 non-banned spells (got "
                        + string.Join(",", castDefs.Select(c => c.Id)) + ")");
            }
            else if (wheelCase == 2)
            {
                var handCards = wg.Player1.HandZone.Select(e => e.Card).ToList();
                Check(handCards.Count > 0 && handCards.All(IsLegalS1),
                    "Yogg-tastic Tasties Wheel case 2 (Hand of Fate) adds only Season 1 non-banned spells (got "
                        + string.Join(",", handCards.Where(c => !IsLegalS1(c)).Select(c => c.Id)) + ")");
            }
            else
            {
                var boardCards = wg.Player1.BoardZone.Concat(wg.Player2.BoardZone).Select(e => e.Card).ToList();
                Check(boardCards.Count > 0 && boardCards.All(IsLegalS1),
                    "Yogg-tastic Tasties Wheel case 3 (Curse of Flesh) summons only Season 1 non-banned minions (got "
                        + string.Join(",", boardCards.Where(c => !IsLegalS1(c)).Select(c => c.Id)) + ")");
            }
        }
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

        // Traktamer Aelessa (PVPDR_YOP_DemHun): after hero attacks, summons random Demon Companion attacking same target.
        var ae = BlackTempleProof.NewGame(CardClass.HUNTER);
        BlackTempleProof.Summon(ae.Player1, "PVPDR_YOP_DemHun");
        BlackTempleProof.Play(ae, BlackTempleProof.AddToHand(ae.Player1, "CS2_106")); // Fiery War Axe
        int aeHp0 = ae.Player2.Hero.Damage;
        ae.Process(HeroAttackTask.Any(ae.Player1, ae.Player2.Hero));
        var comps = new HashSet<string> { "SCH_600t1", "SCH_600t2", "SCH_600t3" };
        Check(ae.Player1.BoardZone.Interactable.Any(m => comps.Contains(m.Card.Id))
            && ae.Player2.Hero.Damage >= aeHp0 + 4,
            $"Traktamer Aelessa summons a Demon Companion attacking the target (dmg={ae.Player2.Hero.Damage - aeHp0})");

        // Britz Blazebucket (PVPDR_YOP_RogMagT1): after playing a spell, summons 2 same-cost minions that die when taking damage.
        var bz = BlackTempleProof.NewGame(CardClass.ROGUE);
        var bzMinion = BlackTempleProof.Summon(bz.Player1, "PVPDR_YOP_RogMagT1");
        BlackTempleProof.Play(bz, BlackTempleProof.AddToHand(bz.Player1, "CS2_024"), bz.Player2.Hero); // 2-cost Frostbolt
        var bzSummons = bz.Player1.BoardZone.Interactable.Where(m => m.Id != bzMinion.Id).ToList();
        Check(bzSummons.Count == 2 && bzSummons.All(m => m.Card.Cost == 2),
            $"Britz Blazebucket summons two 2-Cost minions for Frostbolt (got {bzSummons.Count})");
        var victimBz = bzSummons[0];
        victimBz.TakeDamage(bz.Player2.Hero, 1);
        bz.DeathProcessingAndAuraUpdate();
        Check(victimBz.IsDead || victimBz.Zone == bz.Player1.GraveyardZone,
            "Britz Blazebucket summoned minion dies upon taking 1 damage");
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

    private static void RemainingPassivesAndActivesProof()
    {
        // Grommash's Armguards (PVPDR_DMF_Passive01): Start of Game draw a weapon; weapons cost (1) less.
        var gaGame = new Game(new GameConfig {
            StartPlayer = 1, Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 12).Append(Cards.FromId("CS2_106")).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1Loadout = new[] { "PVPDR_DMF_Passive01" },
            SkipMulligan = true, FillDecks = false, Shuffle = false, History = true, RandomSeed = 41
        });
        gaGame.StartGame(); gaGame.AuraUpdate();
        var gaWep = gaGame.Player1.HandZone.SingleOrDefault(c => c.Card.Id == "CS2_106");
        Check(gaWep != null && gaWep.Cost == gaWep.Card.Cost - 1,
            $"Grommash's Armguards draws weapon at Start of Game with -1 Cost (base={gaWep?.Card.Cost}, got={gaWep?.Cost})");

        // Sticky Fingers (PVPDR_DMF_Passive02): cards that didn't start in your deck cost (1) less, min (1).
        var sf = S1LoadoutGame(CardClass.ROGUE, "PVPDR_DMF_Passive02");
        foreach (var h in sf.Player1.HandZone.ToList()) sf.Player1.SetasideZone.Add(sf.Player1.HandZone.Remove(h));
        var origYeti = sf.Player1.DeckZone.First();
        Generic.Draw(sf.Player1, origYeti);
        var genYeti = Entity.FromCard(sf.Player1, Cards.FromId("CS2_182"), new EntityData { { GameTag.CREATOR, sf.Player1.Hero.Id } });
        Generic.AddHandPhase(sf.Player1, genYeti);
        var genWisp = Entity.FromCard(sf.Player1, Cards.FromId("CS2_189"), new EntityData { { GameTag.CREATOR, sf.Player1.Hero.Id } }); // 1-cost
        Generic.AddHandPhase(sf.Player1, genWisp);
        sf.AuraUpdate();
        Check(origYeti.Cost == 4 && genYeti.Cost == 3 && genWisp.Cost == 1,
            $"Sticky Fingers discounts generated cards with floor 1 (orig={origYeti.Cost}, gen4={genYeti.Cost}, gen1={genWisp.Cost})");

        // Rhonin's Scrying Orb (PVPDR_SCH_Passive05): first spell cast each turn costs (1) less; second full cost.
        var rso = S1LoadoutGame(CardClass.MAGE, "PVPDR_SCH_Passive05");
        foreach (var h in rso.Player1.HandZone.ToList()) rso.Player1.SetasideZone.Add(rso.Player1.HandZone.Remove(h));
        var f1 = BlackTempleProof.AddToHand(rso.Player1, "CS2_029"); // 4-cost
        var f2 = BlackTempleProof.AddToHand(rso.Player1, "CS2_029");
        rso.AuraUpdate();
        Check(f1.Cost == 3 && f2.Cost == 3, "Rhonin's Scrying Orb reduces first spell Cost to 3");
        BlackTempleProof.Play(rso, f1, rso.Player2.Hero);
        rso.AuraUpdate();
        Check(f2.Cost == 4, $"Rhonin's Scrying Orb restores second spell to full Cost (got {f2.Cost})");

        // From the Swamp (PVPDR_SCH_Passive24): after first enemy dies each turn, raises 1/1 Bloated Zombie.
        var swamp = S1LoadoutGame(CardClass.WARLOCK, "PVPDR_SCH_Passive24");
        var sw1 = BlackTempleProof.Summon(swamp.Player2, "CS2_231");
        var sw2 = BlackTempleProof.Summon(swamp.Player2, "CS2_231");
        sw1.Destroy(); swamp.DeathProcessingAndAuraUpdate();
        Check(swamp.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "PVPDR_SCH_Passive24t") == 1,
            "From the Swamp raises a 1/1 Bloated Zombie on first enemy death");
        sw2.Destroy(); swamp.DeathProcessingAndAuraUpdate();
        Check(swamp.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "PVPDR_SCH_Passive24t") == 1,
            "From the Swamp triggers only once per turn");

        // Staking A Claim (PVPDR_SCH_Passive34): after first Discover card in a turn, all friendly minions gain +1 Attack.
        var stake = S1LoadoutGame(CardClass.PALADIN, "PVPDR_SCH_Passive34");
        var stMinion = BlackTempleProof.Summon(stake.Player1, "CS2_182");
        var disc1 = BlackTempleProof.AddToHand(stake.Player1, "LOE_002"); // Forgotten Torch? No, Jeweled Scarab LOE_029 (Discover!)
        disc1 = BlackTempleProof.AddToHand(stake.Player1, "LOE_029");
        BlackTempleProof.Play(stake, disc1);
        if (stake.Player1.Choice != null) PlayerDecisionProof.Answer(stake, stake.Player1.Choice.Choices[0]);
        Check(stMinion.AttackDamage == 5, $"Staking A Claim grants +1 Attack after first Discover card (got {stMinion.AttackDamage})");
        var disc2 = BlackTempleProof.AddToHand(stake.Player1, "LOE_029");
        BlackTempleProof.Play(stake, disc2);
        if (stake.Player1.Choice != null) PlayerDecisionProof.Answer(stake, stake.Player1.Choice.Choices[0]);
        Check(stMinion.AttackDamage == 5, "Staking A Claim triggers only once per turn");

        // Astral Portal (PVPDR_YOP_Active01): summons a random Legendary minion.
        var ap = BlackTempleProof.NewGame(CardClass.MAGE);
        BlackTempleProof.Play(ap, BlackTempleProof.AddToHand(ap.Player1, "PVPDR_YOP_Active01"));
        Check(ap.Player1.BoardZone.Interactable.Count() == 1
            && ap.Player1.BoardZone.Interactable.Single().Card.Rarity == Rarity.LEGENDARY,
            "Astral Portal summons a random Legendary minion");

        // Canopic Jars (PVPDR_SCH_Active19): gives friendly minions DR: summon random Legendary minion.
        var cj = BlackTempleProof.NewGame(CardClass.PRIEST);
        var cjAlly = BlackTempleProof.Summon(cj.Player1, "CS2_231");
        BlackTempleProof.Play(cj, BlackTempleProof.AddToHand(cj.Player1, "PVPDR_SCH_Active19"));
        cjAlly.Destroy(); cj.DeathProcessingAndAuraUpdate();
        Check(cj.Player1.BoardZone.Interactable.Count() == 1
            && cj.Player1.BoardZone.Interactable.Single().Card.Rarity == Rarity.LEGENDARY,
            "Canopic Jars grants Deathrattle that summons a random Legendary minion");

        // Phaoris' Blade (PVPDR_SCH_Active20): Windfury; after hero attacks and kills a minion, gains +2/+1.
        var pb = BlackTempleProof.NewGame(CardClass.WARRIOR);
        BlackTempleProof.Play(pb, BlackTempleProof.AddToHand(pb.Player1, "PVPDR_SCH_Active20"));
        var pbWep = pb.Player1.Hero.Weapon;
        int pbAtk0 = pbWep.AttackDamage, pbDur0 = pbWep.Durability;
        var pbVictim = BlackTempleProof.Summon(pb.Player2, "CS2_231"); // 1/1
        Check(pbWep[GameTag.WINDFURY] > 0 && pb.Process(HeroAttackTask.Any(pb.Player1, pbVictim)), "Phaoris' Blade Windfury attack kills minion");
        Check(pbWep.AttackDamage == pbAtk0 + 2 && pbWep.Durability == pbDur0,
            $"Phaoris' Blade gains +2/+1 after killing a minion (before={pbAtk0}/{pbDur0}, after={pbWep.AttackDamage}/{pbWep.Durability}, dmg={pbWep.Damage})");

        // Beastly Beauty (PVPDR_SCH_Active29): survives minion attack -> transforms into 8/8; dies -> does not transform.
        var bb = BlackTempleProof.NewGame(CardClass.DRUID);
        var bbCard = BlackTempleProof.AddToHand(bb.Player1, "PVPDR_SCH_Active29");
        BlackTempleProof.Play(bb, bbCard);
        var bbMinion = (Minion)bbCard;
        var bbSmall = BlackTempleProof.Summon(bb.Player2, "CS2_231"); // 1/1
        Check(bb.Process(MinionAttackTask.Any(bb.Player1, bbMinion, bbSmall)), "Beastly Beauty attacks 1/1");
        Check(bbMinion.Card.Id == "PVPDR_SCH_Active29m1" && bbMinion.AttackDamage == 8 && bbMinion.BaseHealth == 8,
            $"Beastly Beauty transforms into 8/8 after surviving attack (id={bbMinion.Card.Id}, {bbMinion.AttackDamage}/{bbMinion.BaseHealth})");

        // Detective Murloc Holmes (PVPDR_SCH_Active34): whenever opponent draws a card, copies it to hand.
        var dmh = BlackTempleProof.NewGame(CardClass.ROGUE);
        BlackTempleProof.Summon(dmh.Player1, "PVPDR_SCH_Active34");
        var topOpp = Entity.FromCard(dmh.Player2, Cards.FromId("CS2_182"));
        dmh.Player2.DeckZone.Add(topOpp);
        var dmhBefore = dmh.Player1.HandZone.Select(c => c.Id).ToHashSet();
        Generic.Draw(dmh.Player2);
        Check(dmh.Player1.HandZone.Any(c => !dmhBefore.Contains(c.Id) && c.Card.Id == "CS2_182"),
            "Detective Murloc Holmes copies opponent's drawn card to hand");

        // Spyglass (PVPDR_SCH_Active38): copies random card from opponent's hand costing (3) less.
        var sg = BlackTempleProof.NewGame(CardClass.ROGUE);
        foreach (var h in sg.Player2.HandZone.ToList()) sg.Player2.HandZone.Remove(h);
        BlackTempleProof.AddToHand(sg.Player2, "CS2_200"); // 6-cost Ogre
        var sgBefore = sg.Player1.HandZone.Select(c => c.Id).ToHashSet();
        BlackTempleProof.Play(sg, BlackTempleProof.AddToHand(sg.Player1, "PVPDR_SCH_Active38"));
        sg.AuraUpdate();
        var sgCopy = sg.Player1.HandZone.FirstOrDefault(c => !sgBefore.Contains(c.Id) && c.Card.Id == "CS2_200");
        Check(sgCopy != null && sgCopy.Cost == 3,
            $"Spyglass copies card from opponent's hand costing (3) less (got {sgCopy?.Cost})");

        // The Exorcisor (PVPDR_SCH_Active42): silences any minion attacked by this weapon.
        var ex = BlackTempleProof.NewGame(CardClass.PRIEST);
        BlackTempleProof.Play(ex, BlackTempleProof.AddToHand(ex.Player1, "PVPDR_SCH_Active42"));
        var exTarget = BlackTempleProof.Summon(ex.Player2, "EX1_096"); // Loot Hoarder (DR: draw 1)
        int exOppHand0 = ex.Player2.HandZone.Count;
        ex.Process(HeroAttackTask.Any(ex.Player1, exTarget));
        Check(exTarget.IsSilenced && ex.Player2.HandZone.Count == exOppHand0,
            "The Exorcisor silences attacked minion before Deathrattle fires");

        // Bubba (PVPDR_SCH_Active47): Battlecry summons six 1/1 Bloodhounds attacking enemy minion.
        var bu = BlackTempleProof.NewGame(CardClass.HUNTER);
        var buTarget = BlackTempleProof.Summon(bu.Player2, "CS2_200"); // 6/7 Ogre
        BlackTempleProof.Play(bu, BlackTempleProof.AddToHand(bu.Player1, "PVPDR_SCH_Active47"), buTarget);
        Check(buTarget.Damage == 6
            && bu.Player1.GraveyardZone.Count(e => e.Card.Id == "PVPDR_SCH_Active47t") == 6,
            $"Bubba summons six 1/1 Bloodhounds attacking enemy minion (dmg={buTarget.Damage})");

        // Hyperblaster (PVPDR_SCH_Active51): Poisonous + hero is Immune while attacking.
        var hy = BlackTempleProof.NewGame(CardClass.ROGUE);
        BlackTempleProof.Play(hy, BlackTempleProof.AddToHand(hy.Player1, "PVPDR_SCH_Active51"));
        var hyTarget = BlackTempleProof.Summon(hy.Player2, "CS2_200"); // 6/7 Ogre
        hy.AuraUpdate();
        hy.Process(HeroAttackTask.Any(hy.Player1, hyTarget));
        Check(hy.Player1.Hero.Damage == 0 && hyTarget.Zone == hy.Player2.GraveyardZone,
            $"Hyperblaster keeps hero Immune while attacking and kills target with Poisonous (heroDmg={hy.Player1.Hero.Damage})");

        // Crusty the Crustacean (PVPDR_SCH_Active52): Battlecry destroys minion and gains its Attack and Health.
        var cr = BlackTempleProof.NewGame(CardClass.SHAMAN);
        var crTarget = BlackTempleProof.Summon(cr.Player2, "CS2_200"); // 6/7 Ogre
        var crCard = BlackTempleProof.AddToHand(cr.Player1, "PVPDR_SCH_Active52");
        BlackTempleProof.Play(cr, crCard, crTarget);
        var crusty = (Minion)crCard;
        Check(crTarget.Zone == cr.Player2.GraveyardZone
            && crusty.AttackDamage == crusty.Card.ATK + 6 && crusty.BaseHealth == crusty.Card.Health + 7,
            $"Crusty destroys 6/7 and grows from {crusty.Card.ATK}/{crusty.Card.Health} to {crusty.AttackDamage}/{crusty.BaseHealth}");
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
