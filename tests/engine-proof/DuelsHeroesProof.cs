using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static BlackTempleProof;

internal static class DuelsHeroesProof
{
    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "DuelsHeroes: " + message);

    internal static void Run()
    {
        AllSeason0HeroCardsImplemented();
        TuralyonProof();
        StelinaProof();
        MozakiProof();
        IlluciaProof();
        OmuProof();
        LilianProof();
        SlateProof();
        SyringeDamagedBeastProof();
        WillowProof();
        FireheartProof();
        RattlegoreProof();
        Console.WriteLine("PASS Duels Season 0 heroes, powers, and signatures proofs (10/10 heroes)");
    }

    private static void AllSeason0HeroCardsImplemented()
    {
        string[] ids = {
            "PVPDR_Hero_Turalyon", "PVPDR_SCH_Paladinp1", "PVPDR_SCH_Paladint1",
            "PVPDR_Hero_Stelina", "PVPDR_SCH_DemonHunterp1", "PVPDR_035", "PVPDR_SCH_DemonHuntert2",
            "PVPDR_Hero_Mozaki", "PVPDR_SCH_Magep3", "PVPDR_042", "PVPDR_SCH_Maget3", "PVPDR_SCH_Maget5",
            "PVPDR_Hero_Illucia", "PVPDR_SCH_Priestp1", "PVPDR_SCH_Priestt1",
            "PVPDR_Hero_Omu", "PVPDR_SCH_Druidp3", "PVPDR_SCH_Druidt2", "PVPDR_SCH_Druidt5", "PVPDR_SCH_Druidt6",
            "PVPDR_Hero_Lilian", "PVPDR_SCH_Roguep1", "PVPDR_SCH_Roguet1", "PVPDR_SCH_Roguet2",
            "PVPDR_Hero_Slate", "PVPDR_SCH_Hunterp1", "PVPDR_036", "PVPDR_SCH_Huntert2",
            "PVPDR_Hero_Willow", "PVPDR_SCH_Warlockp2", "PVPDR_SCH_Warlockp3", "PVPDR_022", "PVPDR_SCH_Warlockt2", "PVPDR_SCH_Warlockt4", "PVPDR_SCH_Warlockt5",
            "PVPDR_Hero_Fireheart", "PVPDR_SCH_Shamanp1", "PVPDR_SCH_Shamant2",
            "PVPDR_Hero_Rattlegore", "PVPDR_SCH_Warriorp1", "PVPDR_SCH_Warriort1", "PVPDR_SCH_Warriort2"
        };
        foreach (string id in ids)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented, id + " is implemented");
        }
    }

    private static Game DuelsGame(string heroId, string powerId, List<Card> deck = null,
        Dictionary<string, int> scriptData = null)
    {
        var config = new GameConfig
        {
            StartPlayer = 1,
            Player1HeroCard = Cards.FromId(heroId),
            Player2HeroClass = CardClass.WARRIOR,
            Player1Deck = deck ?? Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player1ScriptDataNum1 = scriptData,
            SkipMulligan = true,
            FillDecks = false,
            Shuffle = false,
            History = true,
            RandomSeed = 17
        };
        var game = new Game(config);
        game.StartGame();
        var power = (HeroPower)Entity.FromCard(game.Player1, Cards.FromId(powerId));
        power[GameTag.ZONE] = (int)Zone.PLAY;
        game.Player1.Hero.HeroPower = power;
        BasicHeroPowerRules.EnrollPowerAuras(game.Player1, power);
        game.Player1.BaseMana = 10;
        game.Player1.UsedMana = 0;
        return game;
    }

    private static void TuralyonProof()
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 8).Append(Cards.FromId("EX1_298")).ToList();
        var game = DuelsGame("PVPDR_Hero_Turalyon", "PVPDR_SCH_Paladinp1", deck);
        var yeti = Summon(game.Player1, "CS2_182");
        yeti.Destroy();
        game.DeathProcessingAndAuraUpdate();

        // From Golden Light resurrects friendly minion with 1 Health remaining.
        bool ok = game.Process(HeroPowerTask.Any(game.Player1));
        var revived = game.Player1.BoardZone.Interactable.SingleOrDefault(m => m.Card.Id == "CS2_182");
        Check(ok && revived != null && revived.Health == 1, "From Golden Light resurrects with 1 Health remaining");

        // Royal Greatsword summons a Legendary from deck after hero attacks.
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Paladint1"));
        game.Process(HeroAttackTask.Any(game.Player1, game.Player2.Hero));
        Check(game.Player1.BoardZone.Interactable.Any(m => m.Card.Id == "EX1_298"),
            "Royal Greatsword summons Legendary minion from deck on hero attack");
    }

    private static void StelinaProof()
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_065"), 10).ToList(); // Voidwalker (Demon)
        var game = DuelsGame("PVPDR_Hero_Stelina", "PVPDR_SCH_DemonHunterp1", deck);
        var target = Summon(game.Player2, "CS2_189"); // 1/1 Elven Archer
        game.Process(HeroPowerTask.Any(game.Player1));
        Check(game.Player1.Hero.AttackDamage == 1, "Infernal Strike grants +1 Attack");
        game.Process(HeroAttackTask.Any(game.Player1, target));
        Check(game.Player1.HandZone.Any(c => c.Card.Id == "BT_175t"), "Infernal Strike adds Second Slice on minion kill");

        // Gift of the Legion: +1 Attack per minion died this turn (1 died) + Outcast return to hand.
        var gift = AddToHand(game.Player1, "PVPDR_035");
        Play(game, gift);
        Check(game.Player1.Hero.AttackDamage >= 2, "Gift of the Legion grants Attack for minion deaths");
        Check(game.Player1.HandZone.Any(c => c.Card.Id == "PVPDR_035"), "Gift of the Legion Outcast returns copy to hand");

        // Infernal Strike: expires at end of turn (does not grant Second Slice on later turns).
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        int slicesBefore = game.Player1.HandZone.Count(c => c.Card.Id == "BT_175t");
        var laterTarget = Summon(game.Player2, "CS2_189");
        Play(game, AddToHand(game.Player1, "CS2_106")); // Fiery War Axe
        game.Process(HeroAttackTask.Any(game.Player1, laterTarget));
        Check(game.Player1.HandZone.Count(c => c.Card.Id == "BT_175t") == slicesBefore,
            "Infernal Strike Second Slice trigger expires at end of turn");

        // Summoning Ritual: summons 3 Demons from deck Dormant for 2 turns.
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_DemonHuntert2"));
        var dormantDemons = game.Player1.BoardZone.Where(m => m.Card.Id == "CS2_065" && m.IsDormant).ToList();
        Check(dormantDemons.Count == 3, "Summoning Ritual summons 3 Dormant Demons from deck");
    }

    private static void MozakiProof()
    {
        var game = DuelsGame("PVPDR_Hero_Mozaki", "PVPDR_SCH_Magep3");
        // Wand of Dueling adds +1 Hero Power damage and loses 1 Durability after use.
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Maget3"));
        var target = Summon(game.Player2, "CS2_120"); // 2/3 -> 2 HP
        target.Health = 2;
        game.Process(HeroPowerTask.Any(game.Player1, target));
        Check(target.Zone == game.Player2.GraveyardZone, "Wand of Dueling boosts Wyrm Bolt to 2 damage");
        Check(game.Player1.BoardZone.Interactable.Any(m => m.Card.Id == "NEW1_012"), "Wyrm Bolt summons Mana Wyrm on kill");
        Check(game.Player1.Hero.Weapon.Damage == 1, "Wand of Dueling loses 1 Durability after Hero Power");

        // Infinite Arcane destroys deck and presents a real Discover choice of 3 destroyed cards next turn.
        game.Player1.UsedMana = 0;
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Maget5"));
        Check(game.Player1.DeckZone.Count == 0, "Infinite Arcane destroys deck");
        int handBefore = game.Player1.HandZone.Count;
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        Check(game.Player1.Choice != null && game.Player1.Choice.Choices.Count == 3,
            "Infinite Arcane opens a 3-card Discover choice on turn start");
        Check(game.Process(ChooseTask.Pick(game.Player1, game.Player1.Choice.Choices[0])),
            "Infinite Arcane Discover pick processes");
        Check(game.Player1.HandZone.Count == handBefore + 1 && game.Player1.HandZone.Any(c => c.Cost == 2),
            "Infinite Arcane draws chosen destroyed card with -2 Cost");

        // Elemental Learning (PVPDR_042): adds 3 random Elementals; -2 Cost only if an Elemental was played last turn.
        var elemGame = DuelsGame("PVPDR_Hero_Mozaki", "PVPDR_SCH_Magep3");
        foreach (var existing in elemGame.Player1.HandZone.ToList()) elemGame.Player1.HandZone.Remove(existing);
        Play(elemGame, AddToHand(elemGame.Player1, "PVPDR_042"));
        var baseElems = elemGame.Player1.HandZone.ToList();
        Check(baseElems.Count == 3 && baseElems.All(c => c.Card.IsRace(Race.ELEMENTAL)
            && !(c.AppliedEnchantments?.Any(e => e.Card.Id == "PVPDR_042e") ?? false)),
            "Elemental Learning without prior Elemental adds 3 un-discounted Elementals");

        elemGame.Player1.UsedMana = 0;
        Play(elemGame, AddToHand(elemGame.Player1, "UNG_205"), elemGame.Player2.Hero); // Glacial Shard (Elemental)
        Core2026Proof.End(elemGame);
        Core2026Proof.End(elemGame);
        foreach (var existing in elemGame.Player1.HandZone.ToList()) elemGame.Player1.HandZone.Remove(existing);
        Play(elemGame, AddToHand(elemGame.Player1, "PVPDR_042"));
        var discElems = elemGame.Player1.HandZone.ToList();
        Check(discElems.Count == 3 && discElems.All(c => c.Card.IsRace(Race.ELEMENTAL)
            && (c.AppliedEnchantments?.Any(e => e.Card.Id == "PVPDR_042e") ?? false)
            && c.Cost == Math.Max(0, c.Card.Cost - 2)),
            "Elemental Learning after playing Elemental last turn adds 3 Elementals discounted by (2)");
    }

    private static void IlluciaProof()
    {
        var game = DuelsGame("PVPDR_Hero_Illucia", "PVPDR_SCH_Priestp1");
        game.Player1.Hero.Damage = 5;
        int handBefore = game.Player1.HandZone.Count;
        game.Process(HeroPowerTask.Any(game.Player1, game.Player1.Hero));
        Check(game.Player1.Hero.Damage == 3 && game.Player1.HandZone.Count == handBefore + 1,
            "Shadow Mend heals 2 and draws when target is still damaged");

        // Fractured Spirits summons 2 copies and silences the original.
        var target = Summon(game.Player2, "CS2_125"); // Ironfur Grizzly (Taunt)
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Priestt1"), target);
        Check(game.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_125") == 2,
            "Fractured Spirits summons 2 copies");
        Check(target.IsSilenced, "Fractured Spirits silences the target minion");
    }

    private static void OmuProof()
    {
        var game = DuelsGame("PVPDR_Hero_Omu", "PVPDR_SCH_Druidp3");
        // Nature's Gifts: Choose One option 1 (+2 Attack).
        game.Process(HeroPowerTask.Any(game.Player1, null, 1));
        Check(game.Player1.Hero.AttackDamage == 2, "Nature's Gifts option 1 grants +2 Attack this turn");

        // Warden's Insight: Choose One option 2 summons Treants up to board cap.
        game.Process(PlayCardTask.Any(game.Player1, AddToHand(game.Player1, "PVPDR_SCH_Druidt2"), chooseOne: 2));
        Check(game.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "EX1_158t") == 7,
            "Warden's Insight option 2 fills board with Treants");

        // Marvelous Mycelium presents 3 sequential Discover choices of distinct Choose One cards and shuffles with CHOOSE_BOTH.
        int deckBefore = game.Player1.DeckZone.Count;
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Druidt5"));
        for (int pickIdx = 0; pickIdx < 3; pickIdx++)
        {
            Check(game.Player1.Choice != null && game.Player1.Choice.Choices.Count == 3,
                $"Marvelous Mycelium Discover #{pickIdx + 1} presents 3 choices");
            var offerIds = game.Player1.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id).ToList();
            Check(offerIds.Distinct().Count() == 3, $"Marvelous Mycelium Discover #{pickIdx + 1} offers 3 distinct cards");
            PlayerDecisionProof.Answer(game, game.Player1.Choice.Choices[0]);
        }
        Check(game.Player1.Choice == null
            && game.Player1.DeckZone.Count == deckBefore + 3
            && game.Player1.DeckZone.Count(c => c[GameTag.CHOOSE_BOTH] == 1) == 3,
            "Marvelous Mycelium shuffles 3 CHOOSE_BOTH cards into deck");

        // Regression: CHOOSE_BOTH transform Choose One cards (e.g. GIL_188) must use their dedicated combined form (GIL_188t3),
        // not run options[0] then overwrite it with options[1] (GIL_188t2).
        var scytheGame = DuelsGame("PVPDR_Hero_Omu", "PVPDR_SCH_Druidp3");
        var scythe = AddToHand(scytheGame.Player1, "GIL_188");
        scythe[GameTag.CHOOSE_BOTH] = 1;
        scythe[Playable.SequentialChooseBothTag] = 1;
        Play(scytheGame, scythe);
        var transformed = scytheGame.Player1.BoardZone.Interactable.Single();
        Check(transformed.Card.Id == "GIL_188t3" && transformed.AttackDamage == 4 && transformed.Health == 4
            && transformed.IsRush && transformed.HasTaunt,
            "CHOOSE_BOTH GIL_188 transforms into GIL_188t3 (4/4 Rush + Taunt), not GIL_188t2");

        // Regression: CHOOSE_BOTH BOT_422 (Tending Tauren) must run its dedicated PowerTask (summon two Treants then buff +1/+1).
        var taurenGame = DuelsGame("PVPDR_Hero_Omu", "PVPDR_SCH_Druidp3");
        var tauren = AddToHand(taurenGame.Player1, "BOT_422");
        tauren[GameTag.CHOOSE_BOTH] = 1;
        tauren[Playable.SequentialChooseBothTag] = 1;
        Play(taurenGame, tauren);
        var taurenBoard = taurenGame.Player1.BoardZone.Interactable.ToList();
        var treants = taurenBoard.Where(m => m.Card.Id == "EX1_158t").ToList();
        Check(taurenBoard.Count == 3 && treants.Count == 2 && treants.All(t => t.AttackDamage == 3 && t.Health == 3),
            "CHOOSE_BOTH BOT_422 summons two 3/3 Treants alongside Tending Tauren");

        // Herding Horn (PVPDR_SCH_Druidt6): after playing a Beast, summons a copy and loses 1 Durability; non-Beast ignored.
        var hornGame = DuelsGame("PVPDR_Hero_Omu", "PVPDR_SCH_Druidp3");
        Play(hornGame, AddToHand(hornGame.Player1, "PVPDR_SCH_Druidt6"));
        Check(hornGame.Player1.Hero.Weapon?.Card.Id == "PVPDR_SCH_Druidt6" && hornGame.Player1.Hero.Weapon.Durability == 3,
            "Herding Horn equips 0/3 weapon");
        Play(hornGame, AddToHand(hornGame.Player1, "CS2_231")); // Wisp (non-Beast)
        Check(hornGame.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_231") == 1
            && hornGame.Player1.Hero.Weapon.Damage == 0,
            "Herding Horn ignores non-Beast minions");
        Play(hornGame, AddToHand(hornGame.Player1, "CS2_120")); // River Crocolisk (Beast)
        Check(hornGame.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "CS2_120") == 2
            && hornGame.Player1.Hero.Weapon.Damage == 1,
            "Herding Horn summons a copy of played Beast and loses 1 Durability");
    }

    private static void LilianProof()
    {
        var game = DuelsGame("PVPDR_Hero_Lilian", "PVPDR_SCH_Roguep1");
        // Play a card first so Combo is active for Roguish Maneuvers -> 2/2 Dagger.
        Play(game, AddToHand(game.Player1, "CS2_189"), game.Player2.Hero);
        game.Process(HeroPowerTask.Any(game.Player1));
        Check(game.Player1.Hero.Weapon?.Card.Id == "AT_132_ROGUEt" && game.Player1.Hero.Weapon.AttackDamage == 2,
            "Roguish Maneuvers Combo equips 2/2 Dagger");

        // Deadly Weapons 101 buffs weapon +2/+2 and Poisonous on Combo.
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Roguet2"));
        Check(game.Player1.Hero.Weapon.AttackDamage == 4 && game.Player1.Hero.Weapon.Poisonous,
            "Deadly Weapons 101 Combo grants +2/+2 and Poisonous");

        // Next turn: Ace in the Hole copies cards played last turn.
        Core2026Proof.End(game);
        Core2026Proof.End(game);
        foreach (var existing in game.Player1.HandZone.ToList()) game.Player1.HandZone.Remove(existing);
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Roguet1"));
        Check(game.Player1.HandZone.Any(c => c.Card.Id == "CS2_189")
            && game.Player1.HandZone.Any(c => c.Card.Id == "PVPDR_SCH_Roguet2"),
            "Ace in the Hole copies cards played on previous turn");
    }

    private static void SlateProof()
    {
        var game = DuelsGame("PVPDR_Hero_Slate", "PVPDR_SCH_Hunterp1");
        var beast = Summon(game.Player1, "CS2_120"); // 2/3 Beast
        game.Process(HeroPowerTask.Any(game.Player1));
        Check(game.Player2.Hero.Damage == 2 && beast.AttackDamage == 3,
            "Survival Training deals 2 to enemy hero and gives friendly minion +1 Attack");

        // Slate's Syringe steals up to 4/4 from enemy minion and gives to friendly Beast.
        var enemy = Summon(game.Player2, "CS2_182"); // 4/5 Yeti
        Play(game, AddToHand(game.Player1, "PVPDR_036"), enemy);
        Check(enemy.AttackDamage == 0 && enemy.Health == 1 && beast.AttackDamage == 7 && beast.Health == 7,
            "Slate's Syringe steals 4/4 and gives it to friendly Beast");

        // Bonecrusher Deathrattle summons 2 other Deathrattle minions that died.
        var dr1 = Summon(game.Player1, "FP1_001"); // Zombie Chow (Deathrattle)
        var dr2 = Summon(game.Player1, "FP1_002"); // Haunted Creeper (Deathrattle)
        dr1.Destroy(); dr2.Destroy();
        game.DeathProcessingAndAuraUpdate();
        var bc = Summon(game.Player1, "PVPDR_SCH_Huntert2");
        bc.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(game.Player1.BoardZone.Interactable.Any(m => m.Card.Id == "FP1_001")
            && game.Player1.BoardZone.Interactable.Any(m => m.Card.Id == "FP1_002"),
            "Bonecrusher summons 2 other friendly Deathrattle minions that died");
    }

    private static void SyringeDamagedBeastProof()
    {
        // A damaged Beast keeps its Damage when it gains stolen Health (BaseHealth, not the Health setter).
        var game = DuelsGame("PVPDR_Hero_Slate", "PVPDR_SCH_Hunterp1");
        var beast = Summon(game.Player1, "CS2_120"); // 2/3 Beast
        beast.Damage = 1;
        var enemy = Summon(game.Player2, "CS2_182"); // 4/5 Yeti
        Play(game, AddToHand(game.Player1, "PVPDR_036"), enemy);
        Check(enemy.AttackDamage == 0 && enemy.Health == 1, "Syringe (damaged beast): steals 4/4 from the enemy");
        Check(beast.AttackDamage == 6 && beast.BaseHealth == 7 && beast.Damage == 1 && beast.Health == 6,
            "Syringe (damaged beast): Beast gains max Health without healing its Damage (got " + beast.BaseHealth + "/" + beast.Health + ", damage " + beast.Damage + ")");
    }

    private static void WillowProof()
    {
        var game = DuelsGame("PVPDR_Hero_Willow", "PVPDR_SCH_Warlockp3",
            scriptData: new Dictionary<string, int> { ["PVPDR_SCH_Warlockt5"] = 3 });
        // Impish Aid buffs summoned Demons +2/+2.
        Play(game, AddToHand(game.Player1, "PVPDR_022"));
        Play(game, AddToHand(game.Player1, "EX1_319")); // 3/2 Flame Imp
        var imp = game.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "EX1_319");
        Check(imp.AttackDamage == 5 && imp.Health == 4, "Impish Aid gives summoned Demon +2/+2");

        // Demonology 101 destroys all minions and triggers Soulcial Studies passive (summons 3/2 Flame Imp).
        Summon(game.Player2, "CS2_182");
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Warlockt4"));
        Check(game.Player2.BoardZone.Interactable.Count() == 0, "Demonology 101 destroys enemy minions");
        Check(game.Player1.BoardZone.Interactable.Any(m => m.Card.Id == "EX1_319"),
            "Soulcial Studies passive summons Flame Imp when playing Soul Fragment creator");

        // Soulcial Studies: triggers on Marrowslicer (SCH_252), does NOT trigger on Raise Dead (SCH_514).
        game.Player1.UsedMana = 0;
        int impsBefore = game.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "EX1_319");
        Play(game, AddToHand(game.Player1, "SCH_514"));
        Check(game.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "EX1_319") == impsBefore,
            "Soulcial Studies does NOT trigger on Raise Dead (SCH_514)");
        Play(game, AddToHand(game.Player1, "SCH_252"));
        Check(game.Player1.BoardZone.Interactable.Count(m => m.Card.Id == "EX1_319") == impsBefore + 1,
            "Soulcial Studies triggers on Marrowslicer (SCH_252)");

        // Dark Arts: presents a choice of up to 3 hand cards, discards the chosen one, then draws a card.
        var darkGame = DuelsGame("PVPDR_Hero_Willow", "PVPDR_SCH_Warlockp2");
        int handBeforeDark = darkGame.Player1.HandZone.Count;
        Check(darkGame.Process(HeroPowerTask.Any(darkGame.Player1)), "Dark Arts hero power opens choice");
        Check(darkGame.Player1.Choice != null && darkGame.Player1.Choice.Choices.Count == 3,
            "Dark Arts presents 3 cards from hand");
        Check(darkGame.Process(ChooseTask.Pick(darkGame.Player1, darkGame.Player1.Choice.Choices[0])),
            "Dark Arts choice pick processes");
        Check(darkGame.Player1.NumDiscardedThisGame == 1 && darkGame.Player1.HandZone.Count == handBeforeDark,
            "Dark Arts discards chosen card and draws 1 card");

        // Demonizer reads TAG_SCRIPT_DATA_NUM_1 = 3 from GameConfig.
        game.Player1.UsedMana = 0;
        foreach (var existing in game.Player1.HandZone.ToList()) game.Player1.HandZone.Remove(existing);
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Warlockt5"));
        Check(game.Player1.HandZone.Count == 3 && game.Player1.HandZone.All(c => c.Card.IsRace(Race.DEMON)),
            "Demonizer adds 3 discounted Demons using run script data");

        // Killmox, the Banished One (PVPDR_SCH_Warlockt2): returns to hand on discard, scales on summon + live discard.
        var kmGame = DuelsGame("PVPDR_Hero_Willow", "PVPDR_SCH_Warlockp3");
        var kmHand = AddToHand(kmGame.Player1, "PVPDR_SCH_Warlockt2");
        SabberStoneCore.Actions.Generic.DiscardBlock(kmGame.Player1, kmHand);
        var kmReturned = kmGame.Player1.HandZone.SingleOrDefault(c => c.Card.Id == "PVPDR_SCH_Warlockt2");
        Check(kmReturned != null, "Killmox returns to hand when discarded");
        Play(kmGame, kmReturned);
        var kmBoard = kmGame.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_SCH_Warlockt2");
        Check(kmBoard.AttackDamage == 4 && kmBoard.BaseHealth == 4,
            $"Killmox (base 3/3) gets +1/+1 from prior discard on summon (got {kmBoard.AttackDamage}/{kmBoard.BaseHealth})");
        SabberStoneCore.Actions.Generic.DiscardBlock(kmGame.Player1, AddToHand(kmGame.Player1, "CS2_231"));
        Check(kmBoard.AttackDamage == 5 && kmBoard.BaseHealth == 5,
            $"Killmox gains +1/+1 when a friendly card is discarded while in play (got {kmBoard.AttackDamage}/{kmBoard.BaseHealth})");
    }

    private static void FireheartProof()
    {
        var game = DuelsGame("PVPDR_Hero_Fireheart", "PVPDR_SCH_Shamanp1");
        game.Process(HeroPowerTask.Any(game.Player1));
        Check(game.Player1.BoardZone.Interactable.Count(m => m.IsRace(Race.TOTEM)) == 1,
            "Totemic Power summons a basic Totem");

        // Fluctuating Totem evolves adjacent minion at end of turn and loses Stealth at start of next turn.
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Shamant2"));
        var totem = game.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_SCH_Shamant2");
        Check(totem.HasStealth, "Fluctuating Totem starts with Stealth");
        Play(game, AddToHand(game.Player1, "CS2_189"), game.Player2.Hero); // 1-cost
        Core2026Proof.End(game);
        Check(game.Player1.BoardZone.Interactable.Any(m => m.Id != totem.Id && m.Card.Cost == 2),
            "Fluctuating Totem evolves adjacent 1-cost minion to 2-cost");
        Core2026Proof.End(game);
        Check(!totem.HasStealth, "Fluctuating Totem loses Stealth after 1 turn");
    }

    private static void RattlegoreProof()
    {
        var game = DuelsGame("PVPDR_Hero_Rattlegore", "PVPDR_SCH_Warriorp1");
        var survivor = Summon(game.Player1, "CS2_182"); // 4/5
        game.Process(HeroPowerTask.Any(game.Player1, survivor));
        Check(survivor.Damage == 1 && survivor.AttackDamage == 6,
            "No Guts, No Glory deals 1 and gives +2 Attack when minion survives");

        game.Player1.Hero.HeroPower.IsExhausted = false;
        var fragile = Summon(game.Player2, "CS2_189"); // 1/1
        game.Process(HeroPowerTask.Any(game.Player1, fragile));
        Check(fragile.Zone == game.Player2.GraveyardZone && game.Player1.Hero.Armor == 2,
            "No Guts, No Glory grants 2 Armor when minion dies");

        // Spiked Arms deals 1 damage and gives +2 Attack to summoned minion.
        Play(game, AddToHand(game.Player1, "PVPDR_SCH_Warriort2"));
        Play(game, AddToHand(game.Player1, "CS2_182"));
        var spawned = game.Player1.BoardZone.Interactable.Last(m => m.Card.Id == "CS2_182");
        Check(spawned.Damage == 1 && spawned.AttackDamage == 6,
            "Spiked Arms deals 1 damage and gives +2 Attack after summon");

        // Auto-Armaments (PVPDR_SCH_Warriort1): whenever this takes damage, draw a minion and give it +1/+1.
        var autoGame = DuelsGame("PVPDR_Hero_Rattlegore", "PVPDR_SCH_Warriorp1");
        Play(autoGame, AddToHand(autoGame.Player1, "PVPDR_SCH_Warriort1"));
        var autoArm = autoGame.Player1.BoardZone.Interactable.Single(m => m.Card.Id == "PVPDR_SCH_Warriort1");
        int handBeforeAuto = autoGame.Player1.HandZone.Count;
        int deckBeforeAuto = autoGame.Player1.DeckZone.Count;
        var beforeIds = autoGame.Player1.HandZone.Select(c => c.Id).ToHashSet();
        autoGame.Process(HeroPowerTask.Any(autoGame.Player1, autoArm)); // deals 1 damage to Auto-Armaments
        var drawnAuto = autoGame.Player1.HandZone.FirstOrDefault(c => !beforeIds.Contains(c.Id)) as Minion;
        Check(autoGame.Player1.HandZone.Count == handBeforeAuto + 1 && autoGame.Player1.DeckZone.Count == deckBeforeAuto - 1
            && drawnAuto != null && drawnAuto.AttackDamage == drawnAuto.Card.ATK + 1 && drawnAuto.BaseHealth == drawnAuto.Card.Health + 1,
            "Auto-Armaments draws a minion and gives it +1/+1 when taking damage");
    }
}
