using HsSim;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class RumbleRunShrinesProof
{
    private static readonly string[] AllShrineIds =
    {
        "TRLA_104", "TRLA_105", "TRLA_106", "TRLA_108", "TRLA_109", "TRLA_110",
        "TRLA_112", "TRLA_113", "TRLA_114", "TRLA_115", "TRLA_116", "TRLA_128",
        "TRLA_129", "TRLA_137", "TRLA_138", "TRLA_146", "TRLA_147", "TRLA_154",
        "TRLA_155", "TRLA_162", "TRLA_163", "TRLA_170", "TRLA_171", "TRLA_178",
        "TRLA_179", "TRLA_186", "TRLA_187"
    };

    private static readonly HashSet<string> Covered = new(StringComparer.Ordinal);

    private static Game CreateGame(int seed = 1, CardClass p1Class = CardClass.ROGUE, CardClass p2Class = CardClass.MAGE)
    {
        if (p1Class == CardClass.ROGUE && p2Class == CardClass.MAGE)
        {
            var g = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
            g.Player1.BaseMana = 10; g.Player1.UsedMana = 0;
            g.Player2.BaseMana = 10; g.Player2.UsedMana = 0;
            return g;
        }

        var deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList();
        var game = new Game(new GameConfig
        {
            RandomSeed = seed,
            StartPlayer = 1,
            Shuffle = false,
            SkipMulligan = true,
            Player1HeroClass = p1Class,
            Player2HeroClass = p2Class,
            History = true,
            Logging = false,
            Player1Deck = deck.ToList(),
            Player2Deck = deck.ToList(),
            FormatType = FormatType.FT_WILD,
            PoolFormat = GenerationFormat.Wild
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

    private static IPlayable PlayRaw(Game game, Controller player, IPlayable source, ICharacter target = null)
    {
        var task = player.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.PLAY_CARD
            && t.Source?.Id == source.Id
            && t.Target?.Id == target?.Id);
        Core2026Proof.Check(task != null, "legal play missing: " + source.Card.Id);
        Core2026Proof.Check(game.Process(task), "legal play rejected: " + source.Card.Id);
        return source;
    }

    private static void VerifyCloneAndSnapshot(Game game, string label)
    {
        var expected = Canonical.State(game);
        var clone = game.CloneExact(history: true);
        Core2026Proof.Check(expected == Canonical.State(clone), label + " CloneExact parity");
        var snap = game.SaveSnapshot();
        var restored = Game.LoadSnapshotWithPools(snap, game.OfflinePools);
        Core2026Proof.Check(expected == Canonical.State(restored), label + " SaveSnapshot/LoadSnapshotWithPools parity");
    }

    private static void VerifyContinuationParity(Game game, string label, Action<Game> action)
    {
        var snap = game.SaveSnapshot();
        var clone = game.CloneExact(history: true);
        var restored = Game.LoadSnapshotWithPools(snap, game.OfflinePools);
        Core2026Proof.Check(snap.SequenceEqual(restored.SaveSnapshot()), label + " pre-action snapshot round-trip");

        foreach (var g in new[] { game, clone, restored })
            action(g);

        var expected = Canonical.State(game);
        Core2026Proof.Check(expected == Canonical.State(clone), label + " post-action clone continuation parity");
        Core2026Proof.Check(expected == Canonical.State(restored), label + " post-action snapshot continuation parity");
    }

    private static void Cover(string id, Action test)
    {
        Core2026Proof.Check(Covered.Add(id), "duplicate shrine proof: " + id);
        test();
    }

    internal static void Run()
    {
        Covered.Clear();

        // Warrior
        Cover("TRLA_104", AkalisChampion_104);
        Cover("TRLA_170", AkalisWarDrum_170);
        Cover("TRLA_171", AkalisHorn_171);

        // Paladin
        Cover("TRLA_105", ShirvallahsProtection_105);
        Cover("TRLA_137", ShirvallahsVengeance_137);
        Cover("TRLA_138", ShirvallahsGrace_138);

        // Rogue
        Cover("TRLA_106", BottledTerror_106);
        Cover("TRLA_186", TreasureFromBelow_186);
        Cover("TRLA_187", PiratesMark_187);

        // Mage
        Cover("TRLA_108", JanalaisMantle_108);
        Cover("TRLA_128", JanalaisFlame_128);
        Cover("TRLA_129", JanalaisProgeny_129);

        // Shaman
        Cover("TRLA_109", KragwasLure_109);
        Cover("TRLA_154", TributeFromTheTides_154);
        Cover("TRLA_155", KragwasGrace_155);

        // Hunter
        Cover("TRLA_110", HalazzisTrap_110);
        Cover("TRLA_162", HalazzisHunt_162);
        Cover("TRLA_163", HalazzisGuise_163);

        // Druid
        Cover("TRLA_112", GonksArmament_112);
        Cover("TRLA_115", GonksMark_115);
        Cover("TRLA_116", BondsOfBalance_116);

        // Warlock
        Cover("TRLA_113", BloodPact_113);
        Cover("TRLA_178", DarkReliquary_178);
        Cover("TRLA_179", HireeksHunger_179);

        // Priest
        Cover("TRLA_114", BwonsamdisSanctum_114);
        Cover("TRLA_146", BwonsamdisTome_146);
        Cover("TRLA_147", BwonsamdisCovenant_147);

        var expected = AllShrineIds.ToHashSet(StringComparer.Ordinal);
        Core2026Proof.Check(Covered.Count == 27 && Covered.SetEquals(expected),
            "RumbleRunShrinesProof coverage mismatch: missing="
            + string.Join(",", expected.Except(Covered))
            + " extra=" + string.Join(",", Covered.Except(expected)));

        ShrineTriggerEffectIndexProof();

        Console.WriteLine("RumbleRunShrinesProof: PASS (27/27 Shrines)");
    }

    // [TRLA_104] Akali's Champion (0/8) — This minion's Attack is always equal to your Armor.
    private static void AkalisChampion_104()
    {
        var g = CreateGame(104);
        var p1 = g.Player1;
        var shrine = Summon(p1, "TRLA_104");
        Core2026Proof.Check(shrine.AttackDamage == 0, "TRLA_104 starts at 0 Attack with 0 Armor");

        Play(g, p1, "EX1_606"); // Shield Block (+5 Armor)
        Core2026Proof.Check(p1.Hero.Armor == 5 && shrine.AttackDamage == 5, "TRLA_104 Attack tracks gained Armor (5)");

        Play(g, p1, "CS2_024", p1.Hero); // Frostbolt deals 3 damage -> Armor drops 5 -> 2
        Core2026Proof.Check(p1.Hero.Armor == 2 && shrine.AttackDamage == 2, "TRLA_104 Attack drops when Armor is damaged (2)");

        VerifyCloneAndSnapshot(g, "TRLA_104");
    }

    // [TRLA_105] Shirvallah's Protection (0/4) — After a friendly minion survives damage, give it Divine Shield.
    private static void ShirvallahsProtection_105()
    {
        var g = CreateGame(105);
        var p1 = g.Player1;
        var shrine = Summon(p1, "TRLA_105");
        var yeti = Summon(p1, "CS2_182"); // 4/5
        var boar = Summon(p1, "CS2_171"); // 1/1

        Core2026Proof.Check(!yeti.HasDivineShield && !shrine.HasDivineShield, "TRLA_105 minions start without Divine Shield");

        Play(g, p1, "CS2_008", yeti); // Moonfire (1 dmg) -> Yeti survives at 4/4
        Core2026Proof.Check(yeti.Health == 4 && yeti.HasDivineShield, "TRLA_105 grants Divine Shield to friendly minion surviving damage");

        Play(g, p1, "CS2_008", shrine); // Moonfire (1 dmg) -> Shrine survives at 0/3
        Core2026Proof.Check(shrine.Health == 3 && shrine.HasDivineShield, "TRLA_105 grants Divine Shield to Shrine itself when surviving damage");

        Play(g, p1, "CS2_008", boar); // Moonfire kills 1/1 Boar
        Core2026Proof.Check(!p1.BoardZone.Any(m => m.Id == boar.Id), "TRLA_105 does not save a fatally damaged minion");
    }

    // [TRLA_106] Bottled Terror (0/2) — Your other minions have Stealth. Deathrattle: Give your minions +2 Attack.
    private static void BottledTerror_106()
    {
        var g = CreateGame(106);
        var p1 = g.Player1;
        var shrine = Summon(p1, "TRLA_106");
        var yeti = Summon(p1, "CS2_182"); // 4/5

        Core2026Proof.Check(yeti.HasStealth && !shrine.HasStealth, "TRLA_106 gives other friendly minions Stealth, not itself");

        Play(g, p1, "CS2_024", shrine); // Frostbolt kills 0/2 Shrine
        Core2026Proof.Check(p1.BoardZone.Any(m => m.Card.Id == "TRLA_106t"), "TRLA_106 goes dormant on death");
        Core2026Proof.Check(!yeti.HasStealth, "TRLA_106 Stealth aura ends when Shrine dies");
        Core2026Proof.Check(yeti.AttackDamage == 6, "TRLA_106 Deathrattle gives friendly minions +2 Attack");
    }

    // [TRLA_108] Jan'alai's Mantle (0/5) — Has Spell Damage +1 for each spell in your hand.
    private static void JanalaisMantle_108()
    {
        var g = CreateGame(108);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var shrine = Summon(p1, "TRLA_108");
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(shrine.SpellPower == 0 && p1.CurrentSpellPower == 0, "TRLA_108 gives +0 Spell Damage with empty hand");

        Add(p1, "CS2_182"); // Minion in hand does not count
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(shrine.SpellPower == 0 && p1.CurrentSpellPower == 0, "TRLA_108 ignores non-spell cards in hand");

        Add(p1, "CS2_029"); // Fireball
        Add(p1, "CS2_024"); // Frostbolt
        var moonfire = Add(p1, "CS2_008"); // Moonfire (1 base dmg)
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(shrine.SpellPower == 3 && p1.CurrentSpellPower == 3, "TRLA_108 gives +3 Spell Damage with 3 spells in hand");

        // Casting Moonfire removes it from hand before damage resolves -> 2 spells left -> 1 + 2 = 3 damage
        int enemyHpBefore = p2.Hero.Health;
        PlayEntity(g, p1, moonfire, p2.Hero);
        Core2026Proof.Check(p2.Hero.Health == enemyHpBefore - 3, "TRLA_108 Moonfire deals 1 + 2 = 3 damage with 2 remaining spells in hand");
        Core2026Proof.Check(shrine.SpellPower == 2 && p1.CurrentSpellPower == 2, "TRLA_108 updates dynamically down to +2 Spell Damage");

        Add(p1, "CS2_008"); // Back up to 3 spells
        g.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(shrine.SpellPower == 3 && p1.CurrentSpellPower == 3, "TRLA_108 updates dynamically up to +3 Spell Damage");

        VerifyCloneAndSnapshot(g, "TRLA_108");
    }

    // [TRLA_109] Krag'wa's Lure (0/2) — After you Overload, give your minions that much Attack.
    private static void KragwasLure_109()
    {
        var g = CreateGame(109);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var shrine = Summon(p1, "TRLA_109");
        var yeti = Summon(p1, "CS2_182"); // 4/5

        Play(g, p1, "EX1_241", p2.Hero); // Lava Burst (Overload: 2)
        Core2026Proof.Check(yeti.AttackDamage == 6, "TRLA_109 gives friendly minion +2 Attack after Overload (2)");
        Core2026Proof.Check(shrine.AttackDamage == 2, "TRLA_109 gives Shrine itself +2 Attack after Overload (2)");
    }

    // [TRLA_110] Halazzi's Trap (0/8) — After you cast a spell, put a random Hunter Secret into the battlefield.
    private static void HalazzisTrap_110()
    {
        var g = CreateGame(110);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_110");
        Core2026Proof.Check(p1.SecretZone.Count == 0, "TRLA_110 starts with 0 Secrets");

        Play(g, p1, "CS2_008", p2.Hero); // Moonfire
        Core2026Proof.Check(p1.SecretZone.Count == 1
            && p1.SecretZone[0].Card.IsSecret
            && p1.SecretZone[0].Card.Class == CardClass.HUNTER,
            "TRLA_110 puts a Hunter Secret into play after casting a spell");

        Play(g, p1, "CS2_008", p2.Hero);
        Core2026Proof.Check(p1.SecretZone.Count == 2
            && p1.SecretZone[0].Card.Id != p1.SecretZone[1].Card.Id
            && p1.SecretZone[1].Card.Class == CardClass.HUNTER,
            "TRLA_110 puts a second distinct Hunter Secret into play");
    }

    // [TRLA_112] Gonk's Armament (0/5) — Whenever you gain Armor, refresh your Mana Crystals.
    private static void GonksArmament_112()
    {
        var g = CreateGame(112);
        var p1 = g.Player1;
        Summon(p1, "TRLA_112");

        // Spend 4 Mana first
        var yeti = Add(p1, "CS2_182");
        PlayRaw(g, p1, yeti);
        Core2026Proof.Check(p1.UsedMana == 4 && p1.RemainingMana == 6, "TRLA_112 spent 4 Mana before gaining Armor");

        // Cast Shield Block (3 Mana, +5 Armor) -> Armor gain refreshes all Mana Crystals
        var shieldBlock = Add(p1, "EX1_606");
        PlayRaw(g, p1, shieldBlock);
        Core2026Proof.Check(p1.Hero.Armor == 5, "TRLA_112 Shield Block granted 5 Armor");
        Core2026Proof.Check(p1.UsedMana == 0 && p1.RemainingMana == 10, "TRLA_112 refreshed all Mana Crystals on Armor gain");
    }

    // [TRLA_113] Blood Pact (0/10) — Your spells cost Health instead of Mana.
    private static void BloodPact_113()
    {
        var g = CreateGame(113);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_113");
        g.DeathProcessingAndAuraUpdate();

        // Spend all Mana so only Health-cost spells can be played
        p1.BaseMana = 10;
        p1.UsedMana = 10;
        var fireball = Add(p1, "CS2_029"); // 4-cost spell
        var yeti = Add(p1, "CS2_182");     // 4-cost minion
        g.DeathProcessingAndAuraUpdate();

        Core2026Proof.Check(!p1.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == yeti.Id),
            "TRLA_113 minions still require Mana and cannot be played at 0 Mana");

        PlayRaw(g, p1, fireball, p2.Hero);
        Core2026Proof.Check(p1.Hero.Health == 26, "TRLA_113 Fireball cost 4 Health (30 -> 26)");
        Core2026Proof.Check(p1.UsedMana == 10, "TRLA_113 Fireball spent 0 Mana");
        Core2026Proof.Check(p2.Hero.Health == 24, "TRLA_113 Fireball still resolved for 6 damage");
    }

    // [TRLA_114] Bwonsamdi's Sanctum (0/3) — Your Deathrattles trigger two additional times (3x total).
    private static void BwonsamdisSanctum_114()
    {
        var g = CreateGame(114);
        var p1 = g.Player1;
        Summon(p1, "TRLA_114");
        var leper = Summon(p1, "EX1_029"); // Deathrattle: Deal 2 damage to the enemy hero

        VerifyContinuationParity(g, "TRLA_114", game =>
        {
            var gnome = (Minion)game.IdEntityDic[leper.Id];
            Kill(game, gnome);
            Core2026Proof.Check(game.Player2.Hero.Health == 24, "TRLA_114 triggers Leper Gnome Deathrattle 3x (6 damage)");
        });
    }

    // [TRLA_115] Gonk's Mark (0/3) — After you summon a minion, give it +1/+1.
    private static void GonksMark_115()
    {
        var g = CreateGame(115);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var shrine = Summon(p1, "TRLA_115");
        Core2026Proof.Check(shrine.AttackDamage == 0 && shrine.Health == 3, "TRLA_115 does not buff itself");

        var yeti = Summon(p1, "CS2_182"); // 4/5 -> 5/6
        Core2026Proof.Check(yeti.AttackDamage == 5 && yeti.Health == 6, "TRLA_115 gives summoned friendly minion +1/+1");

        var enemyWisp = Summon(p2, "CS2_231"); // 1/1
        Core2026Proof.Check(enemyWisp.AttackDamage == 1 && enemyWisp.Health == 1, "TRLA_115 does not buff enemy minions");
    }

    // [TRLA_116] Bonds of Balance (0/7) — At the end of your turn, gain Attack equal to your hero's Attack.
    private static void BondsOfBalance_116()
    {
        var g = CreateGame(116);
        var p1 = g.Player1;
        var shrine = Summon(p1, "TRLA_116");
        Core2026Proof.Check(shrine.AttackDamage == 0, "TRLA_116 starts at 0 Attack");

        Play(g, p1, "CS2_105"); // Heroic Strike (+4 Hero Attack this turn)
        Core2026Proof.Check(p1.Hero.AttackDamage == 4, "Hero has 4 Attack before turn end");
        End(g);
        Core2026Proof.Check(shrine.AttackDamage == 4, "TRLA_116 gained +4 permanent Attack at end of turn");

        End(g); // Back to P1
        Play(g, p1, "CS2_005"); // Claw (+2 Hero Attack this turn)
        End(g);
        Core2026Proof.Check(shrine.AttackDamage == 6, "TRLA_116 Attack stacks cumulatively across turns (4 + 2 = 6)");
    }

    // [TRLA_128] Jan'alai's Flame (0/8) — Your Hero Power costs (0). Whenever it kills a minion, refresh it.
    private static void JanalaisFlame_128()
    {
        var g = CreateGame(128, p1Class: CardClass.MAGE, p2Class: CardClass.WARRIOR);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_128");
        g.DeathProcessingAndAuraUpdate();

        Core2026Proof.Check(p1.Hero.HeroPower.Card.Id == "CS2_034", "P1 has Mage Fireblast Hero Power");
        Core2026Proof.Check(p1.Hero.HeroPower.Cost == 0, "TRLA_128 reduces Hero Power cost to (0)");

        var wisp1 = Summon(p2, "CS2_231"); // 1/1
        var wisp2 = Summon(p2, "CS2_231"); // 1/1
        var yeti = Summon(p2, "CS2_182");  // 4/5

        p1.UsedMana = 0;
        Core2026Proof.Check(g.Process(HeroPowerTask.Any(p1, wisp1)), "TRLA_128 Fireblast #1 kills Wisp 1");
        Core2026Proof.Check(p1.UsedMana == 0, "TRLA_128 Fireblast #1 cost 0 Mana");
        Core2026Proof.Check(!p1.Hero.HeroPower.IsExhausted, "TRLA_128 refreshes Hero Power after killing Wisp 1");

        Core2026Proof.Check(g.Process(HeroPowerTask.Any(p1, wisp2)), "TRLA_128 Fireblast #2 kills Wisp 2");
        Core2026Proof.Check(p1.UsedMana == 0, "TRLA_128 Fireblast #2 cost 0 Mana");
        Core2026Proof.Check(!p1.Hero.HeroPower.IsExhausted, "TRLA_128 refreshes Hero Power after killing Wisp 2");

        Core2026Proof.Check(g.Process(HeroPowerTask.Any(p1, yeti)), "TRLA_128 Fireblast #3 damages Yeti without killing");
        Core2026Proof.Check(yeti.Health == 4, "TRLA_128 Fireblast dealt 1 damage to Yeti");
        Core2026Proof.Check(p1.Hero.HeroPower.IsExhausted, "TRLA_128 does NOT refresh Hero Power when target survives");

        VerifyCloneAndSnapshot(g, "TRLA_128");
    }

    // [TRLA_129] Jan'alai's Progeny (0/7) — Whenever you Freeze a character, put a Frostfire (TRLA_129s) into your hand.
    private static void JanalaisProgeny_129()
    {
        var g = CreateGame(129);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_129");
        var enemyYeti = Summon(p2, "CS2_182");

        Play(g, p1, "CS2_024", enemyYeti); // Frostbolt freezes enemy Yeti
        Core2026Proof.Check(p1.HandZone.Count == 1 && p1.HandZone[0].Card.Id == "TRLA_129s" && p1.HandZone[0].Cost == 0,
            "TRLA_129 adds 0-cost Frostfire (TRLA_129s) to hand when Freezing a minion");

        var frostfire = p1.HandZone[0];
        Summon(p1, "CS2_142"); // Kobold Geomancer (+1 Spell Damage)
        int enemyHpBefore = p2.Hero.Health;
        PlayEntity(g, p1, frostfire, p2.Hero);
        Core2026Proof.Check(p2.Hero.Health == enemyHpBefore - 2, "TRLA_129s Frostfire deals 1 + Spell Damage (2)");

        Play(g, p1, "CS2_031", p2.Hero); // Ice Lance freezes enemy Hero
        Core2026Proof.Check(p1.HandZone.Count == 1 && p1.HandZone[0].Card.Id == "TRLA_129s",
            "TRLA_129 also triggers when Freezing an enemy Hero");
    }

    // [TRLA_137] Shirvallah's Vengeance (0/5) — After your hero takes damage, deal 5 damage to the enemy hero.
    private static void ShirvallahsVengeance_137()
    {
        var g = CreateGame(137);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_137");

        Play(g, p1, "CS2_008", p1.Hero); // Moonfire deals 1 damage to own hero
        Core2026Proof.Check(p1.Hero.Health == 29 && p2.Hero.Health == 25,
            "TRLA_137 deals 5 damage to enemy hero after own hero takes damage");

        // Mirror Shirvallah's Vengeance: recursion depth guard prevents infinite loop / stack overflow
        var gMirror = CreateGame(1370);
        Summon(gMirror.Player1, "TRLA_137");
        Summon(gMirror.Player2, "TRLA_137");
        Play(gMirror, gMirror.Player1, "CS2_008", gMirror.Player1.Hero);
        Core2026Proof.Check(gMirror.Player1.Hero.Health <= 0 || gMirror.Player2.Hero.Health <= 0,
            "TRLA_137 mirror ping-pong terminates cleanly via lethal/recursion guard");
    }

    // [TRLA_138] Shirvallah's Grace (0/5) — After you cast a spell on a friendly minion, cast a copy of it on this one.
    private static void ShirvallahsGrace_138()
    {
        var g = CreateGame(138);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var shrine = Summon(p1, "TRLA_138"); // 0/5
        var yeti = Summon(p1, "CS2_182");    // 4/5
        var enemyYeti = Summon(p2, "CS2_182");

        Play(g, p1, "CS2_092", yeti); // Blessing of Kings (+4/+4) on friendly Yeti
        Core2026Proof.Check(yeti.AttackDamage == 8 && yeti.Health == 9, "Friendly Yeti received Blessing of Kings");
        Core2026Proof.Check(shrine.AttackDamage == 4 && shrine.Health == 9, "TRLA_138 received a copy of Blessing of Kings");

        // Casting directly on Shrine itself must not recurse or double-apply
        Play(g, p1, "CS2_087", shrine); // Blessing of Might (+3 Attack)
        Core2026Proof.Check(shrine.AttackDamage == 7 && shrine.Health == 9,
            "TRLA_138 does not copy spells cast directly on itself");

        // Casting on an enemy minion must not copy onto Shrine
        Play(g, p1, "CS2_008", enemyYeti); // Moonfire on enemy Yeti
        Core2026Proof.Check(shrine.Damage == 0, "TRLA_138 does not copy spells cast on enemy minions");
    }

    // [TRLA_146] Bwonsamdi's Tome (0/5) — After you cast a spell, add a random Priest spell to your hand.
    private static void BwonsamdisTome_146()
    {
        var g = CreateGame(146);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_146");
        Core2026Proof.Check(p1.HandZone.Count == 0, "TRLA_146 starts with empty hand");

        Play(g, p1, "CS2_008", p2.Hero); // Moonfire
        Core2026Proof.Check(p1.HandZone.Count == 1
            && p1.HandZone[0].Card.Type == CardType.SPELL
            && p1.HandZone[0].Card.Class == CardClass.PRIEST,
            "TRLA_146 adds a random Priest spell to hand after casting a spell");
    }

    // [TRLA_147] Bwonsamdi's Covenant (0/8) — Healing enemies damages them instead (healing friendlies still heals).
    private static void BwonsamdisCovenant_147()
    {
        var g = CreateGame(147);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_147");
        var friendlyYeti = Summon(p1, "CS2_182");
        var enemyYeti = Summon(p2, "CS2_182");
        friendlyYeti.Damage = 3; // 4/2
        p1.Hero.Damage = 5;      // 25 HP

        VerifyContinuationParity(g, "TRLA_147", game =>
        {
            var owner = game.Player1;
            var opp = game.Player2;
            var fYeti = (Minion)game.IdEntityDic[friendlyYeti.Id];
            var eYeti = (Minion)game.IdEntityDic[enemyYeti.Id];

            Play(game, owner, "AT_055", opp.Hero); // Flash Heal (5) on enemy Hero -> deals 5 damage
            Core2026Proof.Check(opp.Hero.Health == 25, "TRLA_147 converts healing on enemy hero into damage (30 -> 25)");

            Play(game, owner, "AT_055", eYeti); // Flash Heal (5) on 4/5 enemy Yeti -> kills it
            Core2026Proof.Check(!opp.BoardZone.Any(m => m.Id == eYeti.Id), "TRLA_147 converts healing on enemy minion into lethal damage");

            Play(game, owner, "AT_055", fYeti); // Flash Heal (5) on 4/2 friendly Yeti -> heals to 4/5
            Core2026Proof.Check(fYeti.Health == 5 && fYeti.Damage == 0, "TRLA_147 still heals friendly minions normally");

            Play(game, owner, "AT_055", owner.Hero); // Flash Heal (5) on 25 HP friendly Hero -> heals to 30
            Core2026Proof.Check(owner.Hero.Health == 30 && owner.Hero.Damage == 0, "TRLA_147 still heals friendly hero normally");
        });
    }

    // [TRLA_154] Tribute from the Tides (0/3) — Your Battlecries trigger two additional times (3x total).
    // Also verifies two Brann Bronzebeards still trigger 2x, not 3x!
    private static void TributeFromTheTides_154()
    {
        var g = CreateGame(154);
        var p1 = g.Player1;
        Summon(p1, "TRLA_154");

        VerifyContinuationParity(g, "TRLA_154", game =>
        {
            var owner = game.Player1;
            var opp = game.Player2;
            Play(game, owner, "CS2_189", opp.Hero); // Elven Archer (Battlecry: Deal 1 damage) -> 3x = 3 damage
            Core2026Proof.Check(opp.Hero.Health == 27, "TRLA_154 triggers targeted Battlecry 3x (3 damage)");

            int handBefore = owner.HandZone.Count;
            Play(game, owner, "EX1_015"); // Novice Engineer (Battlecry: Draw a card) -> 3x = 3 draws
            Core2026Proof.Check(owner.HandZone.Count == handBefore + 3, "TRLA_154 triggers non-targeted Battlecry 3x (3 draws)");
        });

        // Regression check: two Brann Bronzebeards (LOE_077) must still trigger Battlecries 2x, NOT 3x
        var gBrann = CreateGame(1540);
        Summon(gBrann.Player1, "LOE_077");
        Summon(gBrann.Player1, "LOE_077");
        Play(gBrann, gBrann.Player1, "CS2_189", gBrann.Player2.Hero);
        Core2026Proof.Check(gBrann.Player2.Hero.Health == 28, "Two Brann Bronzebeards trigger Elven Archer Battlecry 2x (not 3x)");

        int brannHandBefore = gBrann.Player1.HandZone.Count;
        Play(gBrann, gBrann.Player1, "EX1_015");
        Core2026Proof.Check(gBrann.Player1.HandZone.Count == brannHandBefore + 2,
            "Two Brann Bronzebeards trigger Novice Engineer Battlecry 2x (not 3x)");
    }

    // [TRLA_155] Krag'wa's Grace (0/10) — Your spells cost (2) less.
    private static void KragwasGrace_155()
    {
        var g = CreateGame(155);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_155");

        var fireball = Add(p1, "CS2_029");  // 4 -> 2
        var frostbolt = Add(p1, "CS2_024"); // 2 -> 0
        var yeti = Add(p1, "CS2_182");      // 4 (minion unchanged)
        g.DeathProcessingAndAuraUpdate();

        Core2026Proof.Check(fireball.Cost == 2 && frostbolt.Cost == 0 && yeti.Cost == 4,
            "TRLA_155 reduces spell costs by (2) without affecting minions");

        PlayEntity(g, p1, fireball, p2.Hero);
        Core2026Proof.Check(p1.UsedMana == 2, "TRLA_155 discounted Fireball paid 2 Mana");
    }

    // [TRLA_162] Halazzi's Hunt (0/5) — Your minions have "Overkill: Cards in your hand cost (1) less."
    private static void HalazzisHunt_162()
    {
        var g = CreateGame(162);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_162");
        var yeti = Summon(p1, "CS2_182"); // 4/5
        var boar = Summon(p1, "CS2_171"); // 1/1
        var wisp1 = Summon(p2, "CS2_231"); // 1/1
        var wisp2 = Summon(p2, "CS2_231"); // 1/1

        var handSpell = Add(p1, "CS2_029");  // 4 Mana
        var handMinion = Add(p1, "CS2_182"); // 4 Mana
        g.DeathProcessingAndAuraUpdate();

        // Exact lethal (1 dmg vs 1 HP) is NOT an Overkill
        Attack(g, boar, wisp1);
        Core2026Proof.Check(handSpell.Cost == 4 && handMinion.Cost == 4,
            "TRLA_162 exact lethal does not trigger Overkill discount");

        // Excess damage (4 dmg vs 1 HP) triggers aura-granted Overkill
        Attack(g, yeti, wisp2);
        Core2026Proof.Check(handSpell.Cost == 3 && handMinion.Cost == 3,
            "TRLA_162 aura-granted Overkill reduces cost of cards in hand by (1)");
    }

    // [TRLA_163] Halazzi's Guise (0/6) — Whenever you summon a Beast, it gains Rush, Taunt, or Poisonous.
    private static void HalazzisGuise_163()
    {
        var g = CreateGame(163);
        var p1 = g.Player1;
        Summon(p1, "TRLA_163");

        var raptor = Summon(p1, "CS2_172"); // Bloodfen Raptor (3/2 Beast, vanilla)
        Core2026Proof.Check(raptor.IsRush || raptor.HasTaunt || raptor.Poisonous,
            "TRLA_163 grants Rush, Taunt, or Poisonous to summoned Beast");

        var yeti = Summon(p1, "CS2_182"); // Non-Beast
        Core2026Proof.Check(!yeti.IsRush && !yeti.HasTaunt && !yeti.Poisonous,
            "TRLA_163 does not grant keywords to non-Beast minions");
    }

    // [TRLA_170] Akali's War Drum (0/8) — After you summon a Dragon, reduce the Costs of Dragons in your hand by (1).
    private static void AkalisWarDrum_170()
    {
        var g = CreateGame(170);
        var p1 = g.Player1;
        Summon(p1, "TRLA_170");

        var drake = Add(p1, "EX1_284"); // Azure Drake (5-cost Dragon)
        var yeti = Add(p1, "CS2_182");  // 4-cost non-Dragon
        Core2026Proof.Check(drake.Cost == 5 && yeti.Cost == 4, "Initial hand costs before Dragon summon");

        Summon(p1, "NEW1_023"); // Faerie Dragon
        Core2026Proof.Check(drake.Cost == 4 && yeti.Cost == 4,
            "TRLA_170 reduces cost of Dragons in hand by (1) and leaves non-Dragons unchanged");

        Summon(p1, "CS2_182"); // Non-Dragon summon
        Core2026Proof.Check(drake.Cost == 4, "TRLA_170 does not trigger on non-Dragon summons");
    }

    // [TRLA_171] Akali's Horn (0/5) — Your minions have "Overkill: This can attack again."
    private static void AkalisHorn_171()
    {
        var g = CreateGame(171);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_171");
        var yeti = Summon(p1, "CS2_182");   // 4/5
        var wisp1 = Summon(p2, "CS2_231");  // 1/1
        var wisp2 = Summon(p2, "CS2_231");  // 1/1

        // Attack 1: Overkill Wisp 1 -> readies Yeti automatically
        Attack(g, yeti, wisp1);
        Core2026Proof.Check(!yeti.IsExhausted, "TRLA_171 aura-granted Overkill readies minion to attack again");

        // Attack 2 (without resetting IsExhausted): Overkill Wisp 2 -> readies Yeti again
        var attack2 = p1.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
            && t.Source?.Id == yeti.Id
            && t.Target?.Id == wisp2.Id);
        Core2026Proof.Check(attack2 != null && g.Process(attack2), "TRLA_171 minion executes bonus attack on Wisp 2");
        Core2026Proof.Check(!yeti.IsExhausted, "TRLA_171 chains Overkill into another bonus attack");

        // Attack 3 (non-overkill attack on enemy Hero): Yeti now exhausts
        var attack3 = p1.Options().FirstOrDefault(t =>
            t.PlayerTaskType == PlayerTaskType.MINION_ATTACK
            && t.Source?.Id == yeti.Id
            && t.Target?.Id == p2.Hero.Id);
        Core2026Proof.Check(attack3 != null && g.Process(attack3), "TRLA_171 minion executes third attack into enemy Hero");
        Core2026Proof.Check(p2.Hero.Health == 26, "TRLA_171 third attack dealt 4 damage to enemy Hero");
        Core2026Proof.Check(yeti.IsExhausted, "TRLA_171 minion exhausts after non-Overkill attack");

        VerifyCloneAndSnapshot(g, "TRLA_171");
    }

    // [TRLA_178] Dark Reliquary (0/4) — Whenever you discard a card, summon a random Demon.
    private static void DarkReliquary_178()
    {
        var g = CreateGame(178);
        var p1 = g.Player1;
        var p2 = g.Player2;
        var shrine = Summon(p1, "TRLA_178");
        Add(p1, "CS2_182"); // Card to be discarded

        Play(g, p1, "EX1_308", p2.Hero); // Soulfire (Deal 4 damage, discard a random card)
        var summoned = p1.BoardZone.Where(m => m.Id != shrine.Id).ToList();
        Core2026Proof.Check(summoned.Count == 1 && summoned[0].IsRace(Race.DEMON),
            "TRLA_178 summons a random Demon when discarding a card");
    }

    // [TRLA_179] Hir'eek's Hunger (0/8) — Whenever your hero takes damage on your turn, the enemy hero takes it instead.
    private static void HireeksHunger_179()
    {
        var g = CreateGame(179);
        var p1 = g.Player1;
        Summon(p1, "TRLA_179");
        Play(g, p1, "EX1_606"); // Shield Block (+5 Armor)
        Core2026Proof.Check(p1.Hero.Armor == 5 && p1.Hero.Health == 30, "TRLA_179 setup: 5 Armor, 30 Health");

        VerifyContinuationParity(g, "TRLA_179", game =>
        {
            var owner = game.Player1;
            var opp = game.Player2;

            // Own turn spell damage to own hero -> redirects to enemy hero without breaking own Armor
            Play(game, owner, "CS2_029", owner.Hero); // Fireball (6 dmg)
            Core2026Proof.Check(owner.Hero.Armor == 5 && owner.Hero.Health == 30,
                "TRLA_179 redirects own-turn spell damage without breaking own Armor");
            Core2026Proof.Check(opp.Hero.Health == 24, "TRLA_179 enemy hero took the redirected 6 damage");

            // Own turn self-damage Battlecry -> also redirects without breaking own Armor
            Play(game, owner, "EX1_319"); // Flame Imp (Battlecry: Deal 3 damage to your hero)
            Core2026Proof.Check(owner.Hero.Armor == 5 && owner.Hero.Health == 30,
                "TRLA_179 redirects own-turn Flame Imp damage without breaking own Armor");
            Core2026Proof.Check(opp.Hero.Health == 21, "TRLA_179 enemy hero took the redirected 3 self-damage");

            // Enemy turn damage MUST still hit P1 hero and break P1's Armor
            End(game);
            Play(game, opp, "CS2_029", owner.Hero); // P2 Fireballs P1 (6 dmg -> 5 Armor + 1 Health)
            Core2026Proof.Check(owner.Hero.Armor == 0 && owner.Hero.Health == 29,
                "TRLA_179 does NOT redirect enemy-turn damage (breaks 5 Armor and deals 1 Health)");
            Core2026Proof.Check(opp.Hero.Health == 21, "TRLA_179 enemy hero takes no redirected damage on enemy turn");
        });
    }

    // [TRLA_186] Treasure from Below (0/2) — At the start of your turn, steal a card from your opponent's deck. It costs (2) less.
    private static void TreasureFromBelow_186()
    {
        var g = CreateGame(186);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_186");

        int p2DeckBefore = p2.DeckZone.Count;
        End(g); // P1 -> P2 (P2 draws 1 card from P2 deck)
        End(g); // P2 -> P1 (P1 draws 1 card from P1 deck + TRLA_186 steals 1 card from P2 deck at -2 cost)

        Core2026Proof.Check(p2.DeckZone.Count == p2DeckBefore - 2,
            "TRLA_186 removes a stolen card from opponent's deck at start of owner's turn");
        Core2026Proof.Check(p1.HandZone.Count(c => c.Card.Id == "CS2_182" && c.Cost == 2) == 1,
            "TRLA_186 places stolen card into owner's hand costing (2) less (4 -> 2)");
    }

    // [TRLA_187] Pirate's Mark (0/5) — After you cast a spell, cast it again (on the same target).
    private static void PiratesMark_187()
    {
        var g = CreateGame(187);
        var p1 = g.Player1;
        var p2 = g.Player2;
        Summon(p1, "TRLA_187");
        var ogre = Summon(p2, "CS2_200"); // Boulderfist Ogre 6/7

        VerifyContinuationParity(g, "TRLA_187", game =>
        {
            var owner = game.Player1;
            var opp = game.Player2;
            var targetOgre = (Minion)game.IdEntityDic[ogre.Id];

            Play(game, owner, "CS2_024", targetOgre); // Frostbolt (3 dmg) -> casts twice on same target (7 -> 4 -> 1)
            Core2026Proof.Check(targetOgre.Health == 1 && !targetOgre.IsDead,
                "TRLA_187 repeats Frostbolt exactly once on same minion target without infinite recursion");

            Play(game, owner, "CS2_029", opp.Hero); // Fireball (6 dmg) -> casts twice (30 -> 18)
            Core2026Proof.Check(opp.Hero.Health == 18,
                "TRLA_187 repeats Fireball exactly once on enemy Hero (12 total damage)");
        });
    }

    // Regression proof: gameplay triggers on Shrines whose slot 0 is the dormant-transition spell must emit
    // EffectIndex == 1 (never 0, which hides the active Shrine actor and disables its collider). Going dormant
    // uses slot 0 (slot 1 for TRLA_106 Bottled Terror) and dormant Shrine wake-up uses slot 1.
    private static void ShrineTriggerEffectIndexProof()
    {
        // 1. TRLA_163 (Halazzi's Guise) gameplay trigger -> EffectIndex == 1; respawn -> 0; wake-up -> 1.
        {
            var g = CreateGame(1631);
            var p1 = g.Player1;
            var shrine = Summon(p1, "TRLA_163");
            int historyBefore = g.PowerHistory.Full.Count;
            Summon(p1, "CS2_171"); // Stonetusk Boar (Beast)
            var gameplayBlocks = g.PowerHistory.Full.Skip(historyBefore)
                .OfType<PowerHistoryBlockStart>()
                .Where(b => b.BlockType == BlockType.TRIGGER && b.Source == shrine.Id)
                .ToList();
            Core2026Proof.Check(gameplayBlocks.Count > 0 && gameplayBlocks.All(b => b.EffectIndex == 1),
                "TRLA_163 gameplay trigger emits EffectIndex 1 (never 0)");

            int deathBefore = g.PowerHistory.Full.Count;
            Kill(g, shrine);
            var dormantBlocks = g.PowerHistory.Full.Skip(deathBefore)
                .OfType<PowerHistoryBlockStart>()
                .Where(b => b.BlockType == BlockType.TRIGGER && b.Source == shrine.Id)
                .ToList();
            Core2026Proof.Check(dormantBlocks.Any(b => b.EffectIndex == 0),
                "TRLA_163 death-to-dormant respawn emits EffectIndex 0");

            var dormant = p1.BoardZone.Slots.OfType<Minion>().FirstOrDefault(m => m.Card.Id == "TRLA_163t");
            Core2026Proof.Check(dormant != null, "TRLA_163 spawned dormant token TRLA_163t");
            int wakeBefore = g.PowerHistory.Full.Count;
            for (int i = 0; i < 6; i++) End(g); // 3 P1 turns -> revive
            var wakeBlocks = g.PowerHistory.Full.Skip(wakeBefore)
                .OfType<PowerHistoryBlockStart>()
                .Where(b => b.BlockType == BlockType.TRIGGER && b.Source == dormant.Id)
                .ToList();
            Core2026Proof.Check(wakeBlocks.Any(b => b.EffectIndex == 1),
                "TRLA_163t wake-up emits EffectIndex 1");
        }

        // 2. TRLA_138 (Shirvallah's Grace, 1-slot Shrine) gameplay trigger -> EffectIndex == 1 (never 0).
        {
            var g = CreateGame(1381);
            var p1 = g.Player1;
            var shrine = Summon(p1, "TRLA_138");
            var yeti = Summon(p1, "CS2_182");
            int before = g.PowerHistory.Full.Count;
            Play(g, p1, "CS2_087", yeti); // Blessing of Might
            var blocks = g.PowerHistory.Full.Skip(before)
                .OfType<PowerHistoryBlockStart>()
                .Where(b => b.BlockType == BlockType.TRIGGER && b.Source == shrine.Id)
                .ToList();
            Core2026Proof.Check(blocks.Count > 0 && blocks.All(b => b.EffectIndex == 1),
                "TRLA_138 gameplay trigger emits EffectIndex 1 (never 0)");
        }

        // 3. TRLA_186 (Treasure from Below, start-of-turn Shrine) gameplay trigger -> EffectIndex == 1.
        {
            var g = CreateGame(1861);
            var p1 = g.Player1;
            var shrine = Summon(p1, "TRLA_186");
            End(g);
            int before = g.PowerHistory.Full.Count;
            End(g);
            var blocks = g.PowerHistory.Full.Skip(before)
                .OfType<PowerHistoryBlockStart>()
                .Where(b => b.BlockType == BlockType.TRIGGER && b.Source == shrine.Id)
                .ToList();
            Core2026Proof.Check(blocks.Count > 0 && blocks.All(b => b.EffectIndex == 1),
                "TRLA_186 gameplay trigger emits EffectIndex 1 (never 0)");
        }

        // 4. TRLA_106 (Bottled Terror, reversed slots) death-to-dormant respawn -> EffectIndex == 1.
        {
            var g = CreateGame(1061);
            var p1 = g.Player1;
            var shrine = Summon(p1, "TRLA_106");
            int before = g.PowerHistory.Full.Count;
            Kill(g, shrine);
            var blocks = g.PowerHistory.Full.Skip(before)
                .OfType<PowerHistoryBlockStart>()
                .Where(b => b.BlockType == BlockType.TRIGGER && b.Source == shrine.Id && b.TriggerKeyword != (int)GameTag.DEATHRATTLE)
                .ToList();
            Core2026Proof.Check(blocks.Any(b => b.EffectIndex == 1),
                "TRLA_106 death-to-dormant respawn emits EffectIndex 1");
        }

        // 5. TRLA_187 (Pirate's Mark) spell repeat via RepeatRules -> BOTH trigger and repeat blocks emit EffectIndex == 1.
        {
            var g = CreateGame(1871);
            var p1 = g.Player1;
            var p2 = g.Player2;
            var shrine = Summon(p1, "TRLA_187");
            var ogre = Summon(p2, "CS2_200");
            int before = g.PowerHistory.Full.Count;
            Play(g, p1, "CS2_024", ogre); // Frostbolt -> repeated once by TRLA_187
            var blocks = g.PowerHistory.Full.Skip(before)
                .OfType<PowerHistoryBlockStart>()
                .Where(b => b.BlockType == BlockType.TRIGGER && b.Source == shrine.Id)
                .ToList();
            Core2026Proof.Check(blocks.Count >= 2 && blocks.All(b => b.EffectIndex == 1),
                "TRLA_187 trigger and RepeatRules repeat block both emit EffectIndex 1 (never 0)");
        }
    }
}
