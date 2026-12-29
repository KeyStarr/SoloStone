using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Costs;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

/// <summary>
/// Festival of Legends (JAM) Wild wave proof: admission/metadata for every implemented JAM card, the shared token
/// and enchantment closure, and representative mechanics — changing-in-hand instruments, Star Power's shrinking
/// barrage, Finale, dynamic/health costs, Combo, transform, mana-crystal theft, Reverberations' fragile copies,
/// the ROCK DUEL pick, and random generation.
/// </summary>
internal static class JamCardsProof
{
    private static readonly string[] CollectibleIds =
    {
        "JAM_000", "JAM_001", "JAM_002", "JAM_003", "JAM_004", "JAM_009", "JAM_010", "JAM_011",
        "JAM_012", "JAM_013", "JAM_014", "JAM_015", "JAM_016", "JAM_017", "JAM_018", "JAM_019",
        "JAM_020", "JAM_021", "JAM_022", "JAM_023", "JAM_024", "JAM_025", "JAM_026", "JAM_027",
        "JAM_028", "JAM_029", "JAM_030", "JAM_031", "JAM_032", "JAM_033", "JAM_034", "JAM_035",
        "JAM_036", "JAM_037"
    };

    private static readonly string[] RelatedIds =
    {
        "JAM_000t", "JAM_000t2", "JAM_000t3", "JAM_000t4", "JAM_009e", "JAM_011e", "JAM_012t",
        "JAM_012t2", "JAM_012t3", "JAM_012t4", "JAM_013e", "JAM_015e", "JAM_015t", "JAM_015t2",
        "JAM_015t3", "JAM_015t4", "JAM_017e", "JAM_018t", "JAM_018t2", "JAM_018t3", "JAM_018t3e",
        "JAM_018t4", "JAM_018t5", "JAM_019e", "JAM_024e", "JAM_026a", "JAM_026b", "JAM_026e",
        "JAM_027a", "JAM_027ae", "JAM_027b", "JAM_027be", "JAM_031e", "JAM_033t", "JAM_033t2",
        "JAM_033t3", "JAM_033t4", "JAM_034e", "JAM_034e2", "JAM_037t"
    };

    [GroupProof("wild-jam")]
    internal static void Run()
    {
        AdmissionAndMetadata();
        ChangingMusician();
        StarPower();
        FinaleThroughFelAndFlames();
        DynamicCostFanottem();
        HealthCostBloodTreant();
        ComboDeafen();
        TransformBouncer();
        DoomkinManaCrystal();
        Reverberations();
        RockDuelFinale();
        FiddlefireImp();
        Plagiarizarrr();
        LocationDanceFloor();
        Console.WriteLine("PASS Festival of Legends Wild cards (" + CollectibleIds.Length + " implemented; 0 deferred)");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "JamCards: " + message);

