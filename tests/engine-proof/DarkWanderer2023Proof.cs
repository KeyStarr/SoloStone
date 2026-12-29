using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model.Zones;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

internal static class DarkWanderer2023Proof
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("DarkWanderer2023Proof FAIL: " + message);
        checks++;
    }

    private static bool IsCard(IPlayable playable, string id) =>
        playable != null && playable.Card.IsSameCardAs(Cards.FromId(id));

    private static bool HasEnchantment(Controller controller, string id) =>
        controller.AppliedEnchantments?.Any(e => e.Card.IsSameCardAs(Cards.FromId(id))) == true;

    [GroupProof("dark-wanderer-2023")]
    internal static void Run()
    {
        checks = 0;
        AllCardsRegistered();
        Phase1Setup();
        Secret3Threshold();
        Secret2Threshold();
        Secret1Threshold();
        PhaseTransition();
        HeroPowerLordOfTerror();
        FireStomp();
        Apocalypse();
        ClawsOfTerror();
        BlackSoulstone();
        MagmaHorns();
        ResumeValidation();
        FacelessSoulstone();
        NatPagleSoulstone();
        DistortedSoulstone();
        Console.WriteLine("PASS DarkWanderer2023Proof (" + checks + " checks)");
    }

    private static Game Start(int seed = 2023, IReadOnlyList<string> deck = null)
    {
        var cards = (deck ?? Enumerable.Repeat("CS2_182", 20).ToArray())
            .Select(Cards.FromId).ToList();
        var game = new Game(new GameConfig
        {
            StartPlayer = 1,
            Player1HeroClass = CardClass.MAGE,
            Player2HeroClass = CardClass.WARLOCK,
            Player2HeroCard = Cards.FromId(DarkWanderer2023Rules.Hero),
            Player1Deck = cards.ToList(),
            Player2Deck = cards.ToList(),
            FillDecks = false,
            SkipMulligan = true,
            Shuffle = false,
            History = true,
            Logging = false
        });
        game.SetRandomSeed(seed);
        game.StartGame();
        return game;
    }

    private static Minion Summon(Controller c, string id)
    {
        var minion = (Minion)Entity.FromCard(c, Cards.FromId(id));
        Generic.SummonEntry(c.Game, minion, c.BoardZone.SlotCount, c.Hero);
        return minion;
    }

    private static Minion SummonTough(Controller c, string id, int health = 10)
    {
        var minion = Summon(c, id);
        minion.BaseHealth = health;
        minion.Damage = 0;
        return minion;
    }

    private static IPlayable Hold(Controller c, string id)
    {
        var card = Entity.FromCard(c, Cards.FromId(id));
        Generic.AddHandPhase(c, card);
        return card;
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

    private static IPlayable PlayByBoss(Game g, string id, IPlayable target = null)
    {
        if (g.CurrentPlayer != g.Player2) g.Process(EndTurnTask.Any(g.CurrentPlayer));
        return Play(g.Player2, id, target);
    }

    private static void AddDeckCard(Controller c, string id)
    {
        var entity = Entity.FromCard(c, Cards.FromId(id),
            new EntityData { [GameTag.ZONE] = (int)Zone.DECK });
        c.DeckZone.Add(entity);
    }

    private static void RebuildDeck(Controller c, params string[] ids)
    {
        while (!c.DeckZone.IsEmpty) c.DeckZone.Remove(c.DeckZone.Count - 1);
        foreach (string id in ids) AddDeckCard(c, id);
    }

    private static void AttachSpellDamage(Game g, Controller boss)
    {
        Generic.AddEnchantmentBlock(g, Cards.FromId(DarkWanderer2023Rules.Secret3e),
            boss.Hero, boss, 0, 0, 0);
        g.AuraUpdate();
        Check(boss.CurrentSpellPower == 2, "Secret3e gives the boss +2 Spell Damage");
    }

    private static void AllCardsRegistered()
    {
        var expected = new[]
        {
            (103602, DarkWanderer2023Rules.Hero),
            (103605, DarkWanderer2023Rules.Hero2),
            (103606, DarkWanderer2023Rules.HeroPower),
            (103582, DarkWanderer2023Rules.Secret3),
            (103600, DarkWanderer2023Rules.Secret3e),
            (103581, DarkWanderer2023Rules.Secret2),
            (103642, DarkWanderer2023Rules.Secret2e),
            (103643, DarkWanderer2023Rules.Secret2e2),
            (103580, DarkWanderer2023Rules.Secret1),
            (103601, DarkWanderer2023Rules.Secret1e),
            (103614, DarkWanderer2023Rules.Card1),
            (103615, DarkWanderer2023Rules.Card2),
            (103616, DarkWanderer2023Rules.Card3),
            (103617, DarkWanderer2023Rules.Card4),
            (103618, DarkWanderer2023Rules.Card5),
            (103647, DarkWanderer2023Rules.Card4_1),
            (103644, DarkWanderer2023Rules.Card4_1e1),
            (103648, DarkWanderer2023Rules.Card4_1e2),
            (103649, DarkWanderer2023Rules.Card4_2),
            (103645, DarkWanderer2023Rules.Card4_2e),
            (103650, DarkWanderer2023Rules.Card4_3),
            (103646, DarkWanderer2023Rules.Card4_3e)
        };
        Check(expected.Length == 22, "The 2023 edition registers exactly 22 cards");
        foreach (var (dbf, id) in expected)
        {
            var card = Cards.FromId(id);
            Check(card.AssetId == dbf && card.Implemented && card.ExcludeFromLegacyRandomPools,
                id + " is implemented and excluded from legacy random pools");
        }
        Check(Cards.FromId(DarkWanderer2023Rules.Hero).Health == 50 &&
            Cards.FromId(DarkWanderer2023Rules.Hero)[GameTag.HERO_POWER] ==
                Cards.FromId("TB_SPT_DPromoHP").AssetId, "Dark Wanderer is 50 HP with Diabolical Powers");
        Check(Cards.FromId(DarkWanderer2023Rules.Hero2).Health == 150 &&
            Cards.FromId(DarkWanderer2023Rules.Hero2)[GameTag.HERO_POWER] ==
                Cards.FromId(DarkWanderer2023Rules.HeroPower).AssetId,
            "Diablo is 150 HP with Lord of Terror");
        Check(DarkWanderer2023Rules.SoulstonePool.Count == 3 &&
            DarkWanderer2023Rules.SoulstonePool.Contains(DarkWanderer2023Rules.Card4_1) &&
            DarkWanderer2023Rules.SoulstonePool.Contains(DarkWanderer2023Rules.Card4_2) &&
            DarkWanderer2023Rules.SoulstonePool.Contains(DarkWanderer2023Rules.Card4_3),
            "The Soulstone pool holds the three anomalies");
        Check(DarkWanderer2023Rules.Phase1Secrets.Count == 3 &&
            DarkWanderer2023Rules.Phase1Secrets.Contains(DarkWanderer2023Rules.Secret3) &&
            DarkWanderer2023Rules.Phase1Secrets.Contains(DarkWanderer2023Rules.Secret2) &&
            DarkWanderer2023Rules.Phase1Secrets.Contains(DarkWanderer2023Rules.Secret1),
            "The Phase 1 pool holds the three Visions");
        Check(DarkWanderer2023Rules.IsInternalTag((GameTag)35310) &&
            DarkWanderer2023Rules.IsInternalTag((GameTag)35325) &&
            !DarkWanderer2023Rules.IsInternalTag((GameTag)35309) &&
            !DarkWanderer2023Rules.IsInternalTag((GameTag)35326),
            "Internal tags are confined to 35310..35325");
        var g = Start();
        Check(!DarkWanderer2023Rules.IsPhase2(g) && !DarkWanderer2023Rules.SoulCaptured(g) &&
            DarkWanderer2023Rules.RemainingDiabloHealth(g) == 0,
            "A fresh game is in Phase 1 with no captured soul");
    }

    private static void Phase1Setup()
    {
        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g);
        var boss = g.Player2;
        Check(boss.SecretZone.Count == 3 &&
            DarkWanderer2023Rules.Phase1Secrets.All(id => boss.SecretZone.HasSameCard(Cards.FromId(id))) &&
            boss.SecretZone.All(s => s.ActivatedTrigger != null && s[GameTag.SECRET] == 1 &&
                s[GameTag.CLASS] == (int)CardClass.WARRIOR),
            "Setup arms the three Warrior Visions directly in the Secret zone");
        var secretIds = boss.SecretZone.Select(s => s.Id).ToHashSet();
        var secretFulls = g.PowerHistory.Full.OfType<PowerHistoryFullEntity>()
            .Where(e => secretIds.Contains(e.Entity.Id)).ToList();
        Check(secretFulls.Count == 3 && secretFulls.All(e =>
            e.Entity.Tags.TryGetValue(GameTag.ZONE, out int z) && z == (int)Zone.SECRET &&
            e.Entity.Tags.TryGetValue(GameTag.SECRET, out int sec) && sec == 1 &&
            e.Entity.Tags.TryGetValue(GameTag.CLASS, out int cls) && cls == (int)CardClass.WARRIOR),
            "Starting Visions emit FULL_ENTITY in Zone.SECRET with SECRET=1 and CLASS=WARRIOR");
    }

    private static void Secret3Threshold()
    {
        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g);
        var boss = g.Player2;
        boss.Hero.TakeDamage(g.Player1.Hero, 9);
        Check(boss.Hero.Health == 41 && boss.SecretZone.Count == 3 && boss.CurrentSpellPower == 0,
            "Visions of Knowledge waits above 40 HP");
        boss.Hero.TakeDamage(g.Player1.Hero, 1);
        Check(boss.Hero.Health == 40 && boss.SecretZone.Count == 2 &&
            !boss.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Secret3)) &&
            boss.CurrentSpellPower == 2 && HasEnchantment(boss, DarkWanderer2023Rules.Secret3e),
            "Visions of Knowledge grants +2 Spell Damage at 40 HP");
        boss.Hero.TakeDamage(g.Player1.Hero, 60);
        Check(DarkWanderer2023Rules.IsPhase2(g) && boss.Hero.Health == 150 &&
            boss.CurrentSpellPower == 2 && HasEnchantment(boss, DarkWanderer2023Rules.Secret3e),
            "The +2 Spell Damage survives the Phase 2 hero swap");
    }

    private static void Secret2Threshold()
    {
        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g);
        var boss = g.Player2;
        boss.Hero.TakeDamage(g.Player1.Hero, 19);
        Check(boss.Hero.Health == 31 && boss.SecretZone.Count == 2 &&
            boss.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Secret2)),
            "Visions of Fate waits above 30 HP (Knowledge has already fired at 40)");
        boss.Hero.TakeDamage(g.Player1.Hero, 1);
        Check(boss.Hero.Health == 30 && boss.SecretZone.Count == 1 &&
            !boss.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Secret2)) &&
            boss.HandZone.IsFull && HasEnchantment(boss, DarkWanderer2023Rules.Secret2e) &&
            boss.HandZone.All(card => card.Cost == Math.Max(0, card.Card.Cost - 1)),
            "Visions of Fate fills the boss hand and reduces its costs by 1 at 30 HP");
        boss.Hero.TakeDamage(g.Player1.Hero, 60);
        Check(DarkWanderer2023Rules.IsPhase2(g) && boss.Hero.Health == 150 &&
            HasEnchantment(boss, DarkWanderer2023Rules.Secret2e) &&
            boss.HandZone.All(card => card.Cost == Math.Max(0, card.Card.Cost - 1)),
            "The hand discount survives the Phase 2 hero swap");

        var empty = Start();
        DarkWanderer2023Rules.Setup2023Encounter(empty);
        var emptyBoss = empty.Player2;
        while (!emptyBoss.DeckZone.IsEmpty) emptyBoss.DeckZone.Remove(emptyBoss.DeckZone.Count - 1);
        int handBefore = emptyBoss.HandZone.Count;
        emptyBoss.Hero.TakeDamage(empty.Player1.Hero, 20);
        Check(emptyBoss.Hero.Health == 30 && emptyBoss.HandZone.Count == handBefore &&
            HasEnchantment(emptyBoss, DarkWanderer2023Rules.Secret2e),
            "Visions of Fate stops safely on an empty deck");
    }

    private static void Secret1Threshold()
    {
        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g);
        var boss = g.Player2;
        var player = g.Player1;
        boss.Hero.TakeDamage(player.Hero, 10);
        boss.Hero.TakeDamage(player.Hero, 10);
        Check(boss.Hero.Health == 30 && boss.SecretZone.Count == 1 &&
            boss.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Secret1)),
            "Knowledge and Fate fire before Hate when health falls stepwise");
        boss.Hero.Damage = 29;
        Check(boss.Hero.Health == 21 && boss.SecretZone.Count == 1,
            "Setting damage directly does not fire the Visions");
        boss.Hero.TakeDamage(player.Hero, 1);
        Check(boss.Hero.Health == 20 && boss.SecretZone.Count == 0 &&
            player[CombatRules.DoubleHeroDamage] == 1 &&
            HasEnchantment(player, DarkWanderer2023Rules.Secret1e),
            "Visions of Hate arms at 20 HP");
        int before = player.Hero.Health;
        player.Hero.TakeDamage(boss.Hero, 3);
        Check(player.Hero.Health == before - 6, "Visions of Hate doubles damage to the player hero");
        HeroSwapRules.ReplacePhaseHero(player, Cards.FromId(DarkWanderer2023Rules.Hero2),
            Cards.FromId("TB_SPT_DPromoHP2"), 30);
        int afterSwap = player.Hero.Health;
        player.Hero.TakeDamage(boss.Hero, 2);
        Check(player[CombatRules.DoubleHeroDamage] == 1 && player.Hero.Health == afterSwap - 4,
            "The doubled damage follows the player through a hero swap");
    }

    private static void PhaseTransition()
    {
        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g);
        var boss = g.Player2;
        boss.Hero.TakeDamage(g.Player1.Hero, 60);
        Check(g.State != State.COMPLETE && DarkWanderer2023Rules.IsPhase2(g) &&
            IsCard(boss.Hero, DarkWanderer2023Rules.Hero2) && boss.Hero.Health == 150 &&
            boss.Hero.BaseHealth == 150 && boss.Hero.Damage == 0 &&
            IsCard(boss.Hero.HeroPower, DarkWanderer2023Rules.HeroPower) &&
            boss.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Card4)) &&
            DarkWanderer2023Rules.RemainingDiabloHealth(g) == 150 &&
            g[GameTag.MISSION_EVENT] == 20,
            "Lethal damage transforms the Dark Wanderer into 150-HP Diablo and arms Black Soulstone");
        var clone = g.CloneExact();
        Check(DarkWanderer2023Rules.IsPhase2(clone) &&
            IsCard(clone.Player2.Hero, DarkWanderer2023Rules.Hero2) &&
            clone.Player2.Hero.Health == 150 &&
            clone.Player2.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Card4)) &&
            boss.Hero.Health == 150, "The Phase 2 transform survives cloning");

        var safe = Start();
        DarkWanderer2023Rules.Setup2023Encounter(safe);
        safe.Player2.Hero.TakeDamage(safe.Player1.Hero, 49);
        Check(safe.Player2.Hero.Health == 1 && !DarkWanderer2023Rules.IsPhase2(safe),
            "Non-lethal damage does not transform the Dark Wanderer");
    }

    private static void HeroPowerLordOfTerror()
    {
        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g, resumeDiabloHealth: 87);
        var boss = g.Player2;
        g.Process(EndTurnTask.Any(g.Player1));
        var expected = new[] { "CS2_182", "CS2_179", "CS2_027" };
        RebuildDeck(boss, expected);
        var handBeforeIds = boss.HandZone.Select(card => card.Id).ToHashSet();
        int handBefore = boss.HandZone.Count;
        boss.BaseMana = 10;
        boss.UsedMana = 0;
        Check(g.Process(HeroPowerTask.Any(boss)), "Lord of Terror is playable on the boss turn");
        Check(boss.HandZone.Count == handBefore + 3 && boss.DeckZone.IsEmpty,
            "Lord of Terror draws exactly three cards");
        var drawnCards = boss.HandZone.Where(card => !handBeforeIds.Contains(card.Id)).ToList();
        Check(drawnCards.Count == 3 && drawnCards.All(card =>
            expected.Any(id => card.Card.IsSameCardAs(Cards.FromId(id))) &&
            card.Cost == Math.Max(0, card.Card.Cost - 3)) &&
            drawnCards.Any(card => card.Card.IsSameCardAs(Cards.FromId("CS2_027")) && card.Cost == 0),
            "Lord of Terror reduces each drawn card by 3, clamped at 0");
    }

    private static void FireStomp()
    {
        var g = Start();
        var enemy1 = SummonTough(g.Player1, "CS2_182");
        var enemy2 = SummonTough(g.Player1, "CS2_142");
        var friendly = SummonTough(g.Player2, "CS2_182");
        PlayByBoss(g, DarkWanderer2023Rules.Card1);
        Check(enemy1.Damage == 6 && enemy2.Damage == 6 && friendly.Damage == 0,
            "Fire Stomp deals 6 to all enemy minions only");

        var buffed = Start();
        AttachSpellDamage(buffed, buffed.Player2);
        var victim = SummonTough(buffed.Player1, "CS2_182");
        PlayByBoss(buffed, DarkWanderer2023Rules.Card1);
        Check(victim.Damage == 8, "Fire Stomp scales with Spell Damage");
    }

    private static void Apocalypse()
    {
        var g = Start();
        SummonTough(g.Player1, "CS2_182");
        SummonTough(g.Player1, "CS2_142");
        SummonTough(g.Player2, "CS2_182");
        PlayByBoss(g, DarkWanderer2023Rules.Card2);
        g.DeathProcessingAndAuraUpdate();
        Check(g.Player1.BoardZone.Interactable.Count() == 0 &&
            g.Player2.BoardZone.Interactable.Count() == 0 &&
            g.Player1.Hero.Health == 21, "Apocalypse destroys all minions and deals 3 per minion");

        var buffed = Start();
        AttachSpellDamage(buffed, buffed.Player2);
        SummonTough(buffed.Player1, "CS2_182");
        SummonTough(buffed.Player2, "CS2_182");
        PlayByBoss(buffed, DarkWanderer2023Rules.Card2);
        buffed.DeathProcessingAndAuraUpdate();
        Check(buffed.Player1.Hero.Health == 20,
            "Apocalypse deals 3 + Spell Damage per destroyed minion");

        var empty = Start();
        PlayByBoss(empty, DarkWanderer2023Rules.Card2);
        Check(empty.Player1.Hero.Health == 30 && empty.State != State.COMPLETE,
            "Apocalypse with no minions deals no hero damage");
    }

    private static void ClawsOfTerror()
    {
        var g = Start();
        var enemies = new[] { SummonTough(g.Player1, "CS2_182"), SummonTough(g.Player1, "CS2_142"), SummonTough(g.Player1, "CS2_179") };
        var friendly = SummonTough(g.Player2, "CS2_182");
        PlayByBoss(g, DarkWanderer2023Rules.Card3);
        Check(enemies.Sum(m => m.Damage) == 4 && friendly.Damage == 0,
            "Claws of Terror hits enemy minions four times for 1");

        var buffed = Start();
        AttachSpellDamage(buffed, buffed.Player2);
        var buffedEnemies = new[] { SummonTough(buffed.Player1, "CS2_182"), SummonTough(buffed.Player1, "CS2_142") };
        PlayByBoss(buffed, DarkWanderer2023Rules.Card3);
        Check(buffedEnemies.Sum(m => m.Damage) == 12,
            "Claws of Terror hits four times for 1 + Spell Damage");

        var empty = Start();
        PlayByBoss(empty, DarkWanderer2023Rules.Card3);
        Check(empty.Player1.Hero.Health == 30 && empty.State != State.COMPLETE,
            "Claws of Terror with no enemy minions is a harmless no-op");
    }

    private static void BlackSoulstone()
    {
        var safe = Start();
        DarkWanderer2023Rules.Setup2023Encounter(safe, resumeDiabloHealth: 87);
        safe.Player1.Hero.TakeDamage(safe.Player2.Hero, 5);
        Check(safe.Player2.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Card4)) &&
            !DarkWanderer2023Rules.SoulCaptured(safe), "Black Soulstone waits for fatal damage");

        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g, resumeDiabloHealth: 87);
        g.Player1.Hero.TakeDamage(g.Player2.Hero, 30);
        g.DeathProcessingAndAuraUpdate();
        Check(DarkWanderer2023Rules.SoulCaptured(g) &&
            !g.Player2.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Card4)) &&
            g.Player1.Hero.IsDead && g.Player1.Hero.Health <= 0,
            "Black Soulstone captures the soul but does not prevent lethal damage");
    }

    private static void MagmaHorns()
    {
        var g = Start();
        var player = g.Player1;
        var boss = g.Player2;
        PlayByBoss(g, DarkWanderer2023Rules.Card5);
        Check(boss.Hero.Weapon != null && IsCard(boss.Hero.Weapon, DarkWanderer2023Rules.Card5) &&
            boss.Hero.AttackDamage == 4, "Magma Horns equips as a 4-attack weapon");
        int manaBefore = player.BaseMana;
        Check(g.Process(HeroAttackTask.Any(boss, player.Hero)) &&
            player.Hero.Damage == 4 && player.BaseMana == manaBefore - 1,
            "After the hero attacks, Magma Horns destroys one opponent Mana Crystal");
    }

    private static void ResumeValidation()
    {
        foreach (int bad in new[] { 0, -1, 151 })
        {
            var g = Start();
            bool threw = false;
            try { DarkWanderer2023Rules.Setup2023Encounter(g, resumeDiabloHealth: bad); }
            catch (ArgumentOutOfRangeException) { threw = true; }
            Check(threw, "Resume health " + bad + " is rejected");
        }
        foreach (string soulstone in DarkWanderer2023Rules.SoulstonePool)
        {
            var g = Start();
            DarkWanderer2023Rules.Setup2023Encounter(g, resumeDiabloHealth: 87, activeSoulstoneId: soulstone);
            var boss = g.Player2;
            Check(IsCard(boss.Hero, DarkWanderer2023Rules.Hero2) && boss.Hero.Health == 87 &&
                boss.Hero.BaseHealth == 150 && boss.Hero.Damage == 63 &&
                IsCard(boss.Hero.HeroPower, DarkWanderer2023Rules.HeroPower) &&
                boss.SecretZone.HasSameCard(Cards.FromId(DarkWanderer2023Rules.Card4)) &&
                DarkWanderer2023Rules.IsPhase2(g) &&
                DarkWanderer2023Rules.RemainingDiabloHealth(g) == 87,
                "Resume at 87 HP starts Diablo with Black Soulstone armed (" + soulstone + ")");
            if (IsCard(boss.Hero, DarkWanderer2023Rules.Card4_1) || soulstone == DarkWanderer2023Rules.Card4_1)
            {
                Check(HasEnchantment(boss, DarkWanderer2023Rules.Card4_1e1) &&
                    HasEnchantment(boss, DarkWanderer2023Rules.Card4_1e2),
                    "Faceless Soulstone enchantments attach on resume");
            }
            else if (soulstone == DarkWanderer2023Rules.Card4_2)
            {
                Check(HasEnchantment(boss, DarkWanderer2023Rules.Card4_2e),
                    "Nat Pagle's Soulstone enchantment attaches on resume");
            }
            else if (soulstone == DarkWanderer2023Rules.Card4_3)
            {
                Check(HasEnchantment(g.Player1, DarkWanderer2023Rules.Card4_3e) &&
                    HasEnchantment(boss, DarkWanderer2023Rules.Card4_3e),
                    "Distorted Soulstone enchantment attaches to both players on resume");
            }
        }
    }

    private static void FacelessSoulstone()
    {
        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g, resumeDiabloHealth: 87,
            activeSoulstoneId: DarkWanderer2023Rules.Card4_1);
        g.AuraUpdate();
        var heldPlayer = (Minion)Hold(g.Player1, "CS2_182");
        var heldBoss = (Minion)Hold(g.Player2, "CS2_131");
        var heldSpell = Hold(g.Player1, "CS2_108");
        g.AuraUpdate();
        Check(heldPlayer.Cost == 4 && heldPlayer.AttackDamage == 7 && heldPlayer.BaseHealth == 7,
            "Faceless Soulstone makes a player hand minion 4 mana 7/7");
        Check(heldBoss.Cost == 4 && heldBoss.AttackDamage == 7 && heldBoss.BaseHealth == 7,
            "Faceless Soulstone makes a boss hand minion 4 mana 7/7");
        Check(heldSpell.Cost == Cards.FromId("CS2_108").Cost,
            "Faceless Soulstone leaves hand spells alone");
        var boardPlayer = Summon(g.Player1, "CS2_182");
        var boardBoss = Summon(g.Player2, "CS2_182");
        g.AuraUpdate();
        Check(boardPlayer.AttackDamage == 7 && boardPlayer.Health == 7 &&
            boardBoss.AttackDamage == 7 && boardBoss.Health == 7,
            "Faceless Soulstone makes minions on both boards 7/7");

        var played = Start();
        PlayByBoss(played, DarkWanderer2023Rules.Card4_1);
        played.AuraUpdate();
        var held = (Minion)Hold(played.Player1, "CS2_182");
        played.AuraUpdate();
        Check(held.Cost == 4 && held.AttackDamage == 7 && held.BaseHealth == 7,
            "Playing Faceless Soulstone applies its hand aura");
    }

    private static void NatPagleSoulstone()
    {
        var g = Start();
        DarkWanderer2023Rules.Setup2023Encounter(g, resumeDiabloHealth: 87,
            activeSoulstoneId: DarkWanderer2023Rules.Card4_2);
        Check(HasEnchantment(g.Player2, DarkWanderer2023Rules.Card4_2e),
            "Nat Pagle's Soulstone enchantment is attached");

        bool playerDraws = false, playerSkips = false, bossDraws = false, bossSkips = false;
        for (int seed = 1; seed <= 30; seed++)
        {
            var seeded = Start(seed);
            DarkWanderer2023Rules.Setup2023Encounter(seeded, resumeDiabloHealth: 87,
                activeSoulstoneId: DarkWanderer2023Rules.Card4_2);
            int playerBefore = seeded.Player1.HandZone.Count;
            int bossBefore = seeded.Player2.HandZone.Count;
            seeded.Process(EndTurnTask.Any(seeded.Player1));
            int playerDelta = seeded.Player1.HandZone.Count - playerBefore;
            int bossDelta = seeded.Player2.HandZone.Count - bossBefore;
            Check(playerDelta == 0 || playerDelta == 1,
                "Nat Pagle's draw for Player1 is at most one per turn start");
            Check(bossDelta == 1 || bossDelta == 2,
                "Nat Pagle's draw for the boss is at most one on top of the turn draw");
            playerDraws |= playerDelta == 1;
            playerSkips |= playerDelta == 0;
            bossDraws |= bossDelta == 2;
            bossSkips |= bossDelta == 1;
        }
        Check(playerDraws && playerSkips && bossDraws && bossSkips,
            "Across seeds both players show 0-draw and draw outcomes at turn start");
    }

    private static void DistortedSoulstone()
    {
        var playerCast = Start();
        DarkWanderer2023Rules.Setup2023Encounter(playerCast, resumeDiabloHealth: 87,
            activeSoulstoneId: DarkWanderer2023Rules.Card4_3);
        var playerTarget = SummonTough(playerCast.Player2, "CS2_182", 20);
        var playerFriendly = SummonTough(playerCast.Player1, "CS2_182", 20);
        Play(playerCast.Player1, DarkWanderer2023Rules.Card1);
        Check(playerTarget.Damage == 12 && playerFriendly.Damage == 0,
            "A player spell casts an additional time under Distorted Soulstone");

        var bossCast = Start();
        DarkWanderer2023Rules.Setup2023Encounter(bossCast, resumeDiabloHealth: 87,
            activeSoulstoneId: DarkWanderer2023Rules.Card4_3);
        var bossTarget = SummonTough(bossCast.Player1, "CS2_182", 20);
        PlayByBoss(bossCast, DarkWanderer2023Rules.Card1);
        Check(bossTarget.Damage == 12, "A boss spell casts an additional time under Distorted Soulstone");

        var played = Start();
        PlayByBoss(played, DarkWanderer2023Rules.Card4_3);
        Check(HasEnchantment(played.Player1, DarkWanderer2023Rules.Card4_3e) &&
            HasEnchantment(played.Player2, DarkWanderer2023Rules.Card4_3e),
            "Playing Distorted Soulstone attaches its enchantment to both players");
    }
}
