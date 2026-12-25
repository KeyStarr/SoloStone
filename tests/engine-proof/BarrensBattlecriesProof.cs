using HsSim;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;

internal static class BarrensBattlecriesProof
{
    private static readonly string[] Wave11Ids =
    {
        "BAR_060", "BAR_061", "BAR_062", "BAR_745", "WC_024"
    };

    internal static void Run()
    {
        AdmissionAndMetadata();
        SummonRushHog();
        BuffWeapon();
        MurlocCondition();
        DamageOwnHero();
        WeaponCondition();
        Console.WriteLine("PASS Barrens Battlecries (Wave 11, 5 cards)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "BarrensBattlecries: " + message);

    private static Game NewGame(CardClass heroClass, int seed)
    {
        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            Logging = false,
            History = true,
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = heroClass,
            Player2HeroClass = heroClass,
            Player1Deck = deck,
            Player2Deck = deck.ToList()
        });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            foreach (var opening in owner.HandZone.ToArray())
            {
                owner.HandZone.Remove(opening);
                owner.SetasideZone.Add(opening);
            }
            owner.BaseMana = 10;
            owner.UsedMana = 0;
        }
        return game;
    }

    private static IPlayable AddToHand(Controller player, string cardId) =>
        Entity.FromCard(player, Cards.FromId(cardId), zone: player.HandZone);

    private static Minion Summon(Controller player, string cardId) =>
        (Minion)Entity.FromCard(player, Cards.FromId(cardId), zone: player.BoardZone);

    private static void Play(Game game, IPlayable card)
    {
        var task = card.Controller.Options().FirstOrDefault(candidate =>
            candidate.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && candidate.Source?.Id == card.Id
            && candidate.Target == null);
        Check(task != null && game.Process(task), "legal untargeted play of " + card.Card.Id);
    }

    private static void Case(string id, CardClass heroClass, Action<Game, Controller, string> scenario)
    {
        for (int seat = 0; seat < 2; seat++)
        {
            for (int seed = 1; seed <= 3; seed++)
            {
                var game = NewGame(heroClass, seed);
                Controller player = game.Player1;
                if (seat == 1)
                {
                    Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "turn reaches seat 2 for " + id);
                    player = game.Player2;
                    foreach (var opening in player.HandZone.ToArray())
                    {
                        player.HandZone.Remove(opening);
                        player.SetasideZone.Add(opening);
                    }
                    player.BaseMana = 10;
                    player.UsedMana = 0;
                }
                scenario(game, player, id);
                Check(Canonical.State(game) == Canonical.State(game.CloneExact(history: true)), "exact clone after " + id);
                Check(Canonical.State(game) == Canonical.State(Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools)),
                    "snapshot after " + id);
            }
        }
    }

    private static void AdmissionAndMetadata()
    {
        Check(Wave11Ids.Length == 5 && Wave11Ids.Distinct(StringComparer.Ordinal).Count() == 5,
            "Wave 11 has five unique IDs");
        Check(WildCatalog.CurrentPoolVersion == 11, "WildCatalog currentPoolVersion is 11");
        Check(WildCatalog.Waves.Last().PoolVersion == 11
            && WildCatalog.Waves.Last().CardIds.OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(Wave11Ids),
            "Wave 11 contains exactly the five proven cards");
        Check(WildCatalog.IdsAtVersion(10).Count == 2332
            && WildCatalog.IdsAtVersion(11).Count == 2337,
            "Wave 11 only grows Wave 10 by five cards");

        foreach (string id in Wave11Ids)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Collectible && card.Implemented, id + " is a collectible implemented card");
            Check(WildCatalog.IsAdmitted(id), id + " is admitted");
            Check(!SabberStoneCore.CardSets.Client.StandardSets.CollectibleIds.Contains(id),
                id + " remains outside the Standard corpus");
        }

        var hog = Cards.FromId("BAR_060t");
        Check(hog != null && !hog.Collectible && hog.Implemented && hog[GameTag.RUSH] > 0
            && hog.ATK == 2 && hog.Health == 1, "BAR_060t is the implemented 2/1 Rush Hog token");
        Check(!WildCatalog.IsAdmitted("BAR_060t"), "the generated Hog is not a deck card");

        foreach (string id in new[] { "BAR_061e", "BAR_062e", "WC_024e" })
        {
            var enchantment = Cards.FromId(id);
            Check(enchantment != null && !enchantment.Collectible && enchantment.Implemented
                && enchantment.Power?.Enchant != null, id + " is an implemented enchantment");
        }

        var barrens = Cards.FromId("BAR_061");
        var shamanCard = Cards.FromId("BAR_062");
        var warriorCard = Cards.FromId("WC_024");
        Check(barrens.Cost == 3 && barrens.ATK == 4 && barrens.Health == 3 && barrens.Class == CardClass.NEUTRAL,
            "BAR_061 is a 3-Cost 4/3 Neutral minion");
        Check(shamanCard.Cost == 2 && shamanCard.ATK == 3 && shamanCard.Health == 2
            && shamanCard.Class == CardClass.NEUTRAL && shamanCard.IsRace(Race.MURLOC),
            "BAR_062 is a 2-Cost 3/2 Neutral Murloc");
        Check(warriorCard.Cost == 2 && warriorCard.ATK == 2 && warriorCard.Health == 3
            && warriorCard.Class == CardClass.WARRIOR, "WC_024 is a 2-Cost 2/3 Warrior card");
    }

    private static void SummonRushHog()
    {
        Case("BAR_060", CardClass.MAGE, (game, player, id) =>
        {
            Play(game, AddToHand(player, id));
            Check(player.BoardZone.Any(minion => minion.Card.Id == id), "BAR_060 reaches the board");
            var hog = player.BoardZone.SingleOrDefault(minion => minion.Card.Id == "BAR_060t");
            Check(hog != null && hog.AttackDamage == 2 && hog.Health == 1 && hog.IsRush,
                "BAR_060 summons one 2/1 Rush Hog");
        });

        Case("BAR_060-one-slot", CardClass.MAGE, (game, player, id) =>
        {
            for (int i = 0; i < 5; i++) Summon(player, "CS2_182");
            Play(game, AddToHand(player, "BAR_060"));
            Check(player.BoardZone.Count == 7 && player.BoardZone.Count(minion => minion.Card.Id == "BAR_060t") == 1,
                "BAR_060 uses the final slot for its Hog when the source already entered play");
        });

        Case("BAR_060-no-slot", CardClass.MAGE, (game, player, id) =>
        {
            for (int i = 0; i < 6; i++) Summon(player, "CS2_182");
            Play(game, AddToHand(player, "BAR_060"));
            Check(player.BoardZone.Count == 7 && player.BoardZone.Count(minion => minion.Card.Id == "BAR_060t") == 0,
                "BAR_060 does not exceed the seven-minion board limit");
        });
    }

    private static void BuffWeapon()
    {
        Case("BAR_061", CardClass.WARRIOR, (game, player, id) =>
        {
            Play(game, AddToHand(player, id));
            Check(player.Hero.Weapon == null && player.BoardZone.Any(minion => minion.Card.Id == id),
                "BAR_061 is safe without an equipped weapon");
        });

        Case("BAR_061-weapon", CardClass.WARRIOR, (game, player, id) =>
        {
            Check(new WeaponTask("CS2_106").Process(game, player, player.Hero, null) == TaskState.COMPLETE,
                "test weapon equipped");
            var weapon = player.Hero.Weapon;
            int attack = weapon.AttackDamage;
            int durability = weapon.Durability;
            Play(game, AddToHand(player, "BAR_061"));
            Check(player.Hero.Weapon == weapon && weapon.AttackDamage == attack + 1
                && weapon.Durability == durability, "BAR_061 gives only the equipped weapon +1 Attack");
        });
    }

    private static void MurlocCondition()
    {
        Case("BAR_062-self", CardClass.MAGE, (game, player, id) =>
        {
            var card = AddToHand(player, "BAR_062");
            Play(game, card);
            var source = player.BoardZone.Single(minion => minion.Card.Id == "BAR_062");
            Check(source.AttackDamage == 4 && source.Health == 3,
                "BAR_062 counts itself because the source is on the board during its Battlecry");
        });

        Case("BAR_062-other-murloc", CardClass.MAGE, (game, player, id) =>
        {
            var ally = Summon(player, "CS2_168");
            Check(ally.IsRace(Race.MURLOC), "test fixture is a Murloc");
            Play(game, AddToHand(player, "BAR_062"));
            var source = player.BoardZone.Single(minion => minion.Card.Id == "BAR_062");
            Check(source.AttackDamage == 4 && source.Health == 3 && ally.AttackDamage == 2 && ally.Health == 1,
                "BAR_062 gains +1/+1 once and does not buff the other Murloc");
        });
    }

    private static void DamageOwnHero()
    {
        Case("BAR_745", CardClass.MAGE, (game, player, id) =>
        {
            int enemyDamage = player.Opponent.Hero.Damage;
            Play(game, AddToHand(player, id));
            Check(player.Hero.Health == 27 && player.Hero.Damage == 3 && player.Opponent.Hero.Damage == enemyDamage,
                "BAR_745 deals 3 only to its controller's hero");
        });
    }

    private static void WeaponCondition()
    {
        Case("WC_024-no-weapon", CardClass.WARRIOR, (game, player, id) =>
        {
            Play(game, AddToHand(player, "WC_024"));
            var source = player.BoardZone.Single(minion => minion.Card.Id == "WC_024");
            Check(source.AttackDamage == 2 && source.Health == 3, "WC_024 does not buff without a weapon");
        });

        Case("WC_024-weapon", CardClass.WARRIOR, (game, player, id) =>
        {
            Check(new WeaponTask("CS2_106").Process(game, player, player.Hero, null) == TaskState.COMPLETE,
                "test weapon equipped");
            Play(game, AddToHand(player, "WC_024"));
            var source = player.BoardZone.Single(minion => minion.Card.Id == "WC_024");
            Check(source.AttackDamage == 3 && source.Health == 4, "WC_024 gains +1/+1 while a weapon is equipped");
        });
    }
}