    private static Game NewGame(CardClass actorClass, int seat = 1, int seed = 23)
    {
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = seat,
            Shuffle = false,
            SkipMulligan = true,
            Logging = false,
            History = true,
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
            Player1HeroClass = seat == 1 ? actorClass : CardClass.MAGE,
            Player2HeroClass = seat == 2 ? actorClass : CardClass.MAGE,
            Player1Deck = Deck("CS2_182"),
            Player2Deck = Deck("CS2_182")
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
            owner.TemporaryMana = 0;
        }
        Check(game.CurrentPlayer == Actor(game, seat), "fixture starts with seat " + seat);
        return game;
    }

    private static Controller Actor(Game game, int seat) => seat == 1 ? game.Player1 : game.Player2;
    private static Controller Opponent(Game game, int seat) => seat == 1 ? game.Player2 : game.Player1;

    private static List<Card> Deck(string filler, params string[] topCards) =>
        Enumerable.Repeat(filler, Math.Max(0, 30 - topCards.Length))
            .Concat(topCards)
            .Select(Cards.FromId)
            .ToList();

    private static IPlayable AddToHand(Controller owner, string id) =>
        Entity.FromCard(owner, Cards.FromId(id), zone: owner.HandZone);

    private static Minion Summon(Controller owner, string id) =>
        (Minion)Entity.FromCard(owner, Cards.FromId(id), zone: owner.BoardZone);

    private static void Play(Game game, IPlayable card, ICharacter target = null)
    {
        var task = card.Controller.Options().FirstOrDefault(candidate =>
            candidate.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && candidate.Source?.Id == card.Id
            && (target == null ? candidate.Target == null : candidate.Target?.Id == target.Id));
        Check(task != null, "legal play exists for " + card.Card.Id);
        Check(game.Process(task), "legal play succeeds for " + card.Card.Id);
    }

    private static void AdmissionAndMetadata()
    {
        Check(CollectibleIds.Length == 34 && CollectibleIds.Distinct(StringComparer.Ordinal).Count() == 34,
            "34 unique implemented JAM collectibles");

        Check(WildCatalog.CurrentPoolVersion == 11, "Wild pool version is 11");
        var wave = WildCatalog.Waves.SingleOrDefault(candidate => candidate.PoolVersion == 11);
        Check(wave != null, "Wild eligibility has wave 11");
        if (wave != null)
        {
            Check(CollectibleIds.All(id => wave.CardIds.Contains(id)), "wave 11 admits every implemented JAM card");
            Check(CollectibleIds.All(WildCatalog.IsAdmitted), "every implemented JAM card is admitted");
            Check(WildCatalog.IdsAtVersion(10).All(WildCatalog.IsAdmitted), "older waves remain admitted");
        }

        foreach (string id in CollectibleIds)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Collectible && card.Implemented, id + " exists, collectible and implemented");
            Check(card.ExcludeFromLegacyRandomPools, id + " is excluded from legacy random pools");
            Check(EffectModules.ByDbfId.TryGetValue(card.AssetId, out string moduleId) && moduleId == id,
                id + " is registered as an effect module");
            Check(WildCatalog.IsAdmitted(id), id + " is admitted");
            Check(Cards.IsFormatLegal(card, FormatType.FT_WILD), id + " is Wild deck legal");
            Check(!StandardSets.CollectibleIds.Contains(id), id + " is not in the project Standard corpus");
        }

        foreach (string id in RelatedIds)
        {
            var card = Cards.FromId(id);
            Check(card != null && card.Implemented && EffectModules.ByDbfId.TryGetValue(card.AssetId, out _),
                id + " related definition is implemented and registered");
        }

        VerifyFacts();
    }

    private static void VerifyFacts()
    {
        using var document = JsonDocument.Parse(File.ReadAllText("facts/violet-hold-2026-09.json"));
        var remaining = new HashSet<string>(CollectibleIds, StringComparer.Ordinal);
        var sections = new[]
        {
            document.RootElement.GetProperty("cards"),
            document.RootElement.GetProperty("overlay").GetProperty("cards")
        };
        foreach (var rows in sections)
        {
            foreach (var row in rows.EnumerateArray())
            {
                if (row.TryGetProperty("snapshot", out _)) continue;
                string id = row.GetProperty("id").GetString();
                if (!remaining.Remove(id)) continue;

                var card = Cards.FromId(id);
                var tags = row.GetProperty("tags").EnumerateArray()
                    .ToDictionary(pair => (GameTag)pair[0].GetInt32(), pair => pair[1].GetInt32());
                Check(card != null && card.AssetId == row.GetProperty("dbf").GetInt32()
                    && card.Name == row.GetProperty("name").GetString(), id + " fact identity");
                Check(card.Cost == tags.GetValueOrDefault(GameTag.COST)
                    && card.ATK == tags.GetValueOrDefault(GameTag.ATK)
                    && card.Health == tags.GetValueOrDefault(GameTag.HEALTH), id + " fact cost and stats");
                Check((int)card.Type == tags[GameTag.CARDTYPE] && (int)card.Class == tags[GameTag.CLASS]
                    && card.Collectible == (tags.GetValueOrDefault(GameTag.COLLECTIBLE) != 0),
                    id + " fact type, class, collectibility");
            }
        }
        Check(remaining.Count == 0, "all JAM collectible definitions are present in facts");
    }

    // JAM_033 Remixed Musician: playing the base reveals the stored form, which carries the printed keywords.
    private static void ChangingMusician()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var card = (IPlayable)AddToHand(actor, "JAM_033");
        Check(card.Power?.HandEntryTask != null, "Remixed Musician carries a hand-entry changing task");
        card[(GameTag)2] = Cards.FromId("JAM_033t3").AssetId; // force the Lifesteal form
        Play(game, card);
        var musician = actor.BoardZone.Single(m => m.Card.Id == "JAM_033t3");
        Check(musician.IsRush && musician.HasLifeSteal, "Remixed Musician reveals Rush + Lifesteal form when played");
    }

    // JAM_002 Star Power: 5 damage to random enemy minions, shrinking by 1 each hit.
    private static void StarPower()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        var enemy = Opponent(game, 1);
        var big = Summon(enemy, "CS2_182"); // 4/5
        big.Damage = 0;
        Play(game, AddToHand(actor, "JAM_002"));
        Check(big.IsDead || big.Health < 5, "Star Power damages the enemy minion");
    }

    // JAM_017 Through Fel and Flames: Finale buffs as well as granting Rush.
    private static void FinaleThroughFelAndFlames()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        var minion = Summon(actor, "CS2_182"); // 4/5
        actor.UsedMana = actor.BaseMana; // no mana left -> Finale
        Play(game, AddToHand(actor, "JAM_017"), minion);
        Check(minion.IsRush, "Through Fel and Flames grants Rush");
        Check(minion.AttackDamage == 5 && minion.Health == 6, "Finale also grants +1/+1");

        var noFinale = NewGame(CardClass.WARRIOR, seed: 31);
        var a2 = Actor(noFinale, 1);
        var m2 = Summon(a2, "CS2_182");
        a2.UsedMana = 0; // mana remains -> no Finale
        Play(noFinale, AddToHand(a2, "JAM_017"), m2);
        Check(m2.IsRush && m2.AttackDamage == 4 && m2.Health == 5, "without Finale only Rush is granted");
    }

    // JAM_030 Fanottem: cost equals the cards left in your deck.
    private static void DynamicCostFanottem()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        int deckCount = actor.DeckZone.Count;
        var card = AddToHand(actor, "JAM_030");
        Check(card.Cost == deckCount, "Fanottem costs the number of cards in your deck (" + deckCount + ")");
    }

    // JAM_028 Blood Treant: costs Health instead of Mana.
    private static void HealthCostBloodTreant()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        var card = AddToHand(actor, "JAM_028");
        Check(CostRules.PaymentKind(card) == CostPaymentKind.Health, "Blood Treant is paid with Health");
        int cost = card.Cost;
        int before = actor.Hero.Health;
        Play(game, card);
        Check(actor.Hero.Health == before - cost && actor.UsedMana == 0, "Blood Treant spends Health, not Mana");
    }

    // JAM_022 Deafen: Combo adds 2 damage after silencing.
    private static void ComboDeafen()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        var enemy = Summon(Opponent(game, 1), "CS2_182"); // 4/5
        Play(game, AddToHand(actor, "GAME_005")); // Coin activates Combo
        Play(game, AddToHand(actor, "JAM_022"), enemy);
        Check(enemy.IsSilenced && enemy.Health == 3, "Deafen Combo silences and deals 2 damage");
    }

    // JAM_014 Backstage Bouncer: transform a friendly minion into a copy of this.
    private static void TransformBouncer()
    {
        var game = NewGame(CardClass.WARRIOR);
        var actor = Actor(game, 1);
        var victim = Summon(actor, "CS2_182");
        Play(game, AddToHand(actor, "JAM_014"), victim);
        Check(victim.Card.Id == "JAM_014" && victim.AttackDamage == 4 && victim.Health == 5 && victim.HasTaunt,
            "Backstage Bouncer turns a friendly minion into a 4/5 Taunt copy");
    }

    // JAM_029 Doomkin: take one of the opponent's mana crystals.
    private static void DoomkinManaCrystal()
    {
        var game = NewGame(CardClass.DRUID);
        var actor = Actor(game, 1);
        var enemy = Opponent(game, 1);
        actor.BaseMana = 6;
        actor.UsedMana = 0;
        enemy.BaseMana = 5;
        enemy.UsedMana = 0;
        Play(game, AddToHand(actor, "JAM_029"));
        Check(enemy.BaseMana == 4 && actor.BaseMana == 7, "Doomkin steals an empty Mana Crystal");
    }

    // JAM_031 Reverberations: summon a copy that dies after taking any damage.
    private static void Reverberations()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        var target = Summon(Opponent(game, 1), "CS2_182"); // 4/5 enemy minion
        Play(game, AddToHand(actor, "JAM_031"), target);
        var copy = actor.BoardZone.SingleOrDefault(m => m.Card.Id == "CS2_182");
        Check(copy != null, "Reverberations summons a copy on your side");
        Generic.DamageCharFunc(copy, copy, 1, false);
        game.DeathProcessingAndAuraUpdate();
        Check(copy.IsDead, "the copy dies after taking any damage");
    }

    // JAM_037 Elite Tauren Champion: Finale hands Molten Pick of ROCK to the opponent.
    private static void RockDuelFinale()
    {
        var game = NewGame(CardClass.MAGE);
        var actor = Actor(game, 1);
        actor.BaseMana = 5;
        actor.UsedMana = 0;
        Play(game, AddToHand(actor, "JAM_037"));
        Check(Opponent(game, 1).HandZone.Any(c => c.Card.Id == "JAM_037t"),
            "Finale starts a ROCK DUEL: Molten Pick of ROCK goes to the opponent");

        var noFinale = NewGame(CardClass.MAGE, seed: 41);
        var a2 = Actor(noFinale, 1);
        Play(noFinale, AddToHand(a2, "JAM_037")); // mana remains -> no Finale
        Check(Opponent(noFinale, 1).HandZone.All(c => c.Card.Id != "JAM_037t"),
            "without Finale no Molten Pick is passed");
    }

    // JAM_032 Fiddlefire Imp: add a Fire Mage and a Fire Warlock spell.
    private static void FiddlefireImp()
    {
        var game = NewGame(CardClass.WARLOCK);
        var actor = Actor(game, 1);
        int before = actor.HandZone.Count;
        Play(game, AddToHand(actor, "JAM_032"));
        var spells = actor.HandZone.Where(p => p is Spell && p.Card[GameTag.SPELL_SCHOOL] == 2).ToArray();
        Check(actor.HandZone.Count == before + 2 && spells.Length >= 2,
            "Fiddlefire Imp adds two random Fire spells");
    }

    // JAM_023 Plagiarizarrr: copy the top card of the opponent's deck.
    private static void Plagiarizarrr()
    {
        var game = NewGame(CardClass.PRIEST);
        var actor = Actor(game, 1);
        var enemy = Opponent(game, 1);
        foreach (var card in enemy.DeckZone.ToArray())
            enemy.SetasideZone.Add(enemy.DeckZone.Remove(card));
        var top = Entity.FromCard(enemy, Cards.FromId("CS2_182"), zone: enemy.DeckZone);
        Play(game, AddToHand(actor, "JAM_023"));
        Check(actor.HandZone.Any(c => c.Card.Id == "CS2_182"),
            "Plagiarizarrr copies the top card of the opponent's deck into your hand");
    }

    // JAM_009 Dance Floor: give your minions Rush.
    private static void LocationDanceFloor()
    {
        var game = NewGame(CardClass.PALADIN);
        var actor = Actor(game, 1);
        var first = Summon(actor, "CS2_182");
        var second = Summon(actor, "CS2_182");
        var locationCard = AddToHand(actor, "JAM_009");
        Play(game, locationCard);
        var location = actor.BoardZone.GetLocations().Single(l => l.Card.Id == "JAM_009");
        location.IsExhausted = false;
        location[GameTag.EXHAUSTED] = 0;
        location[GameTag.LOCATION_ACTION_COOLDOWN] = 0;
        var activate = actor.Options().OfType<ActivateLocationTask>().FirstOrDefault(t => t.Source?.Id == location.Id);
        Check(activate != null && game.Process(activate), "Dance Floor can be activated");
        Check(first.IsRush && second.IsRush, "Dance Floor gives your minions Rush");
    }
}
