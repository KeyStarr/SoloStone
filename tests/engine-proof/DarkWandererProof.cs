using System;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

internal static class DarkWandererProof
{
    private const string Portal = "TB_SPT_DpromoPortal";
    private const string Cow = "TB_SPT_DPromoMinion";
    private const string Initial = "TB_SPT_DPromoMinionInit";
    private const string Champion = "TB_SPT_DPromoMinionChamp";
    private const string Guardian = "TB_SPT_DPromoMinion2";
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("DarkWandererProof FAIL: " + message);
        checks++;
    }

    [GroupProof("dark-wanderer")]
    internal static void Run()
    {
        checks = 0;
        SetupAndImps();
        PlayedVisions();
        ThresholdVisions();
        PortalTransition(false);
        PortalTransition(true);
        CowSpells();
        CowDeaths();
        Console.WriteLine("PASS DarkWandererProof (" + checks + " checks)");
    }

    private static Game Start(params int[] visions)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 20).ToList();
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARLOCK,
            Player2HeroCard = Cards.FromId("TB_SPT_DPromo_Hero"),
            Player1Deck = deck.ToList(),
            Player2Deck = deck.ToList(),
            FillDecks = false,
            SkipMulligan = true,
            Shuffle = false,
            History = true,
            Logging = false
        });
        game.SetRandomSeed(2017);
        game.StartGame();
        if (visions.Length > 0)
            DarkWandererRules.Setup2017Encounter(game, forcedSecrets: visions.Select(i => DarkWandererRules.Visions2017Pool[i - 1]).ToArray());
        return game;
    }

    private static Minion Summon(Controller c, string id)
    {
        var minion = (Minion)Entity.FromCard(c, Cards.FromId(id));
        Generic.SummonEntry(c.Game, minion, c.BoardZone.SlotCount, c.Hero);
        return minion;
    }

    private static IPlayable Play(Controller c, string id, IPlayable target = null)
    {
        c.BaseMana = 10;
        c.UsedMana = 0;
        var card = Entity.FromCard(c, Cards.FromId(id));
        Generic.AddHandPhase(c, card);
        c.Game.Process(PlayCardTask.Any(c, card, target));
        return card;
    }

    private static void Kill(Minion minion)
    {
        minion.Destroy();
        minion.Game.DeathProcessingAndAuraUpdate();
    }

    private static void SetupAndImps()
    {
        var g = Start();
        DarkWandererRules.Setup2017Encounter(g);
        var boss = g.Player2;
        Check(DarkWandererRules.Visions2017Pool.Count == 10 && boss.SecretZone.Count == 3 &&
            boss.SecretZone.Select(s => s.Card.Id).Distinct().Count() == 3 &&
            boss.SecretZone.All(s => DarkWandererRules.Visions2017Pool.Contains(s.Card.Id) &&
                s.ActivatedTrigger != null && s[GameTag.SECRET] == 1 && s[GameTag.CLASS] == (int)CardClass.WARRIOR),
            "Three distinct, armed Warrior Visions");
        var secretFulls = g.PowerHistory.Full.OfType<PowerHistoryFullEntity>()
            .Where(e => boss.SecretZone.Any(s => s.Id == e.Entity.Id)).ToList();
        Check(secretFulls.Count == 3 && secretFulls.All(e =>
            e.Entity.Tags.TryGetValue(GameTag.ZONE, out int z) && z == (int)Zone.SECRET &&
            e.Entity.Tags.TryGetValue(GameTag.SECRET, out int sec) && sec == 1 &&
            e.Entity.Tags.TryGetValue(GameTag.CLASS, out int cls) && cls == (int)CardClass.WARRIOR),
            "Starting Visions emit FULL_ENTITY directly in Zone.SECRET with SECRET=1 and CLASS=WARRIOR for red orbs and hover");
        Check(!DarkWandererRules.EnteredSecretCowLevel(g) && DarkWandererCards.CowKingDeck.Count == 45,
            "The encounter begins outside the Cow Level with a 45-card replacement deck");
        g.Process(EndTurnTask.Any(g.Player1));
        boss.BaseMana = 10;
        boss.UsedMana = 0;
        g.Process(HeroPowerTask.Any(boss));
        Check(boss.BoardZone.Count == 1 && new[] { "CS2_059", "EX1_319", "EX1_598", "EX1_317t", "BRM_006t" }
            .Contains(boss.BoardZone[0].Card.Id) && boss.Hero.Health == 30, "Diabolical Powers summons an Imp without a Battlecry");
    }

    private static void PlayedVisions()
    {
        var g = Start(1, 2, 3);
        var boss = g.Player2;
        var friendly = Summon(g.Player1, "CS2_182");
        var enemy = Summon(boss, "CS2_182");
        Summon(g.Player1, "CS2_131");
        Check(boss.SecretZone.Count == 3, "Summoning a Charge minion leaves the Visions armed");
        Play(g.Player1, "CS2_131");
        Check(friendly.Damage == 3 && enemy.Damage == 3 && boss.SecretZone.Count == 2, "Barbarian hits both boards");
        Play(g.Player1, "CS2_179");
        Check(friendly.AttackDamage == 1 && enemy.AttackDamage == 1 && boss.SecretZone.Count == 1,
            "Crusader sets both sides to one Attack");
        Play(g.Player1, "EX1_116");
        Check(friendly.HasWindfury && enemy.HasWindfury && boss.SecretZone.IsEmpty,
            "Valor grants Windfury to both sides");
        Check(boss.BoardZone.Count(m => m.Card.Id == Portal) == 1 && !DarkWandererRules.EnteredSecretCowLevel(g),
            "The third Vision opens one Portal without immediately entering it");

        g = Start(5, 6, 7);
        Play(g.Player1, "EX1_066");
        Check(g.Player1.BoardZone.Any(m => m.Card.Id == "CS2_mirror") &&
            g.Player2.BoardZone.Any(m => m.Card.Id == "CS2_mirror"), "Amazon summons a Mirror Image on each side");
        Play(g.Player1, "CS2_142");
        Check(g.Player2.BoardZone.Count(m => m.Card.Id == Guardian) == 2, "Sorcerer summons two Guardians");
        var victim = Play(g.Player1, "EX1_096");
        Check(victim.Zone == g.Player1.GraveyardZone && g.Player2.BoardZone.Any(m => m.Card.Id == Portal),
            "Necromancer destroys the played Deathrattle minion and counts toward the Portal");

        g = Start(8, 9, 10);
        enemy = Summon(g.Player2, "CS2_182");
        var assassin = (Minion)Play(g.Player1, "EX1_010");
        Check(assassin.HasStealth && assassin.AttackDamage == 3 && enemy.HasStealth && enemy.AttackDamage == 5,
            "Assassin gives all minions Stealth and one Attack");
    }

    private static void ThresholdVisions()
    {
        var g = Start(4, 9, 10);
        var p = g.Player1;
        var clone = g.CloneExact();
        clone.Player1.Hero.TakeDamage(clone.Player2.Hero, 30);
        Check(clone.Player1.Hero.IsImmune && clone.Player2.SecretZone.Count == 2 &&
            !p.Hero.IsImmune && g.Player2.SecretZone.Count == 3, "Fate protects the cloned opponent independently");
        p.Hero.Damage = 26;
        p.Hero.Armor = 2;
        p.Hero.TakeDamage(g.Player2.Hero, 5);
        Check(p.Hero.Health == 1 && !p.Hero.IsImmune && g.Player2.SecretZone.Count == 3,
            "Fate accounts for armor before checking lethal damage");
        p.Hero.TakeDamage(g.Player2.Hero, 1);
        p.Hero.TakeDamage(g.Player2.Hero, 10);
        Check(p.Hero.Health == 1 && p.Hero.IsImmune && g.Player2.SecretZone.Count == 2,
            "Fate stops lethal damage and grants temporary immunity");
        while (p.HandZone.Count < 8) Generic.Draw(p);
        Check(g.Player2.SecretZone.Count == 2, "Knowledge waits for the ninth card");
        Generic.Draw(p);
        Check(p.HandZone.Concat(g.Player2.HandZone).All(card => card.Cost == 1) && g.Player2.SecretZone.Count == 1,
            "Knowledge prices the current cards in both hands at one");
        Summon(p, "CS2_182");
        Summon(g.Player2, "CS2_182");
        Summon(g.Player2, "CS2_182");
        g.Player2.Hero.TakeDamage(p.Hero, 15);
        g.DeathProcessingAndAuraUpdate();
        Check(p.BoardZone.Interactable.Concat(g.Player2.BoardZone.Interactable).Count(m => m.Card.Id == "CS2_182") == 1 &&
            g.Player2.BoardZone.Count(m => m.Card.Id == Portal) == 1, "Hate leaves one Brawl survivor and opens the Portal");
        g.Process(EndTurnTask.Any(p));
        Check(!p.Hero.IsImmune, "Fate expires at turn end");
    }

    private static void PortalTransition(bool steal)
    {
        var g = Start();
        var boss = g.Player2;
        var recipe = Enumerable.Repeat("TB_SPT_DPromoSpell1", 45).ToArray();
        DarkWandererRules.Setup2017Encounter(g, recipe, new[]
        {
            "TB_SPT_DPromoSecret5", "TB_SPT_DPromoSecret6", "TB_SPT_DPromoSecret7"
        });
        for (int i = 0; i < 7; i++) Summon(boss, "CS2_182");
        Play(g.Player1, "EX1_066");
        Play(g.Player1, "CS2_142");
        Play(g.Player1, "EX1_096");
        Check(boss.SecretZone.IsEmpty && boss.BoardZone.IsFull && !boss.BoardZone.Any(m => m.Card.Id == Portal),
            "Blocked summons still consume the Visions and queue the Portal");
        var queued = g.CloneExact();
        Kill(queued.Player2.BoardZone[0]);
        Check(queued.Player2.BoardZone.Count(m => m.Card.Id == Portal) == 1 &&
            !boss.BoardZone.Any(m => m.Card.Id == Portal), "The pending Portal survives cloning independently");
        Kill(boss.BoardZone[0]);
        var portal = boss.BoardZone.Single(m => m.Card.Id == Portal);
        g.AuraUpdate();
        Check(portal.IsImmune && portal.CantAttack, $"Queued Portal immune={portal.IsImmune}, cantAttack={portal.CantAttack}");
        if (steal)
        {
            new ControlTask(EntityType.TARGET).Process(g, g.Player1, g.Player1.Hero, portal);
            g.Process(EndTurnTask.Any(g.Player1));
            Check(!DarkWandererRules.EnteredSecretCowLevel(g), "A stolen Portal waits for its new owner's turn");
        }
        var owner = steal ? g.Player1 : boss;
        owner.Hero.Damage = 20;
        g.Process(EndTurnTask.Any(g.CurrentPlayer));
        Check(DarkWandererRules.EnteredSecretCowLevel(g) && g[GameTag.MISSION_EVENT] == (steal ? 11 : 10),
            "The actual Portal owner determines the mission event");
        Check(owner.Hero.Card.Id == "TB_SPT_DPromo_Hero2" && owner.Hero.Health == 30 && owner.Hero.Damage == 0 &&
            owner.Hero.HeroPower.Card.Id == "TB_SPT_DPromoHP2" && owner.Hero.HeroPower.IsPassiveHeroPower &&
            !owner.Hero.HeroPower.IsPlayableByPlayer, "The Cow King starts at full health with a passive power");
        Check(owner.BoardZone.Count == 1 && owner.BoardZone[0].Card.Id == Initial && owner.Opponent.BoardZone.IsEmpty,
            "Twisting Nether clears both boards before the initial Hell Bovine arrives");
        Check(owner.DeckZone.Count == 44 && owner.DeckZone.All(card => card.Card.Id == recipe[0]) &&
            owner.HandZone.Any(card => card.Card.Id == recipe[0]), "The replacement deck supplies the normal turn draw");
        int hand = owner.HandZone.Count;
        Kill(owner.BoardZone[0]);
        Check(owner.HandZone.Count == hand + 1 && owner.DeckZone.Count == 44 &&
            owner.DeckZone.Concat(owner.HandZone).Any(card => card.Card.Id == Cow),
            "The initial Bovine shuffles a regular Bovine and triggers So Many...");
    }

    private static void CowSpells()
    {
        var g = Start();
        var p = g.Player1;
        var champion = Summon(p, Champion);
        var other = Summon(p, "CS2_142");
        Play(p, "TB_SPT_DPromoSpell1", g.Player2.Hero);
        Check(g.Player2.Hero.Health == 26, "Lightning scales with Spell Damage");
        Play(p, "TB_SPT_DPromoSpellBovine1");
        Check(p.BoardZone.Count(m => m.Card.Id == Cow && m.HasTaunt) == 3 && champion.HasTaunt && !other.HasTaunt,
            "Moo... herds existing and newly summoned Bovines");
        Play(p, "TB_SPT_DPromoSpellPortal2");
        Check(p.BoardZone.IsFull && p.BoardZone.Count(m => m.Card.Id == Cow && m.HasCharge) == 5 &&
            champion.HasCharge && !other.HasCharge, "Stampede grants Charge only to friendly Bovines");

        g = Start();
        Play(g.Player1, "TB_SPT_DPromoSpell2");
        var target = Summon(g.Player2, "CS2_182");
        g.Process(EndTurnTask.Any(g.Player1));
        Check(target.Damage == 4 && g.Player2.Hero.Health == 30, "Two Guardians straddle one enemy");
        g = Start();
        Summon(g.Player1, Guardian);
        g.Process(EndTurnTask.Any(g.Player1));
        Check(g.Player2.Hero.Health == 28, "An unopposed Guardian hits the enemy hero");
    }

    private static void CowDeaths()
    {
        var g = Start();
        var active = g.Player1;
        var enemy = g.Player2;
        int deck = enemy.DeckZone.Count;
        Kill(Summon(enemy, Cow));
        Check(enemy.DeckZone.Count == deck + 1 && enemy.DeckZone.Any(card => card.Card.Id == Cow),
            "A regular Bovine returns to its owner's deck");
        Kill(Summon(enemy, Champion));
        Check(active.Hero.Weapon?.Card.Collectible == true && enemy.Hero.Weapon == null,
            "The Champion equips the active player");
        var weapon = active.Hero.Weapon;
        Kill(Summon(enemy, "TB_SPT_DPromoCrate1"));
        Check(active.Hero.Weapon != weapon && active.Hero.Weapon?.Card.Collectible == true, "Weapon Rack replaces the weapon");
        Kill(Summon(enemy, "TB_SPT_DPromoCrate2"));
        Check(active.Hero.Armor == 5 && enemy.Hero.Armor == 0, "Discarded Armor rewards the active player");
        Kill(Summon(enemy, "TB_SPT_DPromoCrate3"));
        Check(active.HandZone.Count(card => card.Card.Id == "GAME_005") == 2, "The chest grants two Coins");

        g = Start();
        Summon(g.Player2, Portal);
        g.Process(EndTurnTask.Any(g.Player1));
        int drops = 0;
        for (int i = 0; i < 40; i++)
        {
            var side = i % 2 == 0 ? g.Player1 : g.Player2;
            Kill(Summon(side, "CS2_182"));
            var crate = side.BoardZone.FirstOrDefault(m => m.Card.Id.StartsWith("TB_SPT_DPromoCrate", StringComparison.Ordinal));
            if (crate == null) continue;
            drops++;
            long draws = g.RandomDraws;
            Kill(crate);
            Check(g.RandomDraws == draws || crate.Card.Id == "TB_SPT_DPromoCrate1", "Crates do not roll more crates");
            Check(!side.BoardZone.Any(m => m.Card.Id.StartsWith("TB_SPT_DPromoCrate", StringComparison.Ordinal)),
                "Crate deaths never spawn another crate");
        }
        Check(drops > 0 && drops < 40, "Seeded non-crate deaths sometimes drop a crate");
    }
}
