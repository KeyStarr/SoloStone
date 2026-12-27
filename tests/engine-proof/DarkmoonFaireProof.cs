using SabberStoneCore.Actions;
using HsSim;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Model;
using static BlackTempleProof;

internal static class DarkmoonFaireProof
{
    private static void Check(bool ok, string message) => Core2026Proof.Check(ok, "Darkmoon: " + message);

    internal static void Run()
    {
        AllForms();
        DarkmoonInteractionProof.Run();
        var quotes = NewGame(CardClass.ROGUE);
        var strike = AddToHand(quotes.Player1, "DMF_518");
        quotes.DeathProcessingAndAuraUpdate();
        var masked = FairBotState.Create(quotes, quotes.Player1.PlayerId, 73, DeckStyle.Control);
        Check(strike.Cost > 0 && masked.FingerprintGame.Player1.HandZone[0].Cost == strike.Cost,
            "unknown deck origins preserve Malevolent Strike's visible price");
        CorruptTiming();
        FelsteelHandBuff();
        OldGods();
        WheelLimits();
        DeckAndCombat();
        SecretsAndRepeats();
        NeutralCards();
        EclipseAndOutcast();
        FaireSecrets();
        ClassCards();
        Races();
        Interactions();
        CorruptedPlays();
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = NewGame(CardClass.WARLOCK, seed);
            var p = g.Player1;
            var arborist = AddToHand(p, "DMF_061");
            var felsteel = AddToHand(p, "DMF_248");
            var spell = AddToHand(p, "DMF_117");
            var hidden = AddToHand(g.Player2, "DMF_117");
            Play(g, AddToHand(p, "CS2_182"));
            Check(arborist.Card.Id == "DMF_061t" && arborist.ChooseOnePlayables == null, "retire choices");
            Check(p.HandZone[1] is Weapon weapon && weapon.Id == felsteel.Id, "replace in hand");
            Check(spell.Card.Id == "DMF_117", "equal cost");
            Play(g, AddToHand(p, "CS2_187"));
            Check(spell.Card.Id == "DMF_117t" && hidden.Card.Id == "DMF_117", "one stage on own side");
            VerifyCloneAndSnapshot(g, "Corrupt", branch =>
            {
                var owner = branch.Player1;
                owner.UsedMana = 0;
                Play(branch, AddToHand(owner, "CS2_187"));
                Check(owner.HandZone[2].Card.Id == "DMF_117t2", "second stage");
                for (int i = 0; i < 3; i++) Summon(branch.Player2, "CS2_182");
                Play(branch, owner.HandZone[2]);
                Check(branch.Player2.BoardZone.Count == 0, "destroy three distinct enemies");
                owner.UsedMana = 0;
                Play(branch, owner.HandZone[1]);
                Check(owner.Hero.Weapon?.Card.Id == "DMF_248t", "equip weapon");
                Play(branch, owner.HandZone[0]);
                Check(owner.HandZone.Count == 1 && owner.BoardZone.Count == 5, "both branches");
            });
        }
    }

    private static void FelsteelHandBuff()
    {
        foreach (bool history in new[] { false, true })
        {
            var discounted = NewGame(CardClass.DEMONHUNTER, history: history);
            var hand = discounted.Player1;
            var original = AddToHand(hand, "DMF_248");
            var xanesh = AddToHand(hand, "YOP_007");
            xanesh[GameTag.COST] = 0;
            Play(discounted, xanesh);
            Check(original.Cost == 1, "Xanesh discounts the minion before Corrupt");
            Play(discounted, AddToHand(hand, "CS2_120"));
            Check(hand.HandZone.Single() is Weapon transformed && transformed.Cost == 1,
                "discounted Felsteel upgrades on a two-cost play and keeps its discount");

            var g = NewGame(CardClass.DEMONHUNTER, history: history);
            var p = g.Player1;
            var held = (Minion)AddToHand(p, "DMF_248");
            Play(g, AddToHand(p, "DMF_189"));
            Check(held.AttackDamage == 6 && held.Health == 5, "Felsteel hand buff before upgrade");
            Play(g, AddToHand(p, "CS2_182"));
            var weapon = (Weapon)p.HandZone.Single();
            Check(weapon.Id == held.Id && weapon.AttackDamage == 6 && weapon.Durability == 5,
                $"Felsteel carries attack and health to weapon, got {weapon.AttackDamage}/{weapon.Durability}");
            VerifyCloneAndSnapshot(g, "buffed Felsteel", branch =>
            {
                var owner = branch.Player1;
                owner.UsedMana = 0;
                Play(branch, owner.HandZone.Single());
                Check(owner.Hero.Weapon.AttackDamage == 6 && owner.Hero.Weapon.Durability == 5,
                    "buffed Felsteel equipped");
            });
        }
    }

    private static void CorruptTiming()
    {
        foreach (bool history in new[] { false, true })
        {
            var g = NewGame(CardClass.WARLOCK, deck: Deck("DMF_117"), history: history);
            var p = g.Player1;
            var held = AddToHand(p, "DMF_117");
            var other = AddToHand(p, "DMF_117");
            var discounted = AddToHand(p, "CS2_187");
            discounted[GameTag.COST] = 4;
            Check(discounted.Cost == held.Cost, "discounted source at threshold");
            Play(g, discounted);
            Check(held.Card.Id == "DMF_117" && other.Card.Id == "DMF_117", "uses paid cost, not printed cost");
            Play(g, AddToHand(p, "EX1_284"));
            Check(p.HandZone.Count == 3 && p.HandZone[2].Card.Id == "DMF_117",
                "Azure Drake cannot upgrade the card drawn by its own Battlecry");
            Check(held.Card.Id == "DMF_117t" && other.Card.Id == "DMF_117t", "upgrade both existing copies once");
            p.UsedMana = 0;
            var counter = (Spell)Entity.FromCard(p.Opponent, Cards.FromId("EX1_287"));
            p.Opponent.SecretZone.Add(counter);
            counter.Power.Trigger.Activate(counter);
            Play(g, AddToHand(p, "CS2_032"));
            Check(p.Opponent.SecretZone.Count == 0 && held.Card.Id == "DMF_117t2" &&
                other.Card.Id == "DMF_117t2" && p.HandZone[2].Card.Id == "DMF_117t",
                "a committed play still counts when the effect is countered");
        }

        foreach (var id in new[] { "DMF_118", "DMF_118t" })
        {
            var g = NewGame(CardClass.WARLOCK);
            var owner = id == "DMF_118" ? g.Player1 : g.Player2;
            var intact = owner.Opponent.DeckZone.Count;
            while (owner.DeckZone.Count > 2)
                owner.SetasideZone.Add(owner.DeckZone.Remove(owner.DeckZone.TopCard));
            int health = owner.Hero.Health;
            Play(g, AddToHand(g.Player1, id));
            Check(owner.DeckZone.Count == 0 && owner.Hero.Health == health && owner.Opponent.DeckZone.Count == intact,
                "Tickatus stops at an empty deck without fatigue " + id);
        }
    }

    private static void Races()
    {
        var druid = NewGame(CardClass.DRUID);
        var wolf = Summon(druid.Player2, "YOP_035");
        Play(druid, AddToHand(druid.Player1, "DMF_057"), wolf);
        Check(wolf.Damage == 1, "Moonfang cap");
        Play(druid, AddToHand(druid.Player1, "YOP_026"));
        Check(druid.Player1.BoardZone.Count(x => x.AttackDamage == 4 && x.Health == 3) == 2, "Arbor Up order");
        var priest = NewGame(CardClass.PRIEST);
        var steed = Summon(priest.Player1, "YOP_008");
        var target = Summon(priest.Player2, "CS2_182");
        HealingRules.Heal(steed, new[] { target }, 2);
        Check(target.Health == 7, "Lightsteed full-health opponent");
        var warrior = NewGame(CardClass.WARRIOR);
        Play(warrior, AddToHand(warrior.Player1, "YOP_013"));
        Play(warrior, AddToHand(warrior.Player1, "YOP_032"));
        Check(warrior.Player1.Hero.AttackDamage == 3 && warrior.Player2.Hero.Armor == 4, "Spiked Wheel armor");
        var single = NewGame(CardClass.DRUID);
        Play(single, AddToHand(single.Player1, "YOP_024"));
        PlayerDecisionProof.Answer(single, single.Player1.Choice.Choices[0]);
        Check(single.Player1.HandZone.Count == 1 && single.Player1.OverloadOwed == 0, "single Guidance pick");
        var shaman = NewGame(CardClass.SHAMAN);
        Play(shaman, AddToHand(shaman.Player1, "YOP_024"));
        PlayerDecisionProof.Answer(shaman, shaman.Player1.Choice.Choices.Single(id =>
            shaman.IdEntityDic[id].Card.Id == "YOP_024t"));
        Check(shaman.Player1.HandZone.Count == 2 && shaman.Player1.OverloadOwed == 1,
            $"Guidance both {shaman.Player1.HandZone.Count} cards, {shaman.Player1.OverloadOwed} owed");
        var yeti = Summon(shaman.Player2, "CS2_182");
        Play(shaman, AddToHand(shaman.Player1, "YOP_023"));
        Check(yeti.Damage == 2, "overloaded Landslide");
        var mage = NewGame(CardClass.MAGE);
        Play(mage, AddToHand(mage.Player1, "YOP_019"));
        Play(mage, mage.Player1.HandZone[0]);
        Check(mage.Player1.RemainingMana == 10, "Biscuit refresh");
        var rogue = NewGame(CardClass.ROGUE);
        AddToHand(rogue.Player1, "YOP_017");
        Play(rogue, AddToHand(rogue.Player1, "YOP_016"));
        Check(rogue.Player1.SecretZone.Count == 1 && rogue.Player1.HandZone.Count == 1, "Sparkjoy casts and draws");
    }

    private static void ClassCards()
    {
        var paladin = NewGame(CardClass.PALADIN);
        var p = paladin.Player1;
        Play(paladin, AddToHand(p, "DMF_240"));
        Summon(p, "DMF_237");
        Play(paladin, AddToHand(p, "DMF_244"));
        Check(p.BoardZone.Count(m => m.HasDivineShield && m.AttackDamage == 2 && m.Health == 3) == 3,
            "Barker and Lothraxion");
        var priest = NewGame(CardClass.PRIEST);
        var deck = priest.Player1.DeckZone.Count;
        Play(priest, AddToHand(priest.Player1, "DMF_055"));
        var idol = priest.Player1.BoardZone[0];
        Check(idol.Health == 10 && idol.AttackDamage == 10 && priest.Player1.DeckZone.Count == deck, "Idol copy");
        var cloak = NewGame(CardClass.ROGUE);
        Play(cloak, AddToHand(cloak.Player1, "DMF_512"));
        Core2026Proof.End(cloak);
        Check(cloak.Player1.Hero.HasStealth, "Cloak through opposing turn");
        Core2026Proof.End(cloak);
        Check(!cloak.Player1.Hero.HasStealth, "Cloak expires");
        var saddle = NewGame(CardClass.HUNTER);
        Summon(saddle.Player1, "YOP_028");
        Play(saddle, AddToHand(saddle.Player1, "CS2_120"));
        Check(saddle.Player1.HandZone.Count == 1 && saddle.Player1.HandZone[0] is Minion beast &&
            beast.IsRace(Race.BEAST), "Saddlemaster after played Beast");
        var rogue = NewGame(CardClass.ROGUE);
        var returned = Summon(rogue.Player1, "CS2_182");
        Play(rogue, AddToHand(rogue.Player1, "DMF_071"), returned);
        Check(returned.Cost == 1, "Tenwu discount");
        var enemy = Summon(rogue.Player2, "CS2_182");
        Play(rogue, AddToHand(rogue.Player1, "DMF_519"), enemy);
        Check(enemy.Damage == 1, "Plunderer excludes itself");
        var shaman = NewGame(CardClass.SHAMAN);
        Play(shaman, AddToHand(shaman.Player1, "DMF_708"));
        Check(shaman.Player1.Hero.AttackDamage == 2, "Inara active turn");
        Core2026Proof.End(shaman);
        Check(shaman.Player1.Hero.AttackDamage == 0, "Inara opposing turn");
        var warlock = NewGame(CardClass.WARLOCK, deck: Deck("DMF_114"));
        Play(warlock, AddToHand(warlock.Player1, "DMF_113"));
        Check(warlock.Player1.HandZone.Count == 2 && warlock.Player1.HandZone.All(x => x.Cost == 0), "Free Admission");
        var warrior = NewGame(CardClass.WARRIOR);
        Summon(warrior.Player1, "DMF_532");
        Summon(warrior.Player1, "CS2_120");
        Summon(warrior.Player1, "CS2_120");
        var dragon = AddToHand(warrior.Player1, "DMF_528");
        warrior.DeathProcessingAndAuraUpdate();
        Check(dragon.Cost == dragon.Card.Cost - 2, "one type per minion");
    }

    private static void FaireSecrets()
    {
        var g = NewGame(CardClass.MAGE);
        var c = g.Player1;
        Summon(c, "DMF_102");
        var first = AddToHand(c, "DMF_107");
        var second = AddToHand(c, "EX1_287");
        g.DeathProcessingAndAuraUpdate();
        Check(first.Cost == 1 && second.Cost == 1, "Game Master preview");
        Play(g, first);
        Check(second.Cost == 3, "Game Master first only");
        Play(g, AddToHand(c, "DMF_106"));
        Check(c.BoardZone.Count == 3, "Conjurer copy");
        Core2026Proof.End(g);
        Core2026Proof.End(g);
        Check(!c.SecretZone.Any() && c.HandZone.Count == 5, "Rigged Faire Game and draw");
        var armored = NewGame(CardClass.MAGE);
        var defender = armored.Player1;
        defender.Hero.Armor = 3;
        Play(armored, AddToHand(defender, "DMF_107"));
        Core2026Proof.End(armored);
        defender.Hero.TakeDamage(Summon(armored.Player2, "CS2_182"), 2);
        Core2026Proof.End(armored);
        Check(defender.Hero.Armor == 1 && defender.SecretZone.Count == 1,
            "armor-only damage blocks Rigged Faire Game");
        var stolen = NewGame(CardClass.WARRIOR);
        Play(stolen, AddToHand(stolen.Player1, "DMF_122"));
        PlayerDecisionProof.Answer(stolen, stolen.Player1.Choice.Choices[0]);
        Check(stolen.Player1.HandZone[0].Card.Class == CardClass.HUNTER, "Mystery Winner falls back to Hunter");
        var hunter = NewGame(CardClass.HUNTER);
        Play(hunter, AddToHand(hunter.Player1, "DMF_122"));
        PlayerDecisionProof.Answer(hunter, hunter.Player1.Choice.Choices[0]);
        Check(hunter.Player1.HandZone[0].Card.IsSecret, "Mystery Winner");
        Play(hunter, AddToHand(hunter.Player1, "DMF_123"));
        Play(hunter, AddToHand(hunter.Player1, "DMF_086"));
        Check(hunter.Player1.BoardZone.Count == 3, "Petting Zoo");
        Core2026Proof.End(hunter);
        Core2026Proof.End(hunter);
        Check(hunter.Player1.BoardZone.Count == 4, "Open the Cages");
    }

    private static void EclipseAndOutcast()
    {
        var druid = NewGame(CardClass.DRUID);
        var c = druid.Player1;
        var owl = AddToHand(c, "DMF_060");
        var solar = AddToHand(c, "DMF_058");
        var body = Summon(druid.Player2, "CS2_182");
        Play(druid, AddToHand(c, "DMF_057"), body);
        Check(body.Damage == 3 && solar.Cost == 0 && owl.Cost == owl.Card.Cost - 1, "Lunar discount");
        Play(druid, solar);
        Check(AddToHand(c, "DMF_058").Cost == 2, "Lunar consumed");
        var dh = NewGame(CardClass.DEMONHUNTER);
        var pariah = Summon(dh.Player1, "DMF_222");
        Summon(dh.Player1, "DMF_217");
        var blade = AddToHand(dh.Player1, "DMF_227");
        dh.DeathProcessingAndAuraUpdate();
        Check(blade.Cost == blade.Card.Cost - 1, "outcast discount");
        Play(dh, blade);
        Check(pariah.AttackDamage == pariah.Card.ATK + 1 && dh.Player2.Hero.Health == 29, "outcast weapon");
        var step = NewGame(CardClass.DEMONHUNTER);
        Play(step, AddToHand(step.Player1, "DMF_229"));
        Play(step, step.Player1.HandZone[0]);
        Check(step.Player1.Hero.AttackDamage == 4, "play Stiltstepper draw");
        var guess = NewGame(CardClass.DRUID);
        Play(guess, AddToHand(guess.Player1, "DMF_075"));
        PlayerDecisionProof.Answer(guess, guess.Player1.Choice.Choices[0]);
        Check(guess.Player1.HandZone.Count == 1, "ties lose Guess the Weight");
    }

    private static void NeutralCards()
    {
        var g = NewGame(CardClass.WARRIOR);
        var c = g.Player1;
        Summon(c, "DMF_520");
        AddToHand(c, "CS2_120");
        AddToHand(c, "CS2_182");
        AddToHand(c, "DMF_244");
        Play(g, AddToHand(c, "DMF_202"));
        Check(c.BoardZone.Count(x => x.Card.Id == "DMF_523t" && x.AttackDamage == 3) == 2, "leader buffs Riders");
        var claw = Summon(c, "DMF_069");
        claw.Destroy();
        g.DeathProcessingAndAuraUpdate();
        Check(c.HandZone.Last() is Minion drawn && drawn.AttackDamage == 7 && drawn.Health == 8, "buff tutored minion");
        foreach (var id in new[] { "DMF_067", "CORE_DMF_067" })
        {
            var vendor = NewGame(CardClass.SHAMAN);
            var minion = (Minion)AddToHand(vendor.Player1, id);
            Play(vendor, minion);
            minion.Destroy();
            vendor.DeathProcessingAndAuraUpdate();
            Check(vendor.Player1.HandZone.Count == 2 && vendor.Player2.HandZone.Count == 2, "both draws " + id);
        }
    }

    private static void SecretsAndRepeats()
    {
        var stilt = NewGame(CardClass.DEMONHUNTER, deck: Deck("CS2_120"));
        Play(stilt, AddToHand(stilt.Player1, "DMF_229"));
        VerifyCloneAndSnapshot(stilt, "Stiltstepper draw", branch =>
        {
            var player = branch.Player1;
            Play(branch, AddToHand(player, "CS2_120"));
            Check(player.Hero.AttackDamage == 0, "another copy does not trigger Stiltstepper");
            Play(branch, player.HandZone[0]);
            Check(player.Hero.AttackDamage == 4, "only the drawn card enables Stiltstepper");
            Core2026Proof.End(branch);
            Check(player.Hero.AttackDamage == 0, "Stiltstepper attack expires");
        });
        var acrobat = NewGame(CardClass.DEMONHUNTER, deck: Deck("CS2_120"));
        var dh = acrobat.Player1;
        Play(acrobat, AddToHand(dh, "DMF_249"));
        Play(acrobat, dh.HandZone[1]);
        VerifyCloneAndSnapshot(acrobat, "Acrobatics after one play", branch =>
        {
            var player = branch.Player1;
            Play(branch, AddToHand(player, "CS2_120"));
            Check(player.HandZone.Count == 1, "same printing is not the tracked card");
            Play(branch, player.HandZone[0]);
            Check(player.HandZone.Count == 2, "both tracked cards played in reverse after restore");
        });
        var performers = NewGame(CardClass.DEMONHUNTER);
        var board = performers.Player1.BoardZone;
        Play(performers, AddToHand(performers.Player1, "DMF_224"));
        Check(board.Count == 7, "first wave");
        foreach (var m in board.ToArray()) m.Destroy();
        performers.DeathProcessingAndAuraUpdate();
        Check(board.Count == 7, "second wave");
        foreach (var m in board.ToArray()) m.Destroy();
        performers.DeathProcessingAndAuraUpdate();
        Check(board.Count == 0, "no third wave");
        var expiry = NewGame(CardClass.DRUID);
        Play(expiry, AddToHand(expiry.Player1, "DMF_058"));
        Core2026Proof.End(expiry);
        Core2026Proof.End(expiry);
        Play(expiry, AddToHand(expiry.Player1, "DMF_244"));
        Check(expiry.Player1.BoardZone.Count == 3, "unused Solar Eclipse expires");
        var g = NewGame(CardClass.DRUID);
        var p = g.Player1;
        Play(g, AddToHand(p, "DMF_058"));
        Play(g, AddToHand(p, "DMF_244"));
        Check(p.BoardZone.Count == 6, "Solar Eclipse doubles next spell");
        Play(g, AddToHand(p, "DMF_254t3"));
        Check(g.Player2.Hero.Health == 23, "Solar consumed once");

        foreach (var id in new[] { "YOP_017", "DMF_236" })
        {
            var game = NewGame(CardClass.MAGE);
            var secret = (Spell)Entity.FromCard(game.Player2, Cards.FromId(id));
            game.Player2.SecretZone.Add(secret);
            secret.Power.Trigger.Activate(secret);
            var caster = game.Player1;
            if (id == "YOP_017")
            {
                caster.NumCardsDrawnThisTurn = 0;
                Generic.Draw(caster);
                game.DeathProcessingAndAuraUpdate();
                Check(game.Player2.SecretZone.Count == 1, "first draw");
                Generic.Draw(caster);
                game.DeathProcessingAndAuraUpdate();
                Check(caster.HandZone[1].Card.Id == "DMF_065t", "second draw changed");
            }
            else
            {
                Play(game, AddToHand(caster, "DMF_244"));
                Check(!game.HistoryFacts.Query.PlayerCastsThisTurn(caster.Id).Any(), "original spell prevented");
            }
            Check(!game.Player2.SecretZone.Any(), "secret consumed " + id);
        }
    }

    private static void DeckAndCombat()
    {
        foreach (bool suppressed in new[] { false, true })
        {
            var g = NewGame(CardClass.ROGUE);
            var p = g.Player1;
            if (suppressed) Summon(g.Player2, "YOP_012");
            Summon(p, "DMF_514").Destroy();
            if (!suppressed) Summon(g.Player2, "YOP_012").Destroy();
            g.DeathProcessingAndAuraUpdate();
            var tickets = p.DeckZone.Where(x => x.Card.Id == "DMF_514t").ToArray();
            Check(tickets.Length == (suppressed ? 0 : 3), "ticket death suppression " + suppressed);
            if (!suppressed)
            {
                Generic.Draw(p, tickets[0]);
                g.DeathProcessingAndAuraUpdate();
                Check(p.BoardZone.Any(m => m.Card.Id == "DMF_514t2") && p.HandZone.Count >= 1, "bear and replacement");
            }
        }
        var priest = NewGame(CardClass.PRIEST);
        var owner = priest.Player1;
        Play(priest, AddToHand(owner, "DMF_056"));
        Check(owner.HandZone.Count == 2, "blood draws");
        Play(priest, owner.HandZone[0]);
        Check(owner.Hero.Health == 26 && owner.UsedMana == 8, "blood payment");
        var demon = NewGame(CardClass.DEMONHUNTER);
        var eye = Summon(demon.Player1, "DMF_230");
        demon.Player1.Hero.Damage = 6;
        demon.Player2.Hero.TakeDamage(eye, 3);
        Check(demon.Player2.Hero.Health == 24 && demon.Player1.Hero.Damage == 6, "lifesteal conversion once");
        var chaos = NewGame(CardClass.WARLOCK, deck: Deck("CS2_179"));
        Play(chaos, AddToHand(chaos.Player1, "DMF_534"));
        var swapped = (Minion)Generic.Draw(chaos.Player1);
        Check(swapped.AttackDamage == 4 && swapped.Cost == 3, "chaos swaps both values");
        var lunacy = NewGame(CardClass.MAGE, deck: Deck("CS2_029"));
        Play(lunacy, AddToHand(lunacy.Player1, "DMF_108"));
        var transformed = Generic.Draw(lunacy.Player1);
        Check(transformed.Card.Cost == 7 && transformed.Cost == 4, "Lunacy preserves cost");
        var hunt = NewGame(CardClass.HUNTER);
        Play(hunt, AddToHand(hunt.Player1, "DMF_089"));
        Check(hunt.Player1.BoardZone.Count == 1 && hunt.Player2.Hero.Health == 26, "Maxima attack and death");
        var copy = NewGame(CardClass.PRIEST);
        var victim = Summon(copy.Player2, "CS2_187");
        Play(copy, AddToHand(copy.Player1, "DMF_116"), victim);
        var self = copy.Player1.BoardZone[0];
        Check(self.Card.Id == "CS2_187" && self.Health == 4 && self.AttackDamage == 4 && victim.IsSilenced, "copy before silence");
    }

    private static void WheelLimits()
    {
        foreach (bool history in new[] { false, true })
        {
            foreach (bool immune in new[] { false, true })
            {
                var g = NewGame(CardClass.MAGE, history: history);
                foreach (var hero in new[] { g.Player1.Hero, g.Player2.Hero })
                {
                    hero.Damage = hero.BaseHealth - 1;
                    hero.IsImmune = immune;
                }
                var rod = (Spell)Entity.FromCard(g.Player1, Cards.FromId("DMF_004t6"));
                Generic.CastAutomaticSpell(g.Player1, g, rod, null, 0);
                int shots = g.IdEntityDic.Values.OfType<Spell>().Count(s => s.Card.Id == "EX1_279");
                Check(immune
                    ? shots <= 60 && g.Player1.Hero.Health == 1 && g.Player2.Hero.Health == 1
                    : shots == 1 && (g.Player1.Hero.IsDead ^ g.Player2.Hero.IsDead),
                    $"Rod stops at lethal or when damage is prevented, shots={shots}");
            }
            var limited = NewGame(CardClass.MAGE, history: history);
            var p = limited.Player1;
            for (int i = 0; i < 6; i++) Summon(p, "CS2_182");
            for (int i = 0; i < 3; i++) Summon(p.Opponent, "CS2_120");
            var goggles = (Spell)Entity.FromCard(p, Cards.FromId("DMF_004t4"));
            Generic.CastAutomaticSpell(p, limited, goggles, null, 0);
            Check(p.BoardZone.Count == 7 && p.Opponent.BoardZone.Count == 2, "Goggles stops at one free slot");
            for (int i = 0; i < 9; i++) AddToHand(p, "CS2_182");
            var fate = (Spell)Entity.FromCard(p, Cards.FromId("DMF_004t2"));
            Generic.CastAutomaticSpell(p, limited, fate, null, 0);
            Check(p.HandZone.Count == 10 && p.HandZone[9] is Spell && p.HandZone[9].Cost == 0 &&
                p.HandZone.Take(9).All(x => x.Cost == 4), "Hand of Fate discounts only the remaining slot");
        }
    }

    private static void OldGods()
    {
        var opening = NewGame(CardClass.MAGE, deck: Deck("CS2_182", "DMF_254"));
        Check(opening.Player1.DeckZone.Count == NewGame(CardClass.MAGE).Player1.DeckZone.Count + 3 &&
            opening.Player1.DeckZone.Count(x => x.Card.Id.StartsWith("DMF_254t")) == 4, "shatter at start");
        foreach (var (seed, outcome) in new[] { (1, 0), (2, 2), (3, 5), (5, 1), (7, 3), (11, 4), (45, 6) })
        {
            int spells = seed == 1 ? 9 : seed == 2 ? 11 : 10;
            var wheel = NewGame(CardClass.MAGE, seed);
            var caster = wheel.Player1;
            for (int i = 0; i < spells; i++)
            {
                caster.UsedMana = 0;
                Play(wheel, AddToHand(caster, "DMF_254t4"));
            }
            caster.UsedMana = 0;
            for (int i = 0; i < 4; i++) Summon(wheel.Player2, "CS2_182");
            var yogg = (Minion)AddToHand(caster, "DMF_004");
            int cursor = wheel.PowerHistory.Full.Count;
            Play(wheel, yogg);
            var selection = wheel.PowerHistory.Full.Skip(cursor).OfType<SabberStoneCore.Kettle.PowerHistoryMetaData>()
                .FirstOrDefault(m => m.Type == MetaDataType.EFFECT_SELECTION);
            int[] segments = { 0, 4, 1, 2, 3, 5, 6 };
            var destination = wheel.PowerHistory.Full.Skip(cursor).OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>()
                .FirstOrDefault(t => t.EntityId == yogg.Id && t.Tag == GameTag.FX_DATANUM_1);
            Check(outcome == 0 ? destination == null : destination?.Value == segments[outcome], "wheel actor " + seed);
            Check(outcome == 0 ? selection == null : selection?.Data == segments[outcome], "wheel selection " + seed);
            var scope = wheel.PowerHistory.Full.Skip(cursor).OfType<SabberStoneCore.Kettle.PowerHistoryCardSubSpell>()
                .FirstOrDefault(m => m.Source == yogg.Id && m.CardId == "DMF_004");
            Check(outcome == 0 ? scope == null : scope?.EffectIndex == 0, "wheel sub-spell " + seed);
            string result = wheel.IdEntityDic.Values.OfType<Spell>().FirstOrDefault(x => x.Card.Id.StartsWith("DMF_004t"))?.Card.Id;
            Check(result == (outcome == 0 ? null : "DMF_004t" + outcome), "wheel result " + seed);
            switch (outcome)
            {
                case 2:
                    Check(caster.HandZone.Count == 10 && caster.HandZone.All(x => x is Spell && x.Cost == 0), "Hand of Fate");
                    Core2026Proof.End(wheel);
                    Check(caster.HandZone.Any(x => x.Cost > 0), "free spells expire");
                    break;
                case 3:
                    Check(caster.BoardZone.IsFull && wheel.Player2.BoardZone.IsFull && yogg.IsRush, "Curse of Flesh");
                    break;
                case 4:
                    Check(caster.BoardZone.Count == 4 && wheel.Player2.BoardZone.Count == 1, "Goggles");
                    break;
                case 5:
                    Check(wheel.Player2.BoardZone.Count == 0 && yogg.AttackDamage == 23 && yogg.Health == 25, "Hunger");
                    break;
                case 6:
                    Check(caster.Hero.IsDead || wheel.Player2.Hero.IsDead, "Rod lethal");
                    break;
            }
            Check(wheel.IdEntityDic.Values.OfType<Spell>().Count(x => x.Card.Id.StartsWith("DMF_004t")) ==
                (spells >= 10 ? 1 : 0), "wheel threshold " + spells);
        }
        foreach (int direction in new[] { 0, 1 })
        {
            var g = NewGame(CardClass.MAGE);
            var p = g.Player1;
            var mine = Summon(p, "CS2_182");
            var left = Summon(g.Player2, "CS2_120");
            var right = Summon(g.Player2, "CS2_182");
            var silas = AddToHand(p, "DMF_074");
            Play(g, silas);
            var outward = p.BoardZone[direction];
            PlayerDecisionProof.Answer(g, p.Choice.Choices[direction]);
            Check((direction == 0 ? right : left).Controller == p &&
                outward.Controller == g.Player2, "rotation " + direction);
        }
        var game = NewGame(CardClass.MAGE);
        var owner = game.Player1;
        var initial = owner.DeckZone.Count;
        foreach (string part in new[] { "DMF_254t3", "DMF_254t4", "DMF_254t3", "DMF_254t5" })
        {
            owner.UsedMana = 0;
            Play(game, AddToHand(owner, part));
        }
        Check(owner.DeckZone.Count == initial && owner.BoardZone.Count == 1, "duplicate piece");
        VerifyCloneAndSnapshot(game, "fourth piece", branch =>
        {
            var p = branch.Player1;
            p.UsedMana = 0;
            Play(branch, AddToHand(p, "DMF_254t7"), p.BoardZone[0]);
            Check(p.BoardZone.Count == 0 && p.DeckZone.Count == initial + 1, "Maw and assembly");
            Play(branch, AddToHand(p, "DMF_254t3"));
            Check(p.DeckZone.Count == initial + 1, "assemble once");
        });
    }

    private static void AllForms()
    {
        foreach (var (id, upgraded) in new[]
        {
            ("DMF_247", "DMF_247t"),
            ("DMF_248", "DMF_248t"),
            ("DMF_061", "DMF_061t"),
            ("DMF_730", "DMF_730t"),
            ("DMF_083", "DMF_083t"),
            ("DMF_090", "DMF_090t"),
            ("DMF_101", "DMF_101t"),
            ("DMF_105", "DMF_105t"),
            ("DMF_064", "DMF_064t"),
            ("DMF_244", "DMF_244t"),
            ("DMF_054", "DMF_054t"),
            ("DMF_184", "DMF_184t"),
            ("DMF_186", "DMF_186a"),
            ("DMF_517", "DMF_517a"),
            ("DMF_701", "DMF_701t"),
            ("DMF_703", "DMF_703t"),
            ("DMF_117", "DMF_117t"),
            ("DMF_118", "DMF_118t"),
            ("DMF_526", "DMF_526a"),
            ("DMF_073", "DMF_073t"),
            ("DMF_078", "DMF_078t"),
            ("DMF_080", "DMF_080t"),
            ("DMF_082", "DMF_082t"),
            ("DMF_124", "DMF_124t"),
            ("DMF_163", "DMF_163t"),
            ("DMF_174", "DMF_174t"),
            ("YOP_003", "YOP_003t"),
            ("YOP_011", "YOP_011t"),
            ("YOP_015", "YOP_015t"),
            ("YOP_025", "YOP_025t")
        })
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = NewGame(CardClass.MAGE, seed);
            var p = g.Player1;
            var held = AddToHand(p, id);
            var next = Cards.FromId(upgraded);
            Play(g, AddToHand(p, "CORE_YOP_034"));
            var result = p.HandZone[0];
            Check(result.Id == held.Id && result.Card.Id == upgraded && next.Implemented, id + " upgraded");
            Check(result.Cost == next.Cost, id + " upgraded cost");
            if (result is Minion m)
                Check(m.AttackDamage == next.ATK && m.BaseHealth == next.Health, id + " upgraded stats");
            VerifyCloneAndSnapshot(g, id);
        }
    }

    private static void Interactions()
    {
        var g = NewGame(CardClass.MAGE);
        var p = g.Player1;
        var growth = (Minion)AddToHand(p, "DMF_124");
        Play(g, AddToHand(p, "CS2_182"));
        Play(g, AddToHand(p, "CS2_182"));
        Check(growth.AttackDamage == 4 && growth.BaseHealth == 4, "repeat corruption");
        var clown = NewGame(CardClass.DRUID);
        Play(clown, AddToHand(clown.Player1, "DMF_163t"));
        Check(clown.Player1.BoardZone.Count == 7, "fill board");
        var ring = NewGame(CardClass.MAGE);
        var mage = ring.Player1;
        Play(ring, AddToHand(mage, "DMF_105t"));
        for (int i = 0; i < 2; i++)
        {
            Check(mage.Choice != null, "Ring Toss choice " + i);
            PlayerDecisionProof.Answer(ring, mage.Choice.Choices[0]);
            Check(mage.SecretZone.Count == i + 1, "cast chosen Secret");
        }
        Check(mage.Choice == null, "Ring Toss complete");
    }

    private static void CorruptedPlays()
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        var low = AddToHand(p, "DMF_117t");
        var high = AddToHand(p, "DMF_118");
        var other = AddToHand(p, "CS2_182");
        Play(g, AddToHand(p, "YOP_007"));
        Check(low.Card.Id == "DMF_117t2" && low.Cost == 2, "Xanesh discounts once");
        Check(high.Card.Id == "DMF_118" && high.Cost == 4 && other.Cost == 4, "Xanesh after play");
        Play(g, AddToHand(p, "CS2_187"));
        Check(high.Card.Id == "DMF_118t" && high.Cost == 4, "discount survives corruption");
        p.UsedMana = 0;
        int enemy = g.Player2.DeckZone.Count;
        Play(g, high);
        Check(g.Player2.DeckZone.Count == enemy - 5, "Tickatus removes opposing cards");
        p.UsedMana = 0;
        Play(g, AddToHand(p, "DMF_188"));
        Check(p.HandZone.Count == 3 && p.HandZone[2].Card.Id == "DMF_118t" &&
            p.HandZone[2].Cost == 0, "return played form only");
        VerifyCloneAndSnapshot(g, "Y'Shaarj", branch =>
        {
            Core2026Proof.End(branch);
            Check(branch.Player1.HandZone[2].Cost == 6, "temporary zero expires");
        });

        foreach (bool upgraded in new[] { false, true })
        {
            var tank = NewGame(CardClass.SHAMAN);
            var enemyA = Summon(tank.Player2, "CS2_182");
            var enemyB = Summon(tank.Player2, "CS2_182");
            Play(tank, AddToHand(tank.Player1, upgraded ? "DMF_701t" : "DMF_701"), enemyA);
            Check(enemyB.Damage == (upgraded ? 2 : 0), "Dunk Tank separate wave");
            Check(upgraded ? enemyA.Zone.Type == Zone.GRAVEYARD : enemyA.Damage == 4, "Dunk Tank target");

            var zoo = NewGame(CardClass.HUNTER);
            var beast = (Minion)AddToHand(zoo.Player1, "CS2_120");
            Play(zoo, AddToHand(zoo.Player1, upgraded ? "DMF_090t" : "DMF_090"));
            Check(beast.AttackDamage == (upgraded ? 4 : 3), "hand Beast buff");

            var recruits = NewGame(CardClass.PALADIN);
            Play(recruits, AddToHand(recruits.Player1, upgraded ? "DMF_244t" : "DMF_244"));
            Check(recruits.Player1.BoardZone.Count == (upgraded ? 5 : 3), "Recruit wave");

            var pit = NewGame(CardClass.SHAMAN);
            Play(pit, AddToHand(pit.Player1, upgraded ? "DMF_703t" : "DMF_703"));
            Check(pit.Player1.BoardZone.Count == (upgraded ? 3 : 2), "Pit Master bodies");
        }
    }
}
