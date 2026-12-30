using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.CardSets.Client.Adventures;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

// A Cavalcade of Brawls! (8 non-Warrior classes: Druid, Hunter, Mage, Paladin, Priest, Rogue, Shaman, Warlock).
internal static class CavalcadeBrawlProof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "cavalcade: " + message);

    private static Game StartMatch(CardClass p1, CardClass p2, List<string> p1Deck, List<string> p2Deck, int seed = 100, bool shuffle = false)
    {
        var config = new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = p1,
            Player2HeroClass = p2,
            Player1HeroCard = Cards.FromId(CavalcadeBrawlRules.BaseHeroForClass(p1)),
            Player2HeroCard = Cards.FromId(CavalcadeBrawlRules.BaseHeroForClass(p2)),
            Player1Deck = p1Deck.Select(Cards.FromId).ToList(),
            Player2Deck = p2Deck.Select(Cards.FromId).ToList(),
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Shuffle = shuffle,
            SkipMulligan = true,
            History = true,
            RandomSeed = seed,
            PreOpeningSetup = g => CavalcadeBrawlRules.SetupEncounter(g, p1, p2),
        };
        var game = new Game(config);
        game.StartGame();
        return game;
    }

    private static void AdvanceToTurn(Game game, int targetTurns)
    {
        int guard = 0;
        while (game.State == State.RUNNING && game.Turn < targetTurns && guard++ < 40)
        {
            if (game.CurrentPlayer.Choice != null)
                game.Process(ChooseTask.Pick(game.CurrentPlayer, game.CurrentPlayer.Choice.Choices[0]));
            game.Process(EndTurnTask.Any(game.CurrentPlayer));
        }
    }

    [GroupProof("cavalcade-brawl")]
    internal static void Run()
    {
        DeckBuilderCoversAllEightClassesAndExcludesWarrior();
        DruidIdolsOfAzeroth();
        HunterRandomonium();
        MageTooManyPortals();
        PaladinServantOfYoggSaron();
        PriestCloneball();
        RogueValeerasBag();
        ShamanPartyPortals();
        WarlockShiftCon();
        CrossBrawlIsolation();
        Console.WriteLine("PASS A Cavalcade of Brawls! (all 8 classes + Partygoers + Offensive Play + cross-brawl isolation)");
    }

    private static void DeckBuilderCoversAllEightClassesAndExcludesWarrior()
    {
        Check(CavalcadeBrawlRules.SupportedClasses.Count == 8, "exact 8 supported classes");
        Check(!CavalcadeBrawlRules.IsSupportedClass(CardClass.WARRIOR), "Warrior (Banana Brawl!) must be excluded");
        var poolPolicy = OfflinePoolPolicy.Load();
        foreach (CardClass cls in CavalcadeBrawlRules.SupportedClasses)
        {
            for (int seed = 40; seed < 50; seed++)
            {
                var deck = CavalcadeBrawlRules.BuildDeck(cls, new Random(seed));
                Check(deck.Count == 30, cls + " deck must have 30 cards, got " + deck.Count);
                foreach (string id in deck)
                {
                    Card card = Cards.FromId(id);
                    Check(card != null && card.Implemented, cls + " deck card " + id + " must be implemented");
                    if (card.Collectible)
                    {
                        Check(poolPolicy.AllowsCard(card), cls + " deck card " + id + " must belong to active offline pool (no unreleased meta sets)");
                        Check(!GenerationBans.DraftExcluded(card), cls + " deck card " + id + " must respect GenerationBans.DraftExcluded");
                        Check(id != "YOG_530" && id != "BOT_914" && id != "DAL_800" && id != "TOY_700",
                            cls + " deck card " + id + " must exclude deck-builder / anomaly Start-of-Game Legendaries");
                    }
                }
            }
        }
        var druid = CavalcadeBrawlRules.BuildDeck(CardClass.DRUID, new Random(1));
        Check(druid.All(id => id == "LOE_115"), "Druid deck is 30x Raven Idol");
        var mage = CavalcadeBrawlRules.BuildDeck(CardClass.MAGE, new Random(1));
        Check(mage.Count(id => id == "GVG_003") == 23, "Mage deck has 23x Unstable Portal");
        var warlock = CavalcadeBrawlRules.BuildDeck(CardClass.WARLOCK, new Random(1));
        Check(warlock.Count(id => id == "OG_123") == 20, "Warlock deck has 20x Shifter Zerus");
        var priest = CavalcadeBrawlRules.BuildDeck(CardClass.PRIEST, new Random(1));
        Check(priest.Count(id => id == "TB_Superfriends001") == 2, "Priest deck has 2x Offensive Play");
        var legendGroups = priest.Where(id => id != "TB_Superfriends001").GroupBy(id => id).ToList();
        Check(legendGroups.Count == 7 && legendGroups.All(g => g.Count() == 4), "Priest deck has 7 distinct Legendaries x4");
    }

    private static void DruidIdolsOfAzeroth()
    {
        var deck = CavalcadeBrawlRules.BuildDeck(CardClass.DRUID, new Random(7));
        var game = StartMatch(CardClass.DRUID, CardClass.MAGE, deck, CavalcadeBrawlRules.BuildDeck(CardClass.MAGE, new Random(8)));
        var idol = game.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "LOE_115");
        Check(idol != null, "Druid starts with Raven Idol in hand");
        Check(game.Process(PlayCardTask.Any(game.Player1, idol, null, chooseOne: 1)), "Druid plays Raven Idol Choose One option");
        Check(game.Player1.Choice != null && game.Player1.Choice.Choices.Count > 0, "Raven Idol offers Discover choices");
    }

    private static void HunterRandomonium()
    {
        // High-cost cards so randomization visibly drops costs below printed cost while keeping >= 1; 0-cost stays 0.
        var p1Deck = new List<string> { "CS2_231", "CS2_222", "CS2_222", "CS2_222", "CS2_222" };
        while (p1Deck.Count < 30) p1Deck.Add("CS2_222"); // Stormwind Champion (7 Mana) + Wisp (0 Mana)
        var p2Deck = Enumerable.Repeat("CS2_182", 30).ToList();
        var game = StartMatch(CardClass.HUNTER, CardClass.DRUID, p1Deck, p2Deck, seed: 314);
        var wisp = game.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "CS2_231");
        Check(wisp != null && wisp.Cost == 0, "Randomonium keeps 0-Cost cards at 0");
        var champions = game.Player1.HandZone.Where(c => c.Card.Id == "CS2_222").ToList();
        Check(champions.Count > 0 && champions.All(c => c.Cost >= 1 && c.Cost <= 7), "Randomonium rolls 7-Cost cards in [1..7]");
        Check(champions.Any(c => c.Cost < 7), "Randomonium actually reduces at least one 7-Cost card on turn 1");

        // Advance to Hunter's next turn and confirm costs stay in [1..7] without stacking negative.
        AdvanceToTurn(game, 3);
        var nextChamps = game.Player1.HandZone.Where(c => c.Card.Id == "CS2_222").ToList();
        Check(nextChamps.All(c => c.Cost >= 1 && c.Cost <= 7), "Randomonium re-rolls cleanly on turn 3");
    }

    private static void MageTooManyPortals()
    {
        var deck = Enumerable.Repeat("GVG_003", 30).ToList();
        var game = StartMatch(CardClass.MAGE, CardClass.DRUID, deck, Enumerable.Repeat("LOE_115", 30).ToList());
        AdvanceToTurn(game, 3); // 2 Mana
        var portal = game.Player1.HandZone.First(c => c.Card.Id == "GVG_003");
        int handBefore = game.Player1.HandZone.Count;
        Check(game.Process(PlayCardTask.Any(game.Player1, portal)), "Mage casts Unstable Portal");
        Check(game.Player1.HandZone.Count == handBefore, "Unstable Portal replaces itself with a random discounted minion");
    }

    private static void PaladinServantOfYoggSaron()
    {
        var p1Deck = Enumerable.Repeat("CS2_231", 30).ToList(); // 0-Mana Wisp
        var p2Deck = Enumerable.Repeat("CS2_182", 30).ToList();
        var game = StartMatch(CardClass.PALADIN, CardClass.DRUID, p1Deck, p2Deck, seed: 55);
        int historyBefore = game.PowerHistory.Full.Count;
        var wisp = game.Player1.HandZone.First(c => c.Card.Id == "CS2_231");
        Check(game.Process(PlayCardTask.Any(game.Player1, wisp)), "Paladin plays minion");
        bool castRandomSpell = game.PowerHistory.Full.Skip(historyBefore)
            .OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Any(b => b.BlockType == BlockType.TRIGGER);
        Check(castRandomSpell, "TB_YoggServant_Enchant triggered on minion play");
    }

    private static void PriestCloneball()
    {
        // Use 6-Mana Legendary (EX1_016 Sylvanas or EX1_558 Harrison / EX1_116 Leeroy / EX1_012 Bloodmage Thalnos).
        var p1Deck = Enumerable.Repeat("EX1_016", 28).Concat(new[] { "TB_Superfriends001", "TB_Superfriends001" }).ToList();
        var p2Deck = Enumerable.Repeat("CS2_182", 30).ToList();
        var game = StartMatch(CardClass.PRIEST, CardClass.DRUID, p1Deck, p2Deck, seed: 19);

        // Turn 1: TB_Superfriends002e guarantees Offensive Play in hand.
        var offensivePlay = game.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "TB_Superfriends001");
        Check(offensivePlay != null, "Priest receives Offensive Play on turn 1");

        // Give Priest enough mana on turn 3 (3 Mana) so a 6-Mana Sylvanas discounted by 3 is playable.
        AdvanceToTurn(game, 5); // Priest's turn 3 (3 Mana) -> also draws 2nd Offensive Play!
        Check(game.Player1.HandZone.Count(c => c.Card.Id == "TB_Superfriends001") >= 2, "Priest receives second Offensive Play on turn 3");

        var sylv = game.Player1.HandZone.First(c => c.Card.Id == "EX1_016");
        int baseCost = sylv.Card.Cost;
        var spell = game.Player1.HandZone.First(c => c.Card.Id == "TB_Superfriends001");
        Check(game.Process(PlayCardTask.Any(game.Player1, spell)), "Priest casts Offensive Play");
        Check(sylv.Cost == Math.Max(0, baseCost - 3), "Offensive Play discounts Legendary in hand by 3");

        // Advance to enough mana if needed, then play Sylvanas and verify remaining copies in hand & deck stay discounted by 3.
        while (game.Player1.RemainingMana < sylv.Cost && game.State == State.RUNNING)
            AdvanceToTurn(game, game.Turn + 2);
        Check(game.Process(PlayCardTask.Any(game.Player1, sylv)), "Priest plays discounted Legendary");

        var otherHandCopy = game.Player1.HandZone.FirstOrDefault(c => c.Card.Id == "EX1_016");
        var otherDeckCopy = game.Player1.DeckZone.FirstOrDefault(c => c.Card.Id == "EX1_016");
        Check(otherHandCopy != null && otherHandCopy.Cost == Math.Max(0, baseCost - 3), "Other copies in hand keep permanent (3) discount");
        Check(otherDeckCopy != null && otherDeckCopy.Cost == Math.Max(0, baseCost - 3), "Other copies in deck keep permanent (3) discount");
    }

    private static void RogueValeerasBag()
    {
        // 1-Mana spells (CS2_072 Backstab = 0, EX1_144 Shadowstep = 0, CS2_073 Cold Blood = 1, CS2_024 Frostbolt = 2).
        var p1Deck = Enumerable.Repeat("CS2_024", 30).ToList(); // 2-Mana Frostbolt
        var p2Deck = Enumerable.Repeat("CS2_182", 30).ToList();
        var game = StartMatch(CardClass.ROGUE, CardClass.DRUID, p1Deck, p2Deck, seed: 77);
        AdvanceToTurn(game, 3); // 2 Mana
        var frostbolt = game.Player1.HandZone.First(c => c.Card.Id == "CS2_024");
        Check(game.Player1.BoardZone.Count == 0, "Rogue starts with empty board");
        Check(game.Process(PlayCardTask.Any(game.Player1, frostbolt, game.Player2.Hero)), "Rogue casts 2-Mana Frostbolt");
        Check(game.Player1.BoardZone.Count == 1, "Valeera's Bag summons a minion after casting a spell");
        Check(game.Player1.BoardZone[0].Card.Cost == 2, "Summoned minion matches spell cost (2), got " + game.Player1.BoardZone[0].Card.Cost);
    }

    private static void ShamanPartyPortals()
    {
        var p1Deck = Enumerable.Repeat("TB_KaraPortal_001", 30).ToList();
        var p2Deck = Enumerable.Repeat("CS2_182", 30).ToList();
        var game = StartMatch(CardClass.SHAMAN, CardClass.DRUID, p1Deck, p2Deck, seed: 91);

        // Starting Untouchable Mediva reduces 3-Mana Party Portal! to 2 Mana.
        Check(game.Player1.BoardZone.Count == 1 && CavalcadeBrawlCards.MedivaIds.Contains(game.Player1.BoardZone[0].Card.Id),
            "Shaman starts with a Mediva on board");
        Check(game.Player1.BoardZone[0][GameTag.UNTOUCHABLE] == 1, "Mediva is Untouchable");
        var portal = game.Player1.HandZone.First(c => c.Card.Id == "TB_KaraPortal_001");
        Check(portal.Cost == 2, "Mediva reduces 3-Mana Party Portal! to 2 Mana, got " + portal.Cost);

        // Cast Party Portal! on turn 2 (game turn 3) -> summons a Partygoer.
        AdvanceToTurn(game, 3);
        Check(game.Process(PlayCardTask.Any(game.Player1, portal)), "Shaman casts discounted Party Portal!");
        Check(game.Player1.BoardZone.Count >= 2, "Party Portal! summons a Partygoer alongside the Mediva");

        // Directly verify Partygoer mechanics: Party Elemental (KARA_13_20), Romulo (KARA_13_23), Mime (KARA_13_22), Red Riding Hood (KARA_13_19).
        var partyGame = StartMatch(CardClass.SHAMAN, CardClass.DRUID,
            new List<string> { "KARA_13_20", "KARA_13_22", "KARA_13_23", "KARA_13_19" }.Concat(Enumerable.Repeat("CS2_182", 26)).ToList(),
            Enumerable.Repeat("CS2_182", 30).ToList(), seed: 5);
        AdvanceToTurn(partyGame, 11); // 6 Mana
        // Play Party Elemental -> spawns 2x TB_KaraPortals_003.
        var pe = partyGame.Player1.HandZone.First(c => c.Card.Id == "KARA_13_20");
        Check(partyGame.Process(PlayCardTask.Any(partyGame.Player1, pe)), "Play Party Elemental");
        Check(partyGame.Player1.BoardZone.Count(m => m.Card.Id == "TB_KaraPortals_003") == 2, "Party Elemental summons 2 party tokens");

        // Next turn: damage Shaman hero, play Romulo -> heals 3 at end of turn.
        AdvanceToTurn(partyGame, 13);
        partyGame.Player1.Hero.Damage = 10;
        var romulo = partyGame.Player1.HandZone.First(c => c.Card.Id == "KARA_13_23");
        Check(partyGame.Process(PlayCardTask.Any(partyGame.Player1, romulo)), "Play Romulo");
        int dmgBefore = partyGame.Player1.Hero.Damage;
        partyGame.Process(EndTurnTask.Any(partyGame.Player1));
        Check(partyGame.Player1.Hero.Damage == dmgBefore - 3, "Romulo heals hero for 3 at end of turn");

        // Verify Mime starts silenced & Red Riding Hood Deathrattle applies CANT_ATTACK until turn end.
        var hoodGame = StartMatch(CardClass.SHAMAN, CardClass.DRUID,
            new List<string> { "KARA_13_19", "KARA_13_22" }.Concat(Enumerable.Repeat("CS2_182", 28)).ToList(),
            Enumerable.Repeat("CS2_182", 30).ToList(), seed: 11);
        AdvanceToTurn(hoodGame, 9); // 5 Mana
        var mime = hoodGame.Player1.HandZone.First(c => c.Card.Id == "KARA_13_22");
        Check(hoodGame.Process(PlayCardTask.Any(hoodGame.Player1, mime)), "Play Mime");
        Check(hoodGame.Player1.BoardZone.Any(m => m.Card.Id == "KARA_13_22" && m[GameTag.SILENCED] == 1), "Mime is always silenced");
        AdvanceToTurn(hoodGame, 11);
        var hood = hoodGame.Player1.HandZone.First(c => c.Card.Id == "KARA_13_19");
        Check(hoodGame.Process(PlayCardTask.Any(hoodGame.Player1, hood)), "Play Red Riding Hood");
        hoodGame.Process(EndTurnTask.Any(hoodGame.Player1)); // Player 2's turn
        var yeti = hoodGame.Player2.HandZone.First(c => c.Card.Id == "CS2_182");
        hoodGame.Process(PlayCardTask.Any(hoodGame.Player2, yeti));
        var hoodMinion = hoodGame.Player1.BoardZone.First(m => m.Card.Id == "KARA_13_19");
        hoodMinion.Destroy();
        hoodGame.DeathProcessingAndAuraUpdate();
        Check(hoodGame.Player2.Hero[GameTag.CANT_ATTACK] == 1, "Red Riding Hood Deathrattle sets CANT_ATTACK on enemy hero");
        Check(hoodGame.Player2.BoardZone.First(m => m.Card.Id == "CS2_182")[GameTag.CANT_ATTACK] == 1,
            "Red Riding Hood Deathrattle sets CANT_ATTACK on enemy minions");
        hoodGame.Process(EndTurnTask.Any(hoodGame.Player2));
        Check(hoodGame.Player2.Hero[GameTag.CANT_ATTACK] == 0, "Saddened expires at end of turn");
    }

    private static void WarlockShiftCon()
    {
        var deck = Enumerable.Repeat("OG_123", 30).ToList();
        var game = StartMatch(CardClass.WARLOCK, CardClass.DRUID, deck, Enumerable.Repeat("LOE_115", 30).ToList(), seed: 404);
        AdvanceToTurn(game, 3);
        Check(game.Player1.HandZone.Any(c => c.Card.Id != "OG_123"), "Shifter Zerus transforms in hand on Warlock's turn");
    }

    private static void CrossBrawlIsolation()
    {
        // Rogue (Valeera's Bag) vs Shaman (Party Portals!): casting a spell on Rogue summons a minion for Rogue only;
        // Shaman gets a Mediva and portal discount without triggering Valeera's Bag.
        var game = StartMatch(CardClass.ROGUE, CardClass.SHAMAN,
            Enumerable.Repeat("CS2_024", 30).ToList(),
            Enumerable.Repeat("TB_KaraPortal_001", 30).ToList(), seed: 202);
        Check(game.Player1.BoardZone.Count == 0, "Rogue does not get Shaman's Mediva");
        Check(game.Player2.BoardZone.Count == 1 && CavalcadeBrawlCards.MedivaIds.Contains(game.Player2.BoardZone[0].Card.Id),
            "Shaman gets Mediva independently");
        Check(game.Player2.HandZone.First(c => c.Card.Id == "TB_KaraPortal_001").Cost == 2, "Shaman's portal is discounted");
        AdvanceToTurn(game, 4); // Shaman's turn 2 (2 Mana)
        var shamanPortal = game.Player2.HandZone.First(c => c.Card.Id == "TB_KaraPortal_001");
        int rogueBoardBefore = game.Player1.BoardZone.Count;
        Check(game.Process(PlayCardTask.Any(game.Player2, shamanPortal)), "Shaman casts Party Portal!");
        Check(game.Player1.BoardZone.Count == rogueBoardBefore, "Shaman's spell does not trigger Rogue's Valeera's Bag");
    }
}
