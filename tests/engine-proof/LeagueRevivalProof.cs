using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// The League of Explorers: Revived! (Adventure 581, Scenario 3458): Madame Lazul (DAL_729) and all 5 boss encounters.
internal static class LeagueRevivalProof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "league revival: " + message);

    private static Game StartEncounter(string p2Hero, int p2Health = 30, bool coop = false,
        string[] p2Board = null, string[] p1Deck = null, string[] p2Deck = null, int seed = 17)
    {
        var config = new GameConfig {
            StartPlayer = 1,
            Player1HeroClass = CardClass.DRUID,
            Player1HeroCard = Cards.FromId("TB_LEAGUE_REVIVAL_Elise"),
            Player1StartingHealth = 30,
            Player1Deck = (p1Deck ?? Enumerable.Repeat("CS2_182", 20)).Select(Cards.FromId).ToList(),
            Player2HeroClass = Cards.FromId(p2Hero).Class == CardClass.INVALID ? CardClass.NEUTRAL : Cards.FromId(p2Hero).Class,
            Player2HeroCard = Cards.FromId(p2Hero),
            Player2StartingHealth = p2Health,
            Player2Deck = (p2Deck ?? Enumerable.Repeat("CS2_120", 20)).Select(Cards.FromId).ToList(),
            Player2StartingBoard = p2Board,
            Shuffle = false, SkipMulligan = true, History = true, RandomSeed = seed, SkipCoin = true, Coop = coop,
        };
        var game = new Game(config);
        game.StartGame();
        return game;
    }

    private static void GiveMana(Controller c, int mana = 10)
    {
        c.BaseMana = mana;
        c.UsedMana = 0;
    }

    private static void MadameLazul()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_Terraviss");
        GiveMana(game.Player1);
        new SummonTask("ULD_309").Process(game, game.Player1, game.Player1.Hero, null);
        foreach (var e in game.Player2.HandZone.ToList()) game.Player2.HandZone.Remove(e);
        string[] oppCards = { "CS2_029", "CS2_024", "EX1_277" };
        foreach (string id in oppCards)
            Generic.AddHandPhase(game.Player2, Entity.FromCard(game.Player2, Cards.FromId(id)));
        int oppBefore = game.Player2.HandZone.Count;

        var lazul = Entity.FromCard(game.Player1, Cards.FromId("DAL_729"));
        Generic.AddHandPhase(game.Player1, lazul);
        int handBefore = game.Player1.HandZone.Count;

        game.Process(PlayCardTask.Minion(game.Player1, (IPlayable)lazul, 0));
        var view = game.GetPendingDecisions().FirstOrDefault();
        Check(view != null && view.Options.Count == 3,
            $"Madame Lazul opens a 3-card Discover decision (options={(view == null ? "null" : view.Options.Count.ToString())})");
        var answer = new SabberStoneCore.Model.Decisions.DecisionAnswer(view.Id, view.ControllerId, new[] { view.Options[0].OptionId });
        Check(game.TryAnswer(answer, out string err), "Madame Lazul Discover answer accepted: " + err);
        Check(!game.Resolution.HasSuspendedEffect, "Madame Lazul suspended decision clears after answer");

        Check(game.Player2.HandZone.Count == oppBefore, "Madame Lazul copies without removing from opponent hand");
        Check(game.Player1.HandZone.Count == handBefore,
            $"Madame Lazul adds 1 discovered copy to player hand (before={handBefore}, after={game.Player1.HandZone.Count}, cards={string.Join(",", game.Player1.HandZone.Select(e => e.Card.Id))})");
        var copied = game.Player1.HandZone.LastOrDefault(e => oppCards.Contains(e.Card.Id));
        Check(copied != null, "Madame Lazul discovered card matches opponent hand");
        Check(copied != null && copied.Cost == Math.Max(0, copied.Card.Cost - 1),
            $"Madame Lazul triggers Dwarven Archaeologist Discover discount (base={copied?.Card.Cost}, actual={copied?.Cost})");
    }

    private static void Terraviss()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_Terraviss", 30);
        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        Check(game.Player2.Hero.Weapon == null, "Terraviss starts unarmed");

        var allowed = Cards.RandomPool(game, PoolDestination.Other, game.Player2.Hero.HeroPower, game.Player2).All
            .Where(c => c.Collectible && c.Type == CardType.WEAPON && c.Implemented)
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Distinct(CardIdentity.Comparer)
            .Select(c => c.Id)
            .ToHashSet(StringComparer.Ordinal);
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.Hero.Weapon != null, "Terraviss Hero Power equips a weapon when unarmed");
        Check(allowed.Contains(game.Player2.Hero.Weapon.Card.Id),
            $"Terraviss Hero Power equips from the Wild match weapon pool ({game.Player2.Hero.Weapon.Card.Id})");
        int atkBefore = game.Player2.Hero.Weapon.AttackDamage;

        game.Process(EndTurnTask.Any(game.Player2));
        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.Hero.Weapon != null && game.Player2.Hero.Weapon.AttackDamage == atkBefore + 1,
            "Terraviss Hero Power buffs existing weapon by +1 Attack");
    }

    private static void BuriedFinley()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_FinleySandHero", 40,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_FinleySandPile" }, p2Deck: Array.Empty<string>());
        Check(game.Player2.Hero.IsImmune, "Buried Finley is Immune while Pile of Sand is on board");
        Check(BossRules.DrawsNothing(game.Player2), "Buried Finley does not draw cards");

        var pile = game.Player2.BoardZone.First(m => m.Card.Id == "TB_LEAGUE_REVIVAL_FinleySandPile");
        pile.ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
        Check(!game.Player2.Hero.IsImmune, "Buried Finley loses Immunity once Pile of Sand dies");
        Check(game.Player2.BoardZone.Count == 1, "Pile of Sand Deathrattle summons a minion from the sand pool");

        new SummonTask("CS2_182").Process(game, game.Player1, game.Player1.Hero, null);
        new SummonTask("CS2_182").Process(game, game.Player2, game.Player2.Hero, null);
        var eliseMinion = game.Player1.BoardZone.Single(m => m.Card.Id == "CS2_182");
        var finleyMinion = game.Player2.BoardZone.Last(m => m.Card.Id == "CS2_182");
        int eliseHpBefore = eliseMinion.Health;
        int finleyHpBefore = finleyMinion.Health;

        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(eliseMinion.Health == eliseHpBefore - 1 && finleyMinion.Health == finleyHpBefore - 1,
            $"Shifting Sands deals 1 damage to minions on both boards (elise={eliseHpBefore}->{eliseMinion.Health}, finley={finleyHpBefore}->{finleyMinion.Health})");
        Check(game.Player2.BoardZone.Any(m => m.Card.Id == "TB_LEAGUE_REVIVAL_FinleySandPile") && game.Player2.Hero.IsImmune,
            "Shifting Sands summons a Pile of Sand and restores Finley Immunity");

        new SummonTask("TB_LEAGUE_REVIVAL_FinleyChest").Process(game, game.Player2, game.Player2.Hero, null);
        var chest = game.Player2.BoardZone.Last(m => m.Card.Id == "TB_LEAGUE_REVIVAL_FinleyChest");
        int eliseHand = game.Player1.HandZone.Count;
        chest.ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
        string[] marin = { "LOOT_998h", "LOOT_998j", "LOOT_998k", "LOOT_998l" };
        Check(game.Player1.HandZone.Count == eliseHand + 1 && marin.Contains(game.Player1.HandZone.Last().Card.Id),
            "Sandy Chest Deathrattle adds a Marin treasure to Elise's hand");
    }

    private static void SummonPools()
    {
        var dinos = LeagueRevivalCards.DinoPool;
        var sand = LeagueRevivalCards.SandPool;
        Check(dinos.Distinct().Count() == 22 && sand.Distinct().Count() == 7, "distinct Dino Buddies and sand pools");
        foreach (string id in dinos.Concat(sand))
        {
            var card = Cards.FromId(id);
            Check(card.Implemented && card.Type == CardType.MINION, "summonable pool entry " + id);
        }
        Check(dinos.Contains("UNG_810") && dinos.Contains("UNG_082"), "Stegodon and Thunder Lizard in Dino Buddies");
        Check(sand.Contains("GIL_562"), "Vilebrood Skitterer in Pile of Sand");

        var game = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        game.SetRandomSeed(70);
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Single().Card.Id == "UNG_810", "Dino Buddies resolves the Stegodon roll");
    }

    private static void KrushBoardRefill()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        var krush = game.Player2.BoardZone.Single();
        var elise = game.Player1;
        GiveMana(elise);
        for (int i = 0; i < 7; i++)
            new SummonTask("CS2_182").Process(game, elise, elise.Hero, null);
        var soul = Entity.FromCard(elise, Cards.FromId("EX1_158"));
        Generic.AddHandPhase(elise, soul);
        game.Process(elise.Options().First(t => t.Source == soul));
        game.Process(EndTurnTask.Any(elise));
        Check(game.State != State.COMPLETE && !krush.IsDead && elise.BoardZone.Contains(krush)
            && elise.BoardZone.Count(m => m.Card.Id == "EX1_158t") == 6,
            "Soul of the Forest refills six slots and leaves the seventh for King Krush");
        game.Process(EndTurnTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Contains(krush) && !elise.BoardZone.IsFull, "Krush crosses back and releases the slot");
    }

    private static void BrannCoop()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", 30, coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        var krush = game.Player2.BoardZone.FirstOrDefault(m => m.Card.Id == "TB_LEAGUE_REVIVAL_BrannBoss");
        Check(krush != null, "King Krush, Untamed starts on Brann's side");
        Check(!CoopRules.BlocksTargetedSpell(krush), "King Krush can be targeted by spells");

        GiveMana(game.Player1);
        var sap = Entity.FromCard(game.Player1, Cards.FromId("EX1_581"));
        Generic.AddHandPhase(game.Player1, sap);
        game.Process(PlayCardTask.Any(game.Player1, (IPlayable)sap, krush));
        Check(game.Player2.BoardZone.Any(m => m.Id == krush.Id)
            && !game.Player2.HandZone.Any(e => e.Id == krush.Id)
            && game.State != State.COMPLETE,
            "Sap cannot bounce tracked co-op boss King Krush to hand");

        int krushHpBefore = krush.Health;
        var fireball = Entity.FromCard(game.Player1, Cards.FromId("CS2_029"));
        Generic.AddHandPhase(game.Player1, fireball);
        game.Process(PlayCardTask.Any(game.Player1, (IPlayable)fireball, krush));
        Check(krush.Health == krushHpBefore - 6, "Targeted damage spells still damage King Krush");

        game.Process(EndTurnTask.Any(game.Player1));
        Check(game.Player1.BoardZone.Any(m => m.Id == krush.Id), "King Krush switches to Elise's side at end of Elise's turn");

        GiveMana(game.Player2);
        int brannBoardBefore = game.Player2.BoardZone.Count;
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Count == brannBoardBefore + 1, "Dino Buddies summons a Dinosaur");

        game.Process(EndTurnTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Any(m => m.Id == krush.Id), "King Krush switches back to Brann's side at end of Brann's turn");

        GiveMana(game.Player1);
        var assassinate = Entity.FromCard(game.Player1, Cards.FromId("CS2_076"));
        Generic.AddHandPhase(game.Player1, assassinate);
        game.Process(PlayCardTask.Any(game.Player1, (IPlayable)assassinate, krush));
        Check(game.State == State.COMPLETE && game.Player1.PlayState == PlayState.WON && game.Player2.PlayState == PlayState.WON,
            "Targeted removal spells still defeat King Krush and win the co-op fight for both Elise and Brann");

        var loss1 = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", 30, coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        loss1.Player1.Hero.ToBeDestroyed = true;
        loss1.DeathProcessingAndAuraUpdate();
        loss1.CheckDeadHeroes();
        Check(loss1.State == State.COMPLETE && loss1.Player1.PlayState == PlayState.LOST && loss1.Player2.PlayState == PlayState.LOST,
            "Elise dying loses the co-op fight for both");

        var loss2 = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", 30, coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        loss2.Player2.Hero.ToBeDestroyed = true;
        loss2.DeathProcessingAndAuraUpdate();
        loss2.CheckDeadHeroes();
        Check(loss2.State == State.COMPLETE && loss2.Player1.PlayState == PlayState.LOST && loss2.Player2.PlayState == PlayState.LOST,
            "Brann dying loses the co-op fight for both");
    }

    private static void RenoJackson()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_RenoAIHero", 50);
        Check(BossRules.AvoidsEnemyHero(game.Player2), "Reno hero avoids attacking Elise directly");

        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);

        int hp0 = game.Player1.Hero.Health;
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player1.Hero.Health == hp0 - 3, "Gatling Wand deals 3 damage on first use");

        new SummonTask("CS2_182").Process(game, game.Player2, game.Player2.Hero, null);
        game.Process(EndTurnTask.Any(game.Player2));
        game.Process(EndTurnTask.Any(game.Player1));
        var attacks = game.Player2.Options().Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK).ToList();
        Check(attacks.All(t => t.Target != game.Player1.Hero), "Reno's minions cannot attack Elise's hero");

        GiveMana(game.Player2);
        int hp1 = game.Player1.Hero.Health;
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player1.Hero.Health == hp1 - 4, "Gatling Wand escalates to 4 damage on second use");
    }

    private static void BossTargeting()
    {
        foreach (bool coop in new[] { false, true })
        {
            var game = coop
                ? StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", coop: true, p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" })
                : StartEncounter("TB_LEAGUE_REVIVAL_RenoAIHero");
            game.Process(EndTurnTask.Any(game.Player1));
            var bot = game.Player2;
            GiveMana(bot);
            foreach (var card in bot.HandZone.ToList()) bot.HandZone.Remove(card);
            var bolt = Entity.FromCard(bot, Cards.FromId("CS2_024"));
            Generic.AddHandPhase(bot, bolt);
            Check(bot.Options().Any(t => t.Source == bolt && t.Target == game.Player1.Hero), "Frostbolt can legally target Elise");
            Check(LocalBot.Choose(bot.Options()).Target != game.Player1.Hero, "fallback never shoots Elise");
            new SummonTask("CS2_182").Process(game, game.Player1, game.Player1.Hero, null);
            var minion = game.Player1.BoardZone.Single(m => m.Card.Id == "CS2_182");
            int allowed = coop ? game.Player1.BoardZone.Single(m => CoopRules.IsBossSide(m)).Id : minion.Id;
            var view = BotDriver.ForBoss().FairViewFactory(game, bot.PlayerId, 17, DeckStyle.Value);
            foreach (var actions in new[] { view.Actions, view.OrderedActions })
            {
                var targets = actions.Where(a => a.Source == bolt.Id).Select(a => a.Target).ToList();
                Check(targets.Contains(allowed) && !targets.Contains(game.Player1.Hero.Id)
                    && (!coop || !targets.Contains(minion.Id)), "search retains enemy targets and protects Elise and co-op allies");
            }
        }
    }

    private static void DarkPharaohTekahn()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_TekahnAIHero", 70);
        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        int handBefore = game.Player2.HandZone.Count;

        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.HandZone.Count == handBefore + 1, "EVIL Grasp adds a Lackey to Tekahn's hand");
        var lackey = (Minion)game.Player2.HandZone.Last();
        Check(lackey.Card[GameTag.MARK_OF_EVIL] == 1, "EVIL Grasp generates a Lackey (MARK_OF_EVIL == 1)");
        Check(lackey.AttackDamage == 4 && lackey.Health == 4, $"Tekahn's Turn 1 ULD_168e aura makes Lackeys 4/4 in hand (got {lackey.AttackDamage}/{lackey.Health})");
    }

    [GroupProof("league-revival")]
    internal static void Run()
    {
        MadameLazul();
        Terraviss();
        BuriedFinley();
        SummonPools();
        KrushBoardRefill();
        BrannCoop();
        RenoJackson();
        BossTargeting();
        DarkPharaohTekahn();
        Console.WriteLine("PASS league revival: Madame Lazul, Terraviss, Buried Finley, Brann co-op, Reno, Tekahn");
    }
}
