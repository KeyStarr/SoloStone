using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class RumbleRunTeammatesProof
{
    private static readonly string[] ExpectedTeammates =
    {
        // Druid (6)
        "TRLA_121", "TRLA_122", "TRLA_123", "TRLA_124", "TRLA_125", "TRLA_127",
        // Mage (6)
        "TRLA_130", "TRLA_131", "TRLA_132", "TRLA_133", "TRLA_134", "TRLA_135",
        // Paladin (6)
        "TRLA_139", "TRLA_140", "TRLA_141", "TRLA_142", "TRLA_143", "TRLA_144",
        // Priest (6)
        "TRLA_148", "TRLA_149", "TRLA_150", "TRLA_151", "TRLA_152", "TRLA_153",
        // Shaman (6)
        "TRLA_156", "TRLA_157", "TRLA_158", "TRLA_159", "TRLA_160", "TRLA_161",
        // Hunter (6)
        "TRLA_164", "TRLA_165", "TRLA_166", "TRLA_167", "TRLA_168", "TRLA_169",
        // Warrior (6)
        "TRLA_172", "TRLA_173", "TRLA_174", "TRLA_175", "TRLA_176", "TRLA_177",
        // Warlock (6)
        "TRLA_180", "TRLA_181", "TRLA_182", "TRLA_183", "TRLA_184", "TRLA_185",
        // Rogue (6)
        "TRLA_188", "TRLA_189", "TRLA_190", "TRLA_191", "TRLA_192", "TRLA_193",
    };

    private static readonly string[] StartOfGameDrawTeammates =
    {
        "TRLA_121", // Water Spirit (Druid)
        "TRLA_135", // Fan of Flames (Mage)
        "TRLA_139", // Parading Marshal (Paladin)
        "TRLA_148", // Weaponized Zombie (Priest)
        "TRLA_156", // Deepsea Diver (Shaman)
        "TRLA_164", // Shadowmaw Panther (Hunter)
        "TRLA_172", // Rallying Quilboar (Warrior)
        "TRLA_180", // Leering Bat (Warlock)
        "TRLA_188", // Pesky Rascal (Rogue)
    };

    private static readonly HashSet<string> Covered = new(StringComparer.Ordinal);

    private static Game CreateGame(int seed = 1, CardClass player1Class = CardClass.ROGUE)
    {
        if (player1Class == CardClass.ROGUE)
        {
            var g = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
            g.Player1.BaseMana = 10;
            g.Player1.UsedMana = 0;
            g.Player2.BaseMana = 10;
            g.Player2.UsedMana = 0;
            return g;
        }

        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            Player1HeroClass = player1Class,
            Player2HeroClass = CardClass.MAGE,
            History = true,
            Logging = false,
            Player1Deck = deck.ToList(),
            Player2Deck = deck.ToList(),
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild,
        });
        game.StartGame();
        foreach (var owner in new[] { game.Player1, game.Player2 })
        {
            ClearHand(owner);
            owner.BaseMana = 10;
            owner.UsedMana = 0;
        }
        return game;
    }

    private static void ClearHand(Controller player)
    {
        foreach (var card in player.HandZone.ToArray())
        {
            player.HandZone.Remove(card);
            player.SetasideZone.Add(card);
        }
    }

    private static void SetDeck(Controller player, params string[] ids)
    {
        foreach (var card in player.DeckZone.ToArray())
        {
            player.DeckZone.Remove(card);
            player.SetasideZone.Add(card);
        }
        foreach (var id in ids)
            player.DeckZone.Add(Entity.FromCard(player, Cards.FromId(id)));
    }

    private static void AttackRush(Game game, Minion attacker, ICharacter target)
    {
        var task = attacker.Controller.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.MINION_ATTACK &&
            t.Source?.Id == attacker.Id &&
            t.Target?.Id == target.Id);
        Core2026Proof.Check(task != null && game.Process(task), $"{attacker.Card.Id} Rush attack accepted");
    }

    private static void VerifyParity(Game game, string id)
    {
        var state = Canonical.State(game);
        Core2026Proof.Check(state == Canonical.State(game.CloneExact(history: true)), $"{id} clone parity");
        var restored = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
        Core2026Proof.Check(state == Canonical.State(restored), $"{id} snapshot parity");
    }

    private static void Case(string id, Action<Game, Controller> scenario, int seed = 1, CardClass player1Class = CardClass.ROGUE)
    {
        Covered.Add(id);
        var card = Cards.FromId(id);
        Core2026Proof.Check(card != null && card.Implemented, $"{id} card registered and implemented");
        var game = CreateGame(seed, player1Class);
        scenario(game, game.Player1);
        VerifyParity(game, id);
    }

    internal static void Run()
    {
        Covered.Clear();

        StartOfGamePostMulliganDraw();

        // Druid (6)
        DruidTeammates();
        // Mage (6)
        MageTeammates();
        // Paladin (6)
        PaladinTeammates();
        // Priest (6)
        PriestTeammates();
        // Shaman (6)
        ShamanTeammates();
        // Hunter (6)
        HunterTeammates();
        // Warrior (6)
        WarriorTeammates();
        // Warlock (6)
        WarlockTeammates();
        // Rogue (6)
        RogueTeammates();

        var expected = ExpectedTeammates.ToHashSet(StringComparer.Ordinal);
        Core2026Proof.Check(Covered.Count == 54 && Covered.SetEquals(expected),
            "RumbleRunTeammatesProof coverage mismatch; missing: " +
            string.Join(", ", expected.Except(Covered)) +
            "; extra: " + string.Join(", ", Covered.Except(expected)));

        Console.WriteLine("RumbleRunTeammatesProof: PASS (54/54 Teammates + 9/9 Start-of-Game post-mulligan draws)");
    }

    private static void StartOfGamePostMulliganDraw()
    {
        for (int i = 0; i < StartOfGameDrawTeammates.Length; i++)
        {
            string id = StartOfGameDrawTeammates[i];
            // Place the Start-of-Game card at both ends of the unshuffled deck? Put 1 copy at top (end) so without
            // neverOpening exclusion it would be dealt first in the opening hand.
            var deck1 = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).Append(Cards.FromId(id)).ToList();
            var deck2 = Enumerable.Repeat(Cards.FromId("CS2_182"), 16).ToList();

            var game = new Game(new GameConfig
            {
                StartPlayer = 1,
                RandomSeed = 500 + i,
                Shuffle = false,
                SkipMulligan = false,
                History = true,
                Logging = false,
                Player1HeroClass = CardClass.MAGE,
                Player2HeroClass = CardClass.MAGE,
                Player1Deck = deck1,
                Player2Deck = deck2,
                FormatType = FormatType.FT_WILD,
                PoolFormat = GenerationFormat.Wild,
            });
            game.StartGame();

            Core2026Proof.Check(game.Step == Step.BEGIN_MULLIGAN, $"{id}: game paused at BEGIN_MULLIGAN");
            Core2026Proof.Check(!game.Player1.HandZone.Any(c => c.Card.Id == id),
                $"{id}: NOT offered in opening mulligan hand");
            Core2026Proof.Check(game.Player1.Choice != null &&
                !game.Player1.Choice.Choices.Any(eid => game.IdEntityDic[eid].Card.Id == id),
                $"{id}: NOT in mulligan choice entities");
            Core2026Proof.Check(game.Player1.DeckZone.Any(c => c.Card.Id == id),
                $"{id}: remains in deck during mulligan");

            // Toss all opening cards for Player 1 to verify it is not dealt as a mulligan replacement either.
            Core2026Proof.Check(game.Process(ChooseTask.Mulligan(game.Player1, new List<int>())), $"{id}: P1 mulligan toss accepted");
            Core2026Proof.Check(game.Process(ChooseTask.Mulligan(game.Player2, game.Player2.Choice.Choices.ToList())), $"{id}: P2 mulligan keep accepted");
            Core2026Proof.Check(!game.Player1.HandZone.Any(c => c.Card.Id == id),
                $"{id}: NOT dealt as mulligan replacement");

            // Start of Game triggers run on MainBegin().
            game.MainBegin();
            Core2026Proof.Check(game.Step == Step.MAIN_ACTION, $"{id}: reached MAIN_ACTION");
            Core2026Proof.Check(game.Player1.HandZone.Any(c => c.Card.Id == id),
                $"{id}: IS drawn into hand at Start of Game");
            Core2026Proof.Check(!game.Player1.DeckZone.Any(c => c.Card.Id == id),
                $"{id}: removed from deck after Start of Game draw");
            VerifyParity(game, id + "_StartOfGame");
        }
    }

    // ========================================================================= Druid (6)

    private static void DruidTeammates()
    {
        // TRLA_121 Water Spirit: Start of Game: Draw this. Deathrattle: Gain 2 Mana Crystals.
        Case("TRLA_121", (g, p1) =>
        {
            p1.BaseMana = 3;
            p1.UsedMana = 0;
            p1.TemporaryMana = 0;
            var spirit = Summon(p1, "TRLA_121");
            Kill(g, spirit);
            Core2026Proof.Check(p1.BaseMana == 5 && p1.RemainingMana == 5, "TRLA_121 Deathrattle grants 2 full Mana Crystals");
        }, seed: 121);

        // TRLA_122 Direhorn Stomper: Rush. Overkill: Summon a minion from your deck with the highest Attack.
        Case("TRLA_122", (g, p1) =>
        {
            SetDeck(p1, "CS2_231", "CS2_182", "CS2_186"); // 1/1 Wisp, 4/5 Yeti, 7/7 War Golem
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            var stomper = (Minion)Play(g, p1, "TRLA_122");
            Core2026Proof.Check(stomper.IsRush, "TRLA_122 has Rush");
            AttackRush(g, stomper, enemyWisp);
            Core2026Proof.Check(p1.BoardZone.Any(m => m.Card.Id == "CS2_186"),
                "TRLA_122 Overkill summons highest-Attack minion (War Golem 7/7) from deck");
            Core2026Proof.Check(!p1.DeckZone.Any(c => c.Card.Id == "CS2_186"),
                "TRLA_122 removes summoned minion from deck");
        }, seed: 122);

        // TRLA_123 Succoring Skyscreamer: Whenever you gain Armor, draw a card. It costs (2) less.
        Case("TRLA_123", (g, p1) =>
        {
            ClearHand(p1);
            SetDeck(p1, "CS2_182"); // 4-mana Chillwind Yeti
            Summon(p1, "TRLA_123");
            Play(g, p1, "CS2_005"); // Claw: +2 Attack this turn, +2 Armor
            Core2026Proof.Check(p1.HandZone.Count == 1 && p1.HandZone[0].Card.Id == "CS2_182",
                "TRLA_123 draws a card when gaining Armor");
            Core2026Proof.Check(p1.HandZone[0].Cost == 2, "TRLA_123 discounts drawn card by (2): 4 -> 2");
        }, seed: 123);

        // TRLA_124 Zandalari Striker: After your hero attacks, give your minions +2 Attack.
        Case("TRLA_124", (g, p1) =>
        {
            var striker = Summon(p1, "TRLA_124"); // 2/5
            var yeti = Summon(p1, "CS2_182"); // 4/5
            Play(g, p1, "CS2_005"); // Claw gives hero +2 Attack
            Core2026Proof.Check(g.Process(HeroAttackTask.Any(p1, p1.Opponent.Hero)), "TRLA_124 hero attack accepted");
            Core2026Proof.Check(striker.AttackDamage == 4 && yeti.AttackDamage == 6,
                "TRLA_124 gives all friendly minions +2 Attack after hero attacks");
        }, seed: 124);

        // TRLA_125 The Fan Favorite: Overkill: Give your hero +10 Attack this turn.
        Case("TRLA_125", (g, p1) =>
        {
            var fan = Summon(p1, "TRLA_125"); // 10/10
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            Attack(g, fan, enemyWisp);
            Core2026Proof.Check(p1.Hero.AttackDamage == 10, "TRLA_125 Overkill gives friendly hero +10 Attack this turn");
            End(g);
            Core2026Proof.Check(p1.Hero.AttackDamage == 0, "TRLA_125 +10 Attack expires at end of turn");
        }, seed: 125);

        // TRLA_127 Astral Raptor: Rush. Overkill: Summon another Astral Raptor.
        Case("TRLA_127", (g, p1) =>
        {
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            var raptor = (Minion)Play(g, p1, "TRLA_127"); // 3/3 Rush
            Core2026Proof.Check(raptor.IsRush, "TRLA_127 has Rush");
            AttackRush(g, raptor, enemyWisp);
            Core2026Proof.Check(p1.BoardZone.Count(m => m.Card.Id == "TRLA_127") == 2,
                "TRLA_127 Overkill summons another Astral Raptor");
        }, seed: 127);
    }

    // ========================================================================= Mage (6)

    private static void MageTeammates()
    {
        // TRLA_130 Razzle Dazzler: Taunt. Battlecry: Fill your hand with Arcane Missiles.
        Case("TRLA_130", (g, p1) =>
        {
            ClearHand(p1);
            Add(p1, "CS2_182");
            var dazzler = (Minion)Play(g, p1, "TRLA_130");
            Core2026Proof.Check(dazzler.HasTaunt, "TRLA_130 has Taunt");
            Core2026Proof.Check(p1.HandZone.Count == 10 && p1.HandZone.Count(c => c.Card.Id == "EX1_277") == 9,
                "TRLA_130 Battlecry fills remaining hand slots with Arcane Missiles");
        }, seed: 130);

        // TRLA_131 Glyph Guardian: Whenever a character is Frozen, gain Spell Damage +1.
        Case("TRLA_131", (g, p1) =>
        {
            var guardian = Summon(p1, "TRLA_131");
            var enemyYeti = Summon(p1.Opponent, "CS2_182");
            Core2026Proof.Check(guardian.SpellPower == 0, "TRLA_131 starts at 0 Spell Damage");
            Play(g, p1, "CS2_024", enemyYeti); // Frostbolt freezes enemy minion
            Core2026Proof.Check(guardian.SpellPower == 1, "TRLA_131 gains +1 Spell Damage when minion is Frozen");
            int heroDmgBefore = p1.Opponent.Hero.Damage;
            Play(g, p1, "CS2_024", p1.Opponent.Hero); // Frostbolt deals 3+1=4 and freezes enemy hero
            Core2026Proof.Check(p1.Opponent.Hero.Damage == heroDmgBefore + 4, "TRLA_131 Spell Damage boosts subsequent Frostbolt");
            Core2026Proof.Check(guardian.SpellPower == 2, "TRLA_131 gains +1 Spell Damage when hero is Frozen");
        }, seed: 131);

        // TRLA_132 Frostweaver: Your Hero Power also Freezes the target. If the target is a Frozen minion, destroy it.
        Case("TRLA_132", (g, p1) =>
        {
            Summon(p1, "TRLA_132");
            var enemyYeti = Summon(p1.Opponent, "CS2_182"); // 4/5
            p1.BaseMana = 10;
            p1.UsedMana = 0;

            Core2026Proof.Check(g.Process(HeroPowerTask.Any(p1, enemyYeti)), "TRLA_132 first Fireblast accepted");
            Core2026Proof.Check(!enemyYeti.IsDead && enemyYeti.Damage == 1 && enemyYeti.IsFrozen,
                "TRLA_132 Hero Power freezes unfrozen enemy minion");

            p1.Hero.HeroPower.IsExhausted = false;
            p1.UsedMana = 0;
            Core2026Proof.Check(g.Process(HeroPowerTask.Any(p1, enemyYeti)), "TRLA_132 second Fireblast accepted");
            Core2026Proof.Check(enemyYeti.IsDead && !p1.Opponent.BoardZone.Contains(enemyYeti),
                "TRLA_132 Hero Power destroys already-Frozen enemy minion");

            p1.Hero.HeroPower.IsExhausted = false;
            p1.UsedMana = 0;
            Core2026Proof.Check(g.Process(HeroPowerTask.Any(p1, p1.Opponent.Hero)), "TRLA_132 Fireblast on hero accepted");
            Core2026Proof.Check(p1.Opponent.Hero.IsFrozen && !p1.Opponent.Hero.IsDead,
                "TRLA_132 Hero Power freezes enemy hero without destroying it");
        }, seed: 132, player1Class: CardClass.MAGE);

        // TRLA_133 Fireslinger: After you cast a spell, cast a Fireball at a random enemy.
        Case("TRLA_133", (g, p1) =>
        {
            Summon(p1, "TRLA_133");
            int dmgBefore = p1.Opponent.Hero.Damage;
            Play(g, p1, "CS2_023"); // Arcane Intellect (non-damaging spell)
            Core2026Proof.Check(p1.Opponent.Hero.Damage == dmgBefore + 6,
                "TRLA_133 casts a 6-damage Fireball at enemy after casting a spell");
        }, seed: 133);

        // TRLA_134 Showstopping Conjurer: Rush. Overkill: Draw a spell from your deck.
        Case("TRLA_134", (g, p1) =>
        {
            ClearHand(p1);
            SetDeck(p1, "CS2_182", "CS2_182", "CS2_029");
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            var conjurer = (Minion)Play(g, p1, "TRLA_134");
            Core2026Proof.Check(conjurer.IsRush, "TRLA_134 has Rush");
            AttackRush(g, conjurer, enemyWisp);
            Core2026Proof.Check(p1.HandZone.Count == 1 && p1.HandZone[0].Card.Id == "CS2_029",
                "TRLA_134 Overkill draws spell from deck");
            Core2026Proof.Check(!p1.DeckZone.Any(c => c.Card.Id == "CS2_029"), "TRLA_134 removes drawn spell from deck");
        }, seed: 134);

        // TRLA_135 Fan of Flames: Start of Game: Draw this. Battlecry: Upgrade your Hero Power.
        Case("TRLA_135", (g, p1) =>
        {
            Core2026Proof.Check(p1.Hero.HeroPower.Card.Id == "CS2_034", "TRLA_135 starts with basic Mage Hero Power");
            Play(g, p1, "TRLA_135");
            Core2026Proof.Check(p1.Hero.HeroPower.Card.Id == "AT_132_MAGE",
                "TRLA_135 Battlecry upgrades Hero Power to Fireblast Rank 2");
        }, seed: 135, player1Class: CardClass.MAGE);
    }

    // ========================================================================= Paladin (6)

    private static void PaladinTeammates()
    {
        // TRLA_139 Parading Marshal: Start of Game: Draw this. Battlecry: Equip a Truesilver Champion.
        Case("TRLA_139", (g, p1) =>
        {
            Play(g, p1, "TRLA_139");
            Core2026Proof.Check(p1.Hero.Weapon != null && p1.Hero.Weapon.Card.Id == "CS2_097" &&
                p1.Hero.Weapon.AttackDamage == 4 && p1.Hero.Weapon.Durability == 2,
                "TRLA_139 Battlecry equips a 4/2 Truesilver Champion");
        }, seed: 139);

        // TRLA_140 Blessed One: Battlecry: Draw spells until your hand is full.
        Case("TRLA_140", (g, p1) =>
        {
            ClearHand(p1);
            SetDeck(p1, Enumerable.Repeat("CS2_182", 5).Concat(Enumerable.Repeat("CS2_029", 12)).ToArray());
            Play(g, p1, "TRLA_140");
            Core2026Proof.Check(p1.HandZone.Count == 10 && p1.HandZone.All(c => c.Card.Type == CardType.SPELL),
                "TRLA_140 Battlecry draws spells until hand is full");
            Core2026Proof.Check(p1.DeckZone.Count(c => c.Card.Id == "CS2_182") == 5,
                "TRLA_140 leaves non-spell minions in deck");
        }, seed: 140);

        // TRLA_141 Lightchucker: After a character is healed, destroy a random enemy minion.
        Case("TRLA_141", (g, p1) =>
        {
            Summon(p1, "TRLA_141");
            Summon(p1.Opponent, "CS2_182");
            p1.Hero.Damage = 5;
            Play(g, p1, "CS2_007", p1.Hero); // Healing Touch
            Core2026Proof.Check(p1.Hero.Damage == 0, "TRLA_141 target character was healed");
            Core2026Proof.Check(p1.Opponent.BoardZone.Count == 0, "TRLA_141 destroys a random enemy minion after healing");
        }, seed: 141);

        // TRLA_142 The Walking Fort: Taunt. This minion can only take 1 damage at a time.
        Case("TRLA_142", (g, p1) =>
        {
            var fort = Summon(p1, "TRLA_142"); // 2/5 Taunt
            Core2026Proof.Check(fort.HasTaunt && fort.Health == 5, "TRLA_142 has Taunt and 5 Health");
            Play(g, p1, "CS2_029", fort); // 6-damage Fireball
            Core2026Proof.Check(!fort.IsDead && fort.Damage == 1 && fort.Health == 4,
                "TRLA_142 takes max 1 damage from a 6-damage Fireball");
        }, seed: 142);

        // TRLA_143 Gloryseeker: Whenever this minion takes damage, your hero takes it instead.
        Case("TRLA_143", (g, p1) =>
        {
            var gloryseeker = Summon(p1, "TRLA_143"); // 3/1
            int heroDmgBefore = p1.Hero.Damage;
            Play(g, p1, "CS2_029", gloryseeker); // 6-damage Fireball
            Core2026Proof.Check(!gloryseeker.IsDead && gloryseeker.Zone == p1.BoardZone &&
                gloryseeker.Damage == 0 && gloryseeker.Health == 1,
                "TRLA_143 takes 0 damage and survives");
            Core2026Proof.Check(p1.Hero.Damage == heroDmgBefore + 6,
                "TRLA_143 redirects 6 minion damage to friendly hero");
        }, seed: 143);

        // TRLA_144 Exactor of Justice: Divine Shield. Overkill: Gain Divine Shield.
        Case("TRLA_144", (g, p1) =>
        {
            var exactor = Summon(p1, "TRLA_144"); // 5/7 Divine Shield
            Core2026Proof.Check(exactor.HasDivineShield, "TRLA_144 starts with Divine Shield");
            Play(g, p1, "CS2_029", exactor); // Fireball pops Divine Shield without freezing or damaging
            Core2026Proof.Check(!exactor.HasDivineShield && exactor.Damage == 0,
                "TRLA_144 Divine Shield absorbs spell damage");
            var enemyTotem = Summon(p1.Opponent, "CS2_051"); // 0/2 Stoneclaw Totem
            Attack(g, exactor, enemyTotem);
            Core2026Proof.Check(enemyTotem.IsDead && exactor.HasDivineShield && exactor.Damage == 0,
                "TRLA_144 regains Divine Shield on Overkill");
        }, seed: 144);
    }

    // ========================================================================= Priest (6)

    private static void PriestTeammates()
    {
        // TRLA_148 Weaponized Zombie: Start of Game: Draw this. Deathrattle: Give a random friendly minion +1/+1.
        Case("TRLA_148", (g, p1) =>
        {
            var zombie = Summon(p1, "TRLA_148");
            var yeti = Summon(p1, "CS2_182"); // 4/5
            Kill(g, zombie);
            Core2026Proof.Check(yeti.AttackDamage == 5 && yeti.BaseHealth == 6 && yeti.Health == 6,
                "TRLA_148 Deathrattle gives random friendly minion +1/+1");
        }, seed: 148);

        // TRLA_149 Ghastcoiler: Deathrattle: Summon 2 random Deathrattle minions.
        Case("TRLA_149", (g, p1) =>
        {
            var ghastcoiler = Summon(p1, "TRLA_149");
            Kill(g, ghastcoiler);
            Core2026Proof.Check(p1.BoardZone.Count == 2 && p1.BoardZone.All(m => m.Card.Deathrattle),
                "TRLA_149 Deathrattle summons 2 random Deathrattle minions");
        }, seed: 149);

        // TRLA_150 Bloodwash Medic: Rush. Overkill: Add 3 healing spells to your hand.
        Case("TRLA_150", (g, p1) =>
        {
            ClearHand(p1);
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            var medic = (Minion)Play(g, p1, "TRLA_150"); // 3/5 Rush
            Core2026Proof.Check(medic.IsRush, "TRLA_150 has Rush");
            AttackRush(g, medic, enemyWisp);
            Core2026Proof.Check(p1.HandZone.Count == 3 && p1.HandZone.All(c =>
                c.Card.Type == CardType.SPELL &&
                c.Card.Text != null &&
                c.Card.Text.IndexOf("Restore", StringComparison.Ordinal) >= 0 &&
                c.Card.Text.IndexOf("Health", StringComparison.Ordinal) >= 0),
                "TRLA_150 Overkill adds 3 healing spells to hand");
        }, seed: 150);

        // TRLA_151 Bwonsamdi's Keeper: Battlecry: Restore all minions to full Health.
        Case("TRLA_151", (g, p1) =>
        {
            var friendly = Summon(p1, "CS2_182");
            var enemy = Summon(p1.Opponent, "CS2_182");
            friendly.Damage = 3;
            enemy.Damage = 4;
            Play(g, p1, "TRLA_151");
            Core2026Proof.Check(friendly.Damage == 0 && enemy.Damage == 0,
                "TRLA_151 Battlecry restores all friendly and enemy minions to full Health");
        }, seed: 151);

        // TRLA_152 Soulsapper: Deathrattle: Steal 2 spells from your opponent's deck.
        Case("TRLA_152", (g, p1) =>
        {
            ClearHand(p1);
            SetDeck(p1.Opponent, "CS2_182", "CS2_029", "CS2_024");
            var sapper = Summon(p1, "TRLA_152");
            Kill(g, sapper);
            Core2026Proof.Check(p1.HandZone.Count == 2 && p1.HandZone.All(c => c.Card.Type == CardType.SPELL),
                "TRLA_152 Deathrattle steals 2 spells from opponent deck");
            Core2026Proof.Check(p1.Opponent.DeckZone.Count == 1 && p1.Opponent.DeckZone[0].Card.Id == "CS2_182",
                "TRLA_152 leaves opponent's minion in deck");
        }, seed: 152);

        // TRLA_153 Conjuring Attendant: Your spells cost (2) less.
        Case("TRLA_153", (g, p1) =>
        {
            ClearHand(p1);
            var fireball = Add(p1, "CS2_029"); // 4-mana spell
            var yeti = Add(p1, "CS2_182"); // 4-mana minion
            var attendant = Summon(p1, "TRLA_153");
            Core2026Proof.Check(fireball.Cost == 2 && yeti.Cost == 4,
                "TRLA_153 aura discounts spells by (2) without discounting minions");
            Kill(g, attendant);
            Core2026Proof.Check(fireball.Cost == 4, "TRLA_153 discount ends when minion dies");
        }, seed: 153);
    }

    // ========================================================================= Shaman (6)

    private static void ShamanTeammates()
    {
        // TRLA_156 Deepsea Diver: Start of Game: Draw this. Battlecry: Unlock your Overloaded Mana Crystals.
        Case("TRLA_156", (g, p1) =>
        {
            p1.OverloadLocked = 2;
            p1.OverloadOwed = 3;
            Play(g, p1, "TRLA_156");
            Core2026Proof.Check(p1.OverloadLocked == 0 && p1.OverloadOwed == 0,
                "TRLA_156 Battlecry clears both locked and owed Overload crystals");
        }, seed: 156);

        // TRLA_157 Leap Frog: Battlecry: Deal 3 damage to a random enemy minion. If it dies, repeat this.
        Case("TRLA_157", (g, p1) =>
        {
            // Chain-kill 3 low-health enemy minions
            Summon(p1.Opponent, "CS2_231");
            Summon(p1.Opponent, "CS2_231");
            Summon(p1.Opponent, "CS2_231");
            Play(g, p1, "TRLA_157");
            Core2026Proof.Check(p1.Opponent.BoardZone.Count == 0,
                "TRLA_157 repeats 3-damage hits until all killable enemy minions die");

            // Stops after hitting a minion that survives
            var g2 = CreateGame(1570);
            Summon(g2.Player2, "CS2_182");
            Summon(g2.Player2, "CS2_182");
            Play(g2, g2.Player1, "TRLA_157");
            Core2026Proof.Check(g2.Player2.BoardZone.Count == 2 && g2.Player2.BoardZone.Sum(m => m.Damage) == 3,
                "TRLA_157 stops repeating when target survives 3 damage");
            VerifyParity(g2, "TRLA_157_survive");
        }, seed: 157);

        // TRLA_158 Overcharged Totem: After you Overload, deal 2 damage to all enemy minions.
        Case("TRLA_158", (g, p1) =>
        {
            Summon(p1, "TRLA_158");
            var enemy1 = Summon(p1.Opponent, "CS2_182");
            var enemy2 = Summon(p1.Opponent, "CS2_182");
            Play(g, p1, "EX1_250"); // Earth Elemental (Overload: 3)
            Core2026Proof.Check(enemy1.Damage == 2 && enemy2.Damage == 2,
                "TRLA_158 deals 2 damage to all enemy minions after Overloading");
        }, seed: 158);

        // TRLA_159 Croak Jouster: Battlecry: Discover a spell. If you're Overloaded, keep all 3.
        Case("TRLA_159", (g, p1) =>
        {
            // Not Overloaded -> standard Discover (pick 1 of 3)
            ClearHand(p1);
            p1.OverloadLocked = 0;
            p1.OverloadOwed = 0;
            Play(g, p1, "TRLA_159");
            Core2026Proof.Check(p1.Choice != null && p1.Choice.Choices.Count == 3,
                "TRLA_159 without Overload offers 3 Discover spell choices");
            Core2026Proof.Check(g.Process(ChooseTask.Pick(p1, p1.Choice.Choices[0])), "TRLA_159 Discover pick accepted");
            Core2026Proof.Check(p1.HandZone.Count == 1 && p1.HandZone[0].Card.Type == CardType.SPELL,
                "TRLA_159 without Overload adds 1 chosen spell to hand");

            // Overloaded -> keep all 3 spells immediately
            var g2 = CreateGame(1590);
            ClearHand(g2.Player1);
            g2.Player1.OverloadOwed = 1;
            Play(g2, g2.Player1, "TRLA_159");
            Core2026Proof.Check(g2.Player1.Choice == null && g2.Player1.HandZone.Count == 3 &&
                g2.Player1.HandZone.All(c => c.Card.Type == CardType.SPELL),
                "TRLA_159 while Overloaded keeps all 3 Discovered spells");
            VerifyParity(g2, "TRLA_159_overloaded");
        }, seed: 159);

        // TRLA_160 Naga Tonguelasher: Battlecry: Overload 3 of your opponent's Mana Crystals.
        Case("TRLA_160", (g, p1) =>
        {
            Core2026Proof.Check(p1.Opponent.OverloadOwed == 0, "TRLA_160 opponent starts with 0 Overload");
            Play(g, p1, "TRLA_160");
            Core2026Proof.Check(p1.Opponent.OverloadOwed == 3, "TRLA_160 Battlecry Overloads 3 opponent Mana Crystals");
        }, seed: 160);

        // TRLA_161 War Heralder: Rush. Overkill: Add 3 random Shaman spells to your hand.
        Case("TRLA_161", (g, p1) =>
        {
            ClearHand(p1);
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            var heralder = (Minion)Play(g, p1, "TRLA_161"); // 3/5 Rush
            Core2026Proof.Check(heralder.IsRush, "TRLA_161 has Rush");
            AttackRush(g, heralder, enemyWisp);
            Core2026Proof.Check(p1.HandZone.Count == 3 &&
                p1.HandZone.All(c => c.Card.Type == CardType.SPELL && c.Card.Class == CardClass.SHAMAN),
                "TRLA_161 Overkill adds 3 random Shaman spells to hand");
        }, seed: 161);
    }

    // ========================================================================= Hunter (6)

    private static void HunterTeammates()
    {
        // TRLA_164 Shadowmaw Panther: Your Beasts have Rush. Start of Game: Draw this.
        Case("TRLA_164", (g, p1) =>
        {
            Summon(p1, "TRLA_164");
            var raptor = Summon(p1, "CS2_172"); // 3/2 Beast
            var yeti = Summon(p1, "CS2_182"); // non-Beast
            var enemyYeti = Summon(p1.Opponent, "CS2_182");
            Core2026Proof.Check(raptor.IsRush && !yeti.IsRush, "TRLA_164 aura grants Rush only to friendly Beasts");
            AttackRush(g, raptor, enemyYeti);
            Core2026Proof.Check(enemyYeti.Damage == 3, "TRLA_164 Beast can immediately Rush-attack an enemy minion");
        }, seed: 164);

        // TRLA_165 Battlestarved Lynx: Battlecry: Draw Beasts until your hand is full.
        Case("TRLA_165", (g, p1) =>
        {
            ClearHand(p1);
            SetDeck(p1, Enumerable.Repeat("CS2_182", 4).Concat(Enumerable.Repeat("CS2_172", 12)).ToArray());
            Play(g, p1, "TRLA_165");
            Core2026Proof.Check(p1.HandZone.Count == 10 && p1.HandZone.All(c => c.Card.IsRace(Race.BEAST)),
                "TRLA_165 Battlecry draws Beasts until hand is full");
            Core2026Proof.Check(p1.DeckZone.Count(c => c.Card.Id == "CS2_182") == 4,
                "TRLA_165 leaves non-Beasts in deck");
        }, seed: 165);

        // TRLA_166 Troll Harbinger: Taunt. After a minion dies, add a random Hunter spell to your hand.
        Case("TRLA_166", (g, p1) =>
        {
            ClearHand(p1);
            var harbinger = Summon(p1, "TRLA_166");
            Core2026Proof.Check(harbinger.HasTaunt, "TRLA_166 has Taunt");
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            Kill(g, enemyWisp);
            Core2026Proof.Check(p1.HandZone.Count == 1 &&
                p1.HandZone[0].Card.Type == CardType.SPELL &&
                p1.HandZone[0].Card.Class == CardClass.HUNTER,
                "TRLA_166 adds a random Hunter spell to hand after a minion dies");
        }, seed: 166);

        // TRLA_167 Rabid Saurolisk: Poisonous. Deathrattle: Deal 1 damage to all enemies.
        Case("TRLA_167", (g, p1) =>
        {
            var saurolisk = Summon(p1, "TRLA_167");
            var enemyYeti = Summon(p1.Opponent, "CS2_182"); // 4/5
            Core2026Proof.Check(saurolisk.Poisonous, "TRLA_167 has Poisonous");
            int heroDmgBefore = p1.Opponent.Hero.Damage;
            Kill(g, saurolisk);
            Core2026Proof.Check(p1.Opponent.Hero.Damage == heroDmgBefore + 1,
                "TRLA_167 Deathrattle deals 1 damage to enemy hero");
            Core2026Proof.Check(enemyYeti.IsDead && p1.Opponent.BoardZone.Count == 0,
                "TRLA_167 Poisonous Deathrattle kills 4/5 enemy minion");
        }, seed: 167);

        // TRLA_168 Streetsmuggler: After a friendly Secret is revealed, put a random Hunter Secret into the battlefield.
        Case("TRLA_168", (g, p1) =>
        {
            Summon(p1, "TRLA_168");
            Play(g, p1, "EX1_609"); // Snipe
            Core2026Proof.Check(p1.SecretZone.Count == 1, "TRLA_168 Snipe in SecretZone");
            int originalSecretEntityId = p1.SecretZone[0].Id;

            End(g);
            Play(g, p1.Opponent, "CS2_182"); // Triggers Snipe
            Core2026Proof.Check(p1.SecretZone.Count == 1 &&
                p1.SecretZone[0].Id != originalSecretEntityId &&
                p1.SecretZone[0].Card.IsSecret &&
                p1.SecretZone[0].Card.Class == CardClass.HUNTER,
                "TRLA_168 puts a new random Hunter Secret into play after friendly Secret reveals");
        }, seed: 168);

        // TRLA_169 Slamma Jamma: Battlecry: Double the Attack of all your other minions.
        Case("TRLA_169", (g, p1) =>
        {
            var yeti = Summon(p1, "CS2_182"); // 4/5
            var raptor = Summon(p1, "CS2_172"); // 3/2
            var slamma = (Minion)Play(g, p1, "TRLA_169"); // 5/5
            Core2026Proof.Check(yeti.AttackDamage == 8 && raptor.AttackDamage == 6 && slamma.AttackDamage == 5,
                "TRLA_169 Battlecry doubles Attack of all other friendly minions without doubling itself");
        }, seed: 169);
    }

    // ========================================================================= Warrior (6)

    private static void WarriorTeammates()
    {
        // TRLA_172 Rallying Quilboar: Adjacent minions have Taunt. Start of Game: Draw this.
        Case("TRLA_172", (g, p1) =>
        {
            var left = Summon(p1, "CS2_182");
            var quilboar = Summon(p1, "TRLA_172");
            var right = Summon(p1, "CS2_182");
            var farRight = Summon(p1, "CS2_182");
            Core2026Proof.Check(left.HasTaunt && right.HasTaunt && !farRight.HasTaunt && !quilboar.HasTaunt,
                "TRLA_172 gives Taunt strictly to adjacent minions");
        }, seed: 172);

        // TRLA_173 Redcrest Rocker: Rush. Overkill: Discover a Dragon. If you control a Dragon, keep all 3.
        Case("TRLA_173", (g, p1) =>
        {
            // Without controlling a Dragon -> Discover 1 of 3
            ClearHand(p1);
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            var rocker = (Minion)Play(g, p1, "TRLA_173"); // 3/4 Rush
            Core2026Proof.Check(rocker.IsRush, "TRLA_173 has Rush");
            AttackRush(g, rocker, enemyWisp);
            Core2026Proof.Check(p1.Choice != null && p1.Choice.Choices.Count == 3,
                "TRLA_173 without Dragon offers 3 Discover Dragon choices");
            Core2026Proof.Check(g.Process(ChooseTask.Pick(p1, p1.Choice.Choices[0])), "TRLA_173 Discover pick accepted");
            Core2026Proof.Check(p1.HandZone.Count == 1 && p1.HandZone[0].Card.IsRace(Race.DRAGON),
                "TRLA_173 without Dragon adds 1 chosen Dragon to hand");

            // Controlling a Dragon -> keep all 3 Dragons
            var g2 = CreateGame(1730);
            ClearHand(g2.Player1);
            Summon(g2.Player1, "NEW1_023"); // Faerie Dragon
            var wisp2 = Summon(g2.Player2, "CS2_231");
            var rocker2 = (Minion)Play(g2, g2.Player1, "TRLA_173");
            AttackRush(g2, rocker2, wisp2);
            Core2026Proof.Check(g2.Player1.Choice == null && g2.Player1.HandZone.Count == 3 &&
                g2.Player1.HandZone.All(c => c.Card.IsRace(Race.DRAGON)),
                "TRLA_173 while controlling a Dragon keeps all 3 Discovered Dragons");
            VerifyParity(g2, "TRLA_173_dragon");
        }, seed: 173);

        // TRLA_174 Ironhorn Drummer: Your minions can't be reduced below 1 Health on your turn.
        Case("TRLA_174", (g, p1) =>
        {
            Summon(p1, "TRLA_174");
            var yeti = Summon(p1, "CS2_182"); // 4/5

            // Own turn: lethal 6-damage Fireball leaves friendly minion at 1 HP
            Play(g, p1, "CS2_029", yeti);
            Core2026Proof.Check(!yeti.IsDead && yeti.Zone == p1.BoardZone && yeti.Health == 1,
                "TRLA_174 prevents friendly minion from dropping below 1 HP on own turn");

            // Second lethal Fireball on own turn still leaves it at 1 HP
            Play(g, p1, "CS2_029", yeti);
            Core2026Proof.Check(!yeti.IsDead && yeti.Zone == p1.BoardZone && yeti.Health == 1,
                "TRLA_174 continues protecting 1-HP friendly minion on own turn");

            // Opponent's turn: lethal damage kills it normally
            End(g);
            Play(g, p1.Opponent, "CS2_024", yeti); // 3-damage Frostbolt
            Core2026Proof.Check(yeti.IsDead && !p1.BoardZone.Contains(yeti),
                "TRLA_174 allows lethal damage to friendly minion on opponent's turn");
        }, seed: 174);

        // TRLA_175 Seasoned Pitbrawler: Whenever you gain Armor, gain twice as much.
        Case("TRLA_175", (g, p1) =>
        {
            Summon(p1, "TRLA_175");
            Core2026Proof.Check(p1.Hero.Armor == 0, "TRLA_175 hero starts with 0 Armor");
            Play(g, p1, "EX1_606"); // Shield Block (+5 Armor)
            Core2026Proof.Check(p1.Hero.Armor == 10, "TRLA_175 doubles Shield Block Armor gain: 5 -> 10");

            // Stacking a second copy multiplies again (5 -> 20)
            Summon(p1, "TRLA_175");
            Play(g, p1, "EX1_606");
            Core2026Proof.Check(p1.Hero.Armor == 30, "Two TRLA_175 copies quadruple Shield Block Armor gain: +20 -> 30");
        }, seed: 175);

        // TRLA_176 Herald of Flame: Whenever you play a Dragon, give it Rush and draw a Dragon.
        Case("TRLA_176", (g, p1) =>
        {
            ClearHand(p1);
            SetDeck(p1, "CS2_182", "EX1_561"); // Yeti + Alexstrasza (Dragon)
            Summon(p1, "TRLA_176");
            var dragon = (Minion)Play(g, p1, "NEW1_023"); // Faerie Dragon
            Core2026Proof.Check(dragon.IsRush, "TRLA_176 gives played Dragon Rush");
            Core2026Proof.Check(p1.HandZone.Count == 1 && p1.HandZone[0].Card.Id == "EX1_561",
                "TRLA_176 draws a Dragon from deck when a Dragon is played");
        }, seed: 176);

        // TRLA_177 Unbound Punisher: Battlecry: Destroy all enemy minions. Gain 2 Armor for each minion destroyed.
        Case("TRLA_177", (g, p1) =>
        {
            Summon(p1.Opponent, "CS2_182");
            Summon(p1.Opponent, "CS2_182");
            Summon(p1.Opponent, "CS2_182");
            Core2026Proof.Check(p1.Hero.Armor == 0, "TRLA_177 starts at 0 Armor");
            Play(g, p1, "TRLA_177");
            Core2026Proof.Check(p1.Opponent.BoardZone.Count == 0 && p1.Hero.Armor == 6,
                "TRLA_177 destroys all 3 enemy minions and grants 6 Armor");
        }, seed: 177);
    }

    // ========================================================================= Warlock (6)

    private static void WarlockTeammates()
    {
        // TRLA_180 Leering Bat: Your hero is Immune on your turn. Start of Game: Draw this.
        Case("TRLA_180", (g, p1) =>
        {
            Summon(p1, "TRLA_180");
            Core2026Proof.Check(p1.Hero.IsImmune, "TRLA_180 makes friendly hero Immune on own turn");
            Play(g, p1, "CS2_062"); // Hellfire (3 damage to all characters)
            Core2026Proof.Check(p1.Hero.Damage == 0 && p1.Opponent.Hero.Damage == 3,
                "TRLA_180 blocks self-damage from Hellfire on own turn");

            End(g);
            Core2026Proof.Check(!p1.Hero.IsImmune, "TRLA_180 Immunity ends on opponent's turn");
            Play(g, p1.Opponent, "CS2_062"); // Opponent Hellfire
            Core2026Proof.Check(p1.Hero.Damage == 3, "TRLA_180 allows damage to hero on opponent's turn");
        }, seed: 180);

        // TRLA_181 Ravenous Familiar: Rush. Overkill: Discard your lowest Cost card and draw a card.
        Case("TRLA_181", (g, p1) =>
        {
            ClearHand(p1);
            SetDeck(p1, "CS2_182");
            Add(p1, "CS2_231"); // 0-cost Wisp (lowest cost)
            Add(p1, "CS2_029"); // 4-cost Fireball
            var enemyWisp = Summon(p1.Opponent, "CS2_231");
            var familiar = (Minion)Play(g, p1, "TRLA_181"); // 3/4 Rush
            Core2026Proof.Check(familiar.IsRush, "TRLA_181 has Rush");
            AttackRush(g, familiar, enemyWisp);
            Core2026Proof.Check(!p1.HandZone.Any(c => c.Card.Id == "CS2_231"),
                "TRLA_181 Overkill discards lowest-Cost card (0-cost Wisp)");
            Core2026Proof.Check(p1.HandZone.Any(c => c.Card.Id == "CS2_029") &&
                p1.HandZone.Any(c => c.Card.Id == "CS2_182"),
                "TRLA_181 retains higher-Cost card and draws a replacement");
        }, seed: 181);

        // TRLA_182 Vile Necrodoctor: Lifesteal. Battlecry: Deal 3 damage to all enemy minions.
        Case("TRLA_182", (g, p1) =>
        {
            p1.Hero.Damage = 10;
            var enemy1 = Summon(p1.Opponent, "CS2_182"); // 4/5
            var enemy2 = Summon(p1.Opponent, "CS2_182"); // 4/5
            var doc = (Minion)Play(g, p1, "TRLA_182");
            Core2026Proof.Check(doc.HasLifeSteal, "TRLA_182 has Lifesteal");
            Core2026Proof.Check(enemy1.Damage == 3 && enemy2.Damage == 3,
                "TRLA_182 Battlecry deals 3 damage to all enemy minions");
            Core2026Proof.Check(p1.Hero.Damage == 4, "TRLA_182 Lifesteal heals friendly hero for 6 total damage dealt");
        }, seed: 182);

        // TRLA_183 Warp Stalker: Stealth. You can use your Hero Power any number of times.
        Case("TRLA_183", (g, p1) =>
        {
            var stalker = Summon(p1, "TRLA_183");
            Core2026Proof.Check(stalker.HasStealth, "TRLA_183 has Stealth");
            p1.BaseMana = 10;
            p1.UsedMana = 0;

            int dmgBefore = p1.Opponent.Hero.Damage;
            for (int use = 1; use <= 4; use++)
            {
                Core2026Proof.Check(g.Process(HeroPowerTask.Any(p1, p1.Opponent.Hero)),
                    $"TRLA_183 Hero Power activation #{use} in one turn accepted");
            }
            Core2026Proof.Check(p1.Opponent.Hero.Damage == dmgBefore + 4 && !p1.Hero.HeroPower.IsExhausted,
                "TRLA_183 allows 4 Hero Power activations in one turn and remains refreshed");
        }, seed: 183, player1Class: CardClass.MAGE);

        // TRLA_184 Dark Diviner: Battlecry: Fill your hand with random spells.
        Case("TRLA_184", (g, p1) =>
        {
            ClearHand(p1);
            Add(p1, "CS2_182");
            Play(g, p1, "TRLA_184");
            Core2026Proof.Check(p1.HandZone.Count == 10 && p1.HandZone.Count(c => c.Card.Type == CardType.SPELL) == 9,
                "TRLA_184 Battlecry fills remaining hand slots with random spells");
        }, seed: 184);

        // TRLA_185 Blood Portal: Whenever your hero takes damage, add a random Warlock spell to your hand.
        Case("TRLA_185", (g, p1) =>
        {
            ClearHand(p1);
            Summon(p1, "TRLA_185");
            Play(g, p1, "CS2_062"); // Hellfire damages own hero
            Core2026Proof.Check(p1.HandZone.Count == 1 &&
                p1.HandZone[0].Card.Type == CardType.SPELL &&
                p1.HandZone[0].Card.Class == CardClass.WARLOCK,
                "TRLA_185 adds a random Warlock spell when friendly hero takes damage");
        }, seed: 185);
    }

    // ========================================================================= Rogue (6)

    private static void RogueTeammates()
    {
        // TRLA_188 Pesky Rascal: Immune. Start of Game: Draw this.
        Case("TRLA_188", (g, p1) =>
        {
            var rascal = Summon(p1, "TRLA_188"); // 1/1 Immune
            Core2026Proof.Check(rascal.IsImmune, "TRLA_188 is permanently Immune");
            Play(g, p1, "CS2_062"); // Hellfire (3 dmg)
            Core2026Proof.Check(!rascal.IsDead && rascal.Damage == 0 && rascal.Health == 1,
                "TRLA_188 takes 0 damage from AoE on own turn");
            End(g);
            Core2026Proof.Check(rascal.IsImmune, "TRLA_188 remains Immune on opponent's turn");
            Play(g, p1.Opponent, "CS2_062");
            Core2026Proof.Check(!rascal.IsDead && rascal.Damage == 0 && rascal.Health == 1,
                "TRLA_188 takes 0 damage from AoE on opponent's turn");
        }, seed: 188);

        // TRLA_189 Parrot Mascot: Combo: Add a copy of each card you've played this turn to your hand.
        Case("TRLA_189", (g, p1) =>
        {
            // Without Combo (first card played this turn) -> adds nothing
            ClearHand(p1);
            Play(g, p1, "TRLA_189");
            Core2026Proof.Check(p1.HandZone.Count == 0, "TRLA_189 without Combo adds no cards");

            // Fresh turn with Combo -> adds copies of prior cards played this turn, excluding itself
            End(g);
            End(g);
            ClearHand(p1);
            Play(g, p1, "CS2_231"); // Wisp
            Play(g, p1, "CS2_024", p1.Opponent.Hero); // Frostbolt
            Play(g, p1, "TRLA_189"); // Combo active
            Core2026Proof.Check(p1.HandZone.Count == 2 &&
                p1.HandZone.Count(c => c.Card.Id == "CS2_231") == 1 &&
                p1.HandZone.Count(c => c.Card.Id == "CS2_024") == 1 &&
                !p1.HandZone.Any(c => c.Card.Id == "TRLA_189"),
                "TRLA_189 Combo adds copies of prior cards played this turn (excluding itself)");
        }, seed: 189);

        // TRLA_190 Salty Looter: Battlecry and Deathrattle: Steal a card from your opponent's hand.
        Case("TRLA_190", (g, p1) =>
        {
            ClearHand(p1);
            ClearHand(p1.Opponent);
            Add(p1.Opponent, "CS2_029");
            Add(p1.Opponent, "CS2_182");

            var looter = (Minion)Play(g, p1, "TRLA_190");
            Core2026Proof.Check(p1.HandZone.Count == 1 && p1.Opponent.HandZone.Count == 1,
                "TRLA_190 Battlecry steals 1 card from opponent's hand");

            Kill(g, looter);
            Core2026Proof.Check(p1.HandZone.Count == 2 && p1.Opponent.HandZone.Count == 0 &&
                p1.HandZone.Any(c => c.Card.Id == "CS2_029") &&
                p1.HandZone.Any(c => c.Card.Id == "CS2_182"),
                "TRLA_190 Deathrattle steals second card from opponent's hand");
        }, seed: 190);

        // TRLA_191 Sharktoothed Harpooner: Battlecry: If you're holding any cards that didn't start in your deck, reduce their Cost by (4).
        Case("TRLA_191", (g, p1) =>
        {
            ClearHand(p1);
            var startedCard = Generic.Draw(p1); // Chillwind Yeti (4) from starting deck
            var generatedCard = Add(p1, "CS2_186"); // War Golem (7) generated outside starting deck
            Core2026Proof.Check(startedCard.Cost == 4 && generatedCard.Cost == 7,
                "TRLA_191 baseline costs: starting Yeti 4, generated War Golem 7");

            Play(g, p1, "TRLA_191");
            Core2026Proof.Check(startedCard.Cost == 4, "TRLA_191 does NOT discount starting-deck card");
            Core2026Proof.Check(generatedCard.Cost == 3, "TRLA_191 discounts non-starting card in hand by (4): 7 -> 3");
        }, seed: 191);

        // TRLA_192 Lobstrok Tastetester: After you cast a spell, draw a spell from your deck. It costs (2) less.
        Case("TRLA_192", (g, p1) =>
        {
            ClearHand(p1);
            SetDeck(p1, "CS2_182", "CS2_029"); // Yeti + Fireball (4)
            Summon(p1, "TRLA_192");
            Play(g, p1, "CS2_024", p1.Opponent.Hero); // Cast Frostbolt
            Core2026Proof.Check(p1.HandZone.Count == 1 && p1.HandZone[0].Card.Id == "CS2_029" && p1.HandZone[0].Cost == 2,
                "TRLA_192 draws a spell after casting a spell and discounts it by (2): 4 -> 2");
        }, seed: 192);

        // TRLA_193 Raging Contender: Rush. Deathrattle: Fill your board with random Pirates.
        Case("TRLA_193", (g, p1) =>
        {
            var contender = Summon(p1, "TRLA_193");
            Core2026Proof.Check(contender.IsRush, "TRLA_193 has Rush");
            Kill(g, contender);
            Core2026Proof.Check(p1.BoardZone.Count == 7 && p1.BoardZone.All(m => m.IsRace(Race.PIRATE)),
                "TRLA_193 Deathrattle fills board (7 slots) with random Pirates");
        }, seed: 193);
    }
}
