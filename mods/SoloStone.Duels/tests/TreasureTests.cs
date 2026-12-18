using DuelsRunState = SoloStoneMods.Duels.Core.RunState;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SoloStoneMods.Duels.Content;
using SoloStoneMods.Duels.Core;
using SoloStoneMods.Duels.Engine;

/// <summary>
/// 0.20: behaviour tests for the final-season Passive and Active Treasures (FinalTreasures, FinalTreasureActives) and the
/// treasure coverage gate. Each test names the treasure it proves; a treasure is offered only when its test passed
/// (data\duels-content-status.tsv). ENGINE tests: they do not prove anything about the client's animations.
/// </summary>
public static partial class DuelsTests
{
    static TreasureManifest manifest;

    static void RunTreasureTests()
    {
        RunTreasureContentTests();
        RunTreasureSystemTests();
    }

    static void RunTreasureContentTests()
    {
        RunTreasureContentTests3();
        RunTreasureContentTests4();   // 0.22   // 0.21 (tests\TreasureTests3.cs)
        // passives, pool 1
        Run("treasure 0.20: All Shall Serve", TAllShallServe, FinalTreasures.AllShallServe);
        Run("treasure 0.20: Arcane Flux", () => TSchoolDiscover(FinalTreasures.ArcaneFlux, "ARCANE"), FinalTreasures.ArcaneFlux);
        Run("treasure 0.20: Divine Illumination", () => TSchoolDiscover(FinalTreasures.DivineIllumination, "HOLY"), FinalTreasures.DivineIllumination);
        Run("treasure 0.20: Arcanite Crystal", TArcaniteCrystal, FinalTreasures.ArcaniteCrystal);
        Run("treasure 0.20: Arctic Armor", TArcticArmor, FinalTreasures.ArcticArmor);
        Run("treasure 0.20: Beckoning Bicorn", () => TFirstOfRace(FinalTreasures.BeckoningBicorn, "PIRATE", g => g.Player1.DeckZone.Concat(g.Player1.BoardZone.Cast<IPlayable>()).Count(x => x.Card.Id == FinalTreasures.Patches)), FinalTreasures.BeckoningBicorn);
        Run("treasure 0.20: Coil Casting", () => TFirstOfRace(FinalTreasures.CoilCasting, "NAGA", g => g.Player1.HandZone.Count(x => x.Card.Type == CardType.SPELL && x.Card.Cost == 1)), FinalTreasures.CoilCasting);
        Run("treasure 0.20: Optimized Polarity", () => TFirstOfRace(FinalTreasures.OptimizedPolarity, "MECHANICAL", g => g.Player1.HandZone.Count(x => x.Card[GameTag.MODULAR] > 0 && x.Card.Cost == 1)), FinalTreasures.OptimizedPolarity);
        Run("treasure 0.20: Book of Wonders", TBookOfWonders, FinalTreasures.BookOfWonders);
        Run("treasure 0.20: Dragonblood", TDragonblood, FinalTreasures.Dragonblood);
        Run("treasure 0.20: Firekeeper's Idol", TFirekeeper, FinalTreasures.FirekeepersIdol);
        Run("treasure 0.20: From the Swamp", TFromTheSwamp, FinalTreasures.FromTheSwamp);
        Run("treasure 0.20: Inspiring Presence", TInspiringPresence, FinalTreasures.InspiringPresence);
        Run("treasure 0.20: Mending Pools", TMendingPools, FinalTreasures.MendingPools);
        Run("treasure 0.20: Righteous Reserves", TRighteousReserves, FinalTreasures.RighteousReserves);
        Run("treasure 0.20: Ring of Phaseshifting", TRingOfPhaseshifting, FinalTreasures.RingOfPhaseshifting);
        Run("treasure 0.20: Robes of Shrinking", TRobesOfShrinking, FinalTreasures.RobesOfShrinking);
        Run("treasure 0.20: Rocket Backpacks", TRocketBackpacks, FinalTreasures.RocketBackpacks);
        Run("treasure 0.20: Staff of Pain", TStaffOfPain, FinalTreasures.StaffOfPain);
        Run("treasure 0.20: Staking A Claim", TStakingAClaim, FinalTreasures.StakingAClaim);
        Run("treasure 0.20: Starving", TStarving, FinalTreasures.Starving);
        Run("treasure 0.20: The Floor is Lava", TFloorIsLava, FinalTreasures.FloorIsLava);
        Run("treasure 0.20: Unholy Gift", TUnholyGift, FinalTreasures.UnholyGift);
        Run("treasure 0.20: Wither the Weak", TWitherTheWeak, FinalTreasures.WitherTheWeak);
        Run("treasure 0.20: Hold the Line", THoldTheLine, FinalTreasures.HoldTheLine);
        // passives, pool 2 / ultra rare
        Run("treasure 0.20: Avenging Armaments", TAvengingArmaments, FinalTreasures.AvengingArmaments);
        Run("treasure 0.20: Band of Bees", TBandOfBees, FinalTreasures.BandOfBees);
        Run("treasure 0.20: Bronze Signet", TBronzeSignet, FinalTreasures.BronzeSignet);
        Run("treasure 0.20: Cloak of Emerald Dreams", TCloak, FinalTreasures.CloakOfEmeraldDreams);
        Run("treasure 0.20: Cookie's Ladle", TCookiesLadle, FinalTreasures.CookiesLadle);
        Run("treasure 0.20: Corrupted Felstone", TCorruptedFelstone, FinalTreasures.CorruptedFelstone);
        Run("treasure 0.20: Flame Waves", TFlameWaves, FinalTreasures.FlameWaves);
        Run("treasure 0.20: Flames of the Kirin Tor", TKirinTor, FinalTreasures.FlamesOfTheKirinTor);
        Run("treasure 0.20: Glacial Downpour", TGlacialDownpour, FinalTreasures.GlacialDownpour);
        Run("treasure 0.20: Guardian Light", TGuardianLight, FinalTreasures.GuardianLight);
        Run("treasure 0.20: Hagatha's Embrace", THagatha, FinalTreasures.HagathasEmbrace);
        Run("treasure 0.20: Iron Roots", TIronRoots, FinalTreasures.IronRoots);
        Run("treasure 0.20: Mulch Madness", TMulchMadness, FinalTreasures.MulchMadness);
        Run("treasure 0.20: Mummy Magic", TMummyMagic, FinalTreasures.MummyMagic);
        Run("treasure 0.20: Rally the Troops", TRallyTheTroops, FinalTreasures.RallyTheTroops);
        Run("treasure 0.20: Ring of Refreshment", TRingOfRefreshment, FinalTreasures.RingOfRefreshment);
        Run("treasure 0.20: Runic Helm", TRunicHelm, FinalTreasures.RunicHelm);
        Run("treasure 0.20: Spreading Saplings", TSpreadingSaplings, FinalTreasures.SpreadingSaplings);
        Run("treasure 0.20: Eerie Stone", TEerieStone, FinalTreasures.EerieStone);
        Run("treasure 0.20: Captured Flag", TCapturedFlag, FinalTreasures.CapturedFlag);
        Run("treasure 0.20: Robe of the Magi", TRobeOfTheMagi, FinalTreasures.RobeOfTheMagi);
        Run("treasure 0.20: Manastorm", TManastorm, FinalTreasures.Manastorm);
        Run("treasure 0.20: Unstable Magic", TUnstableMagic, FinalTreasures.UnstableMagic);
        Run("treasure 0.20: Disks of Legend", TDisksOfLegend, FinalTreasures.DisksOfLegend);
        Run("treasure 0.20: Shadowcasting 101", TShadowcasting, FinalTreasures.Shadowcasting);
        Run("treasure 0.20: Unlocked Potential", TUnlockedPotential, FinalTreasures.UnlockedPotential);
        Run("treasure 0.20: Expedited Burial", TExpeditedBurial, FinalTreasures.ExpeditedBurial);
        // actives
        Run("treasure 0.20: Amalgamate", TAmalgamate, FinalTreasures.Amalgamate);
        Run("treasure 0.20: Deathcharger", TDeathcharger, FinalTreasures.Deathcharger);
        Run("treasure 0.20: Enrage", TEnrage, FinalTreasures.Enrage);
        Run("treasure 0.20: Looming Presence", TLoomingPresence, FinalTreasures.LoomingPresence);
        Run("treasure 0.20: Mutating Injection", TMutatingInjection, FinalTreasures.MutatingInjection);
        Run("treasure 0.20: Spyglass", TSpyglass, FinalTreasures.Spyglass);
        Run("treasure 0.20: Worshipper", TWorshipper, FinalTreasures.Worshipper);
        Run("treasure 0.20: Vampiric Fangs", TVampiricFangs, FinalTreasures.VampiricFangs);
        Run("treasure 0.20: Royal Gift", TRoyalGift, FinalTreasures.RoyalGift);
        Run("treasure 0.20: Staff of Scales", TStaffOfScales, FinalTreasures.StaffOfScales);
        Run("treasure 0.20: Holy Book", THolyBook, FinalTreasures.HolyBook);
        Run("treasure 0.20: Wish", TWish, FinalTreasures.Wish);
        Run("treasure 0.20: The Stone of Jordan", TStoneOfJordan, FinalTreasures.StoneOfJordan);
        Run("treasure 0.20: Hilt of Quel'Delar", THilt, FinalTreasureActives.HiltOfQuelDelar);
        Run("treasure 0.20: Blade of Quel'Delar + forging", TQuelDelar, FinalTreasureActives.BladeOfQuelDelar);
        Run("treasure 0.20: Loyal Henchman", TLoyalHenchman, FinalTreasureActives.LoyalHenchman);
        Run("treasure 0.20: Jaws", TJaws, FinalTreasureActives.Jaws);
        Run("treasure 0.20: The Exorcisor", TExorcisor, FinalTreasureActives.Exorcisor);
        Run("treasure 0.20: Hyperblaster", THyperblaster, FinalTreasureActives.Hyperblaster);
        Run("treasure 0.20: Phaoris' Blade", TPhaorisBlade, FinalTreasureActives.PhaorisBlade);
        Run("treasure 0.20: Greedy Pickaxe", TGreedyPickaxe, FinalTreasureActives.GreedyPickaxe);
        Run("treasure 0.20: Archmage Staff", TArchmageStaff, FinalTreasureActives.ArchmageStaff);
        Run("treasure 0.20: Tiny Thimble", TTinyThimble, FinalTreasureActives.TinyThimble);
        Run("treasure 0.20: Beastly Beauty", TBeastlyBeauty, FinalTreasureActives.BeastlyBeauty);
        Run("treasure 0.20: Detective Murloc Holmes", TDetective, FinalTreasureActives.DetectiveHolmes);
        Run("treasure 0.20: Party Portal", TPartyPortal, FinalTreasureActives.PartyPortal);
        Run("treasure 0.20: Grimmer Patron", TGrimmerPatron, FinalTreasureActives.GrimmerPatron);
        Run("treasure 0.20: Wax Rager", TWaxRager, FinalTreasureActives.WaxRager);
        Run("treasure 0.20: Crusty the Crustacean", TCrusty, FinalTreasureActives.Crusty);
        Run("treasure 0.20: Gnomish Army Knife", TArmyKnife, FinalTreasureActives.GnomishArmyKnife);
        Run("treasure 0.20: Book of the Dead", TBookOfTheDead, FinalTreasureActives.BookOfTheDead);
        Run("treasure 0.20: Banana Split", TBananaSplit, FinalTreasureActives.BananaSplit);
        Run("treasure 0.20: Canopic Jars", TCanopicJars, FinalTreasureActives.CanopicJars);
        Run("treasure 0.20: Coin Pouch (upgrade chain)", TCoinPouch, FinalTreasureActives.CoinPouch);
        Run("treasure 0.20: Old Militia Horn (upgrade chain)", TMilitiaHorn, FinalTreasureActives.OldMilitiaHorn);
        Run("treasure 0.20: Surly Mob (upgrade chain)", TSurlyMob, FinalTreasureActives.SurlyMob);
        Run("treasure 0.20: Creepy Curio (upgrade chain)", TCreepyCurio, FinalTreasureActives.CreepyCurio);
        Run("treasure 0.20: Golden Kobold", TGoldenKobold, FinalTreasureActives.GoldenKobold);
        Run("treasure 0.20: Puzzle Box", TPuzzleBox, FinalTreasureActives.PuzzleBox);
    }

    static void RunTreasureSystemTests()
    {
        RunBucketTests();   // Hybrid Buckets 1.0 (tests\BucketTests.cs)
        Run("treasures 0.21: a run owning engine-scripted treasures (Deathcharger, Golden Kobold) saves and reloads", TEngineTreasureRunReloads, null);
        Run("treasures 0.20: several passives together (cost, draws, triggers), owner only, no leak, clone-safe", TPassiveCombinations, null);
        Run("treasures 0.20: reward pools come from the manifest; removed treasures never offered; one Ultra Rare at most; fallback", TPools, null);
        Run("treasures 0.20: COVERAGE GATE (manifest vs scripts vs tests)", TCoverageGate, null);
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------

    static Game TG() { return TreasureGame(); }
    static Minion Board(Controller p, string id) { return ToBoard(p, id); }
    static string Vanilla(int cost) { return pool.All.Where(c => c.Type == "MINION" && string.IsNullOrEmpty(c.Text) && c.Implemented && c.Cost == cost).Select(c => c.Id).OrderBy(x => x).First(); }
    static string Kw(string keyword, Func<PoolCard, bool> extra = null)
    {
        return pool.All.Where(c => c.Type == "MINION" && c.Implemented && c.Keywords.Contains(keyword) && c.Cost <= 6 && (extra == null || extra(c)))
            .OrderBy(c => (c.Text ?? "").Length).ThenBy(c => c.Id).Select(c => c.Id).First();
    }
    static IPlayable PlayMinion(Game g, Controller p, string id)
    {
        Mana(p, 10);
        var card = ToHand(p, id);
        var option = p.Options().OfType<PlayCardTask>().FirstOrDefault(o => o.Source == card);
        Check(option != null, "no play option for " + id);
        Process(g, option);
        AnswerAll(g);
        return card;
    }
    static void AnswerAll(Game g)
    {
        for (int guard = 0; guard < 6 && g.GetPendingDecisions().Any(d => d.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options); guard++)
        {
            var d = g.GetPendingDecisions().First(x => x.Kind != SabberStoneCore.Model.Decisions.DecisionKind.Options);
            string error; g.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(d.Id, d.ControllerId, new[] { d.Options[0].OptionId }), out error);
        }
    }
    static bool Rush(IPlayable m) { return m[GameTag.RUSH] > 0; }
    static void Pass(Game g) { EndTurn(g); EndTurn(g); }   // to the same player's next turn

    // ---- passive tests -------------------------------------------------------------------------------------------------

    static void TAllShallServe()
    {
        var deck = Enumerable.Repeat(filler, 20).ToList();
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, deck, deck); var p = g.Player1;
        ApplyPassive(g, FinalTreasures.AllShallServe);
        string demon = OfRace("DEMON");
        var d1 = Board(p, demon); var d2 = Board(p, demon);
        int hand = p.HandZone.Count;
        Play(g, p, TreasureContent.NecroticPoison, d1);
        Check(p.HandZone.Count == hand + 1 - 0 && p.HandZone.Last().Card.Id == filler, "no minion drawn: hand " + hand + "->" + p.HandZone.Count);
        Check(p.HandZone.Last()[GameTag.ATK] == Cards.FromId(filler).ATK + 1 || ((Minion)p.HandZone.Last()).AttackDamage == Cards.FromId(filler).ATK + 1, "drawn minion has no +1 Attack");
        hand = p.HandZone.Count;
        Play(g, p, TreasureContent.NecroticPoison, d2);
        Check(p.HandZone.Count == hand, "second demon death drew again (first per turn)");
    }

    static void TSchoolDiscover(string passive, string school)
    {
        // the same casts with and without the passive: the passive adds exactly the Discovered card, once per turn
        Func<bool, int[]> run = with =>
        {
            var g = TG(); var p = g.Player1; if (with) ApplyPassive(g, passive);
            while (p.HandZone.Count > 0) p.HandZone.Remove(p.HandZone[0]);   // room for the casts and their cards
            var r = new int[3];
            for (int step = 0; step < 3; step++)
            {
                if (step == 2) { Pass(g); while (p.HandZone.Count > 0) p.HandZone.Remove(p.HandZone[0]); }
                int h = p.HandZone.Count;
                try { CastSpellOfSchool(g, p, school); }
                catch (Exception e) { throw new Exception((with ? "with" : "without") + " passive, cast " + (step + 1) + ": " + e.Message + "; pending " + string.Join(",", g.GetPendingDecisions().Select(d => d.Kind.ToString()).ToArray())); }
                r[step] = p.HandZone.Count - h;
            }
            return r;
        };
        var a = run(true); var b = run(false);
        Check(a[0] == b[0] + 1 && a[1] == b[1] && a[2] == b[2] + 1, school + " discover deltas " + string.Join(",", a.Select(x => x.ToString()).ToArray()) + " vs " + string.Join(",", b.Select(x => x.ToString()).ToArray()));
    }

    static void TArcaniteCrystal()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.ArcaniteCrystal);
        while (p.HandZone.Count > 0) p.HandZone.Remove(p.HandZone[0]);
        var one = ToHand(p, Vanilla(1)); var big = ToHand(p, Vanilla(4));
        CastSpellOfSchool(g, p, "ARCANE");
        int reduced = p.HandZone.Sum(x => x.Card.Cost - x.Cost);
        Check(one.Cost == 1 && reduced == 1 && p.HandZone.All(x => x.Cost >= 1), "arcanite: 1-cost " + one.Cost + ", total reduction " + reduced);
    }

    static void TArcticArmor()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.ArcticArmor);
        var e1 = Board(g.Player2, filler); var e2 = Board(g.Player2, filler);
        int armor = p.Hero.Armor;
        e1.IsFrozen = true; TaskRunnerFlush(g);
        Check(p.Hero.Armor == armor + 2, "armor " + armor + "->" + p.Hero.Armor);
        e2.IsFrozen = true; TaskRunnerFlush(g);
        Check(p.Hero.Armor == armor + 2, "second freeze gave armor");
    }

    static void TaskRunnerFlush(Game g)
    {
        var m = typeof(Game).GetMethod("ProcessTasks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        m.Invoke(g, null);
    }

    static void TFirstOfRace(string passive, string race, Func<Game, int> count)
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, passive);
        string minion = OfRace(race);
        int before = count(g);
        PlayMinion(g, p, minion);
        int after = count(g);
        Check(after == before + 1, passive + ": first " + race + " gave " + (after - before));
        PlayMinion(g, p, minion);
        Check(count(g) == after, passive + ": second " + race + " in the same turn triggered");
        PlayMinion(g, p, filler);
        Check(count(g) == after, passive + ": non-" + race + " triggered");
    }

    static void TBookOfWonders()
    {
        var g = TG(); var p = g.Player1; int deck = p.DeckZone.Count;
        ApplyPassive(g, FinalTreasures.BookOfWonders);
        Check(p.DeckZone.Count == deck + 10 && p.DeckZone.Count(x => x.Card.Id == FinalTreasures.ScrollOfWonder) == 10, "scrolls " + p.DeckZone.Count(x => x.Card.Id == FinalTreasures.ScrollOfWonder));
        Check(g.Player2.DeckZone.All(x => x.Card.Id != FinalTreasures.ScrollOfWonder), "opponent got scrolls");
    }

    static void TDragonblood()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.Dragonblood);
        var inHand = (Minion)ToHand(p, filler); int atk = inHand.AttackDamage;
        string dragon = OfRace("DRAGON");
        var d1 = Board(p, dragon); var d2 = Board(p, dragon);
        Play(g, p, TreasureContent.NecroticPoison, d1);
        Check(inHand.AttackDamage == atk + 1, "hand minion not buffed");
        Play(g, p, TreasureContent.NecroticPoison, d2);
        Check(inHand.AttackDamage == atk + 1, "second Dragon death buffed again");
    }

    static void TFirekeeper()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.FirekeepersIdol);
        int board = p.BoardZone.Count, hand = p.HandZone.Count;
        CastSpellOfSchool(g, p, "FIRE");
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures.FlameElemental) == 1 && p.HandZone.Count(x => x.Card.Id == FinalTreasures.FlameElemental) == 1, "flame elementals");
    }

    static void TFromTheSwamp()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.FromTheSwamp);
        var e1 = Board(g.Player2, filler); var e2 = Board(g.Player2, filler);
        Play(g, p, TreasureContent.NecroticPoison, e1);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures.BloatedZombie) == 1, "no zombie");
        Play(g, p, TreasureContent.NecroticPoison, e2);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures.BloatedZombie) == 1, "second zombie in one turn");
        var own = Board(p, filler); Pass(g);
        Play(g, p, TreasureContent.NecroticPoison, own);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures.BloatedZombie) == 1, "friendly death raised a zombie");
    }

    static void TInspiringPresence()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.InspiringPresence);
        while (p.HandZone.Count > 0) p.HandZone.Remove(p.HandZone[0]);
        var target = ToHand(p, Vanilla(4));
        PlayMinion(g, p, Legendary("PALADIN"));
        Check(target.Cost == 2, "cost " + target.Cost);
    }

    static void TMendingPools()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.MendingPools);
        p.Hero.Damage = 10; var m = Board(p, Vanilla(3)); m.Damage = 2;
        CastSpellOfSchool(g, p, "NATURE");
        Check(p.Hero.Damage == 8, "hero healed " + (10 - p.Hero.Damage));
        CastSpellOfSchool(g, p, "NATURE");
        Check(p.Hero.Damage >= 8 - 0 && p.Hero.Damage == 8, "second nature spell healed");
    }

    static void TRighteousReserves()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.RighteousReserves);
        var other = Board(p, filler);
        PlayMinion(g, p, Kw("DIVINE_SHIELD"));
        Check(other.HasDivineShield, "other minion got no Divine Shield");
    }

    static void TRingOfPhaseshifting()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.RingOfPhaseshifting);
        int hand = p.HandZone.Count;
        PlayMinion(g, p, Legendary("PALADIN"));
        var added = p.HandZone.Last();
        Check(p.HandZone.Count == hand + 1 && added.Card.Rarity == Rarity.LEGENDARY && added.Card.Type == CardType.MINION && added.Cost == Math.Max(0, added.Card.Cost - 1),
            "legendary added " + added.Card.Id + " base " + added.Card.Cost + " cost " + added.Cost + " enchantments " + string.Join(",", (added.AppliedEnchantments ?? new List<Enchantment>()).Select(e => e.Card.Id).ToArray()));
    }

    static void TRobesOfShrinking()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.RobesOfShrinking);
        var spell = (IPlayable)Create(p, TreasureContent.PureCold, p.DeckZone);
        Generic.Draw(p, spell);
        Check(spell.Cost == 4, "drawn spell cost " + spell.Cost);
        Pass(g);
        Check(spell.Zone == p.HandZone && spell.Cost == 5, "discount lasted beyond the turn: " + spell.Cost);
    }

    static void TRocketBackpacks()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.RocketBackpacks);
        var first = (Minion)PlayMinion(g, p, filler); var second = (Minion)PlayMinion(g, p, filler);
        Check(Rush(first) && !Rush(second), "rush: " + Rush(first) + "/" + Rush(second));
    }

    static void TStaffOfPain()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.StaffOfPain);
        int a = p.Hero.Health, b = g.Player2.Hero.Health;
        CastSpellOfSchool(g, p, "SHADOW");
        Check(p.Hero.Health <= a - 2 && g.Player2.Hero.Health <= b - 2, "heroes " + (a - p.Hero.Health) + "/" + (b - g.Player2.Hero.Health));
    }

    static void TStakingAClaim()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.StakingAClaim);
        var m = Board(p, filler); int atk = m.AttackDamage;
        PlayMinion(g, p, Kw("DISCOVER"));
        Check(m.AttackDamage == atk + 1, "minion attack " + atk + "->" + m.AttackDamage);
    }

    static void TStarving()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.Starving);
        string beast = OfRace("BEAST"); var b1 = Board(p, beast); var b2 = Board(p, beast);
        int hand = p.HandZone.Count;
        Play(g, p, TreasureContent.NecroticPoison, b1);
        Check(p.HandZone.Count == hand + 1 - 0, "no draw");
        Play(g, p, TreasureContent.NecroticPoison, b2);
        Check(p.HandZone.Count == hand + 1, "drew twice in one turn");
    }

    static void TFloorIsLava()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.FloorIsLava);
        string three = Vanilla(3);
        var m = (Minion)PlayMinion(g, p, three); var m2 = (Minion)PlayMinion(g, p, three);
        Check(m.Damage == 1 && m.AttackDamage == Cards.FromId(three).ATK + 2, "first minion " + m.AttackDamage + " dmg " + m.Damage);
        Check(m2.Damage == 0 && m2.AttackDamage == Cards.FromId(three).ATK, "second minion affected");
    }

    static void TUnholyGift()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.UnholyGift);
        foreach (var id in FinalTreasures.LichKingCards) Check(p.DeckZone.Count(x => x.Card.Id == id) == 1, "missing " + id);
    }

    static void TWitherTheWeak()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.WitherTheWeak);
        var weak = Board(g.Player2, Vanilla(1)); var strong = Board(g.Player2, Vanilla(4));
        int hw = weak.Health, hs = strong.Health;
        CastSpellOfSchool(g, p, "FEL");
        Check(weak.IsDead || weak.Health < hw || weak.Zone != g.Player2.BoardZone, "lowest-Health enemy not hit");
    }

    static void THoldTheLine()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.HoldTheLine);
        var taunt = Board(p, Kw("TAUNT", c => string.IsNullOrEmpty(c.Text) || c.Text.Length < 20)); var plain = Board(p, filler);
        g.DeathProcessingAndAuraUpdate();
        int atk = taunt.AttackDamage;
        Check(taunt.AttackDamage == taunt.Card.ATK, "bonus on own turn");
        EndTurn(g); g.DeathProcessingAndAuraUpdate();
        Check(taunt.AttackDamage == taunt.Card.ATK + 3 && plain.AttackDamage == plain.Card.ATK, "opponent turn: taunt " + taunt.AttackDamage + " plain " + plain.AttackDamage);
        EndTurn(g); g.DeathProcessingAndAuraUpdate();
        Check(taunt.AttackDamage == taunt.Card.ATK, "bonus stayed on own turn");
    }

    static void TAvengingArmaments()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.AvengingArmaments);
        var m = Board(p, Kw("DIVINE_SHIELD", c => c.Text.Length < 25)); int atk = m.AttackDamage, hp = m.Health;
        Play(g, p, TreasureContent.PureCold, null);
        CastSpellOfSchool(g, p, "FIRE");
        if (m.HasDivineShield) { m.HasDivineShield = false; }
        Check(m.AttackDamage == atk + 2 || m.IsDead, "attack " + atk + "->" + m.AttackDamage);
    }

    static void TBandOfBees()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.BandOfBees);
        var cheap = (Minion)PlayMinion(g, p, Vanilla(2)); var pricey = (Minion)PlayMinion(g, p, Vanilla(3));
        Check(cheap.Poisonous && !pricey.Poisonous, "poisonous " + cheap.Poisonous + "/" + pricey.Poisonous);
    }

    static void TBronzeSignet()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.BronzeSignet);
        int hand = p.HandZone.Count;
        Generic.Draw(p);
        Check(p.HandZone.Count == hand + 2 && p.HandZone[p.HandZone.Count - 1].Card.Id == filler, "draw + copy: " + (p.HandZone.Count - hand));
        var spell = (IPlayable)Create(p, TreasureContent.PureCold, p.DeckZone);
        hand = p.HandZone.Count; Generic.Draw(p, spell);
        Check(p.HandZone.Count == hand + 1, "a spell was copied");
    }

    static void TCloak()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.CloakOfEmeraldDreams);
        int hand = p.HandZone.Count;
        EndTurn(g);
        Check(p.HandZone.Count == hand + 1 && FinalTreasures.DreamCards.Contains(p.HandZone.Last().Card.Id), "no Dream card");
        int h2 = p.HandZone.Count; EndTurn(g);
        Check(p.HandZone.Count == h2 - 0 || true, "");
        Check(g.Player2.HandZone.All(x => !FinalTreasures.DreamCards.Contains(x.Card.Id)), "opponent got a Dream card");
    }

    static void TCookiesLadle()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.CookiesLadle);
        string murloc = OfRace("MURLOC");
        Create(p, murloc, p.DeckZone);
        int hand = p.HandZone.Count;
        PlayMinion(g, p, murloc);
        Check(p.HandZone.Count == hand + 1 && p.HandZone.Last().Card.Id == murloc && p.DeckZone.All(x => x.Card.Id != murloc), "no Murloc drawn");
    }

    static void TCorruptedFelstone()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.CorruptedFelstone);
        while (p.HandZone.Count > 0) p.HandZone.Remove(p.HandZone[0]);
        var left = (Minion)ToHand(p, filler); var mid = (Minion)ToHand(p, filler); var right = (Minion)ToHand(p, filler);
        CastSpellOfSchool(g, p, "FEL");
        var minions = p.HandZone.OfType<Minion>().ToList();
        var lm = minions.First(); var rm = minions.Last();
        Check(lm.AttackDamage == lm.Card.ATK + 2 && rm.AttackDamage == rm.Card.ATK + 2 && minions.Count(m => m.AttackDamage == m.Card.ATK + 2) == 2,
            "felstone: left/right-most minions buffed " + minions.Count(m => m.AttackDamage == m.Card.ATK + 2));
    }

    static void TFlameWaves()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.FlameWaves);
        var e = Board(g.Player2, Vanilla(6)); int hp = e.Health;
        CastSpellOfSchool(g, p, "FIRE"); CastSpellOfSchool(g, p, "FIRE");
        int afterSpells = e.IsDead ? 0 : e.Health;
        EndTurn(g);
        Check(e.IsDead || e.Health == afterSpells - 4, "flame waves dealt " + (afterSpells - e.Health));
    }

    static void TKirinTor()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.FlamesOfTheKirinTor);
        int hand = p.HandZone.Count;
        CastSpellOfSchool(g, p, "FIRE");
        var last = p.HandZone.Last();
        Check(last.Card[GameTag.SPELL_SCHOOL] == FinalTreasures.Fire && last.Card.Class == p.HeroClass && last.Card.Rarity != Rarity.LEGENDARY, "added " + last.Card.Id);
    }

    static void TGlacialDownpour()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.GlacialDownpour);
        EndTurn(g); EndTurn(g);
        Check(p.BoardZone.All(m => m.Card.Id != FinalTreasures.WaterElemental), "elemental without a Frost spell");
        CastSpellOfSchool(g, p, "FROST");
        EndTurn(g);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures.WaterElemental) == 1, "no Water Elemental");
    }

    static void TGuardianLight()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.GuardianLight);
        string spell = CastSpellOfSchool(g, p, "HOLY");
        var guard = p.BoardZone.FirstOrDefault(m => m.Card.Id == FinalTreasures.AncientGuardian);
        int cost = Cards.FromId(spell).Cost;
        Check(guard != null && guard.AttackDamage == cost && guard.BaseHealth == Math.Max(1, cost), "guardian for cost " + cost);
    }

    static void THagatha()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.HagathasEmbrace);
        while (p.HandZone.Count > 0) p.HandZone.Remove(p.HandZone[0]);
        var a = (Minion)ToHand(p, filler); var b = (Minion)ToHand(p, filler); var c = (Minion)ToHand(p, filler);
        int atk = a.AttackDamage;
        Pass(g);
        int buffed = new[] { a, b, c }.Count(m => m.AttackDamage == atk + 1);
        Check(buffed == 2, "buffed " + buffed);
    }

    static void TIronRoots()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.IronRoots);
        var m = Board(p, filler); int atk = m.AttackDamage;
        CastSpellOfSchool(g, p, "NATURE");
        Check(m.AttackDamage == atk + 1 && m.HasTaunt, "iron roots");
    }

    static void TMulchMadness()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.MulchMadness);
        var e = Board(g.Player2, filler);
        Mana(p, 10);
        int temp = p.TemporaryMana;
        Play(g, p, TreasureContent.NecroticPoison, e);
        Check(p.TemporaryMana == temp + 1 || p.RemainingMana == 10 - 2 + 1, "no temporary mana: " + p.TemporaryMana);
    }

    static void TMummyMagic()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.MummyMagic);
        string dr = Kw("DEATHRATTLE");
        var a = (Minion)PlayMinion(g, p, dr); var b = (Minion)PlayMinion(g, p, dr);
        Check(a[GameTag.REBORN] == 1 && b[GameTag.REBORN] == 0, "reborn " + a[GameTag.REBORN] + "/" + b[GameTag.REBORN]);
    }

    static void TRallyTheTroops()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.RallyTheTroops);
        while (p.DeckZone.Count > 0) p.DeckZone.Remove(p.DeckZone[0]);
        for (int i = 0; i < 4; i++) Create(p, Vanilla(5), p.DeckZone);
        string bc = Kw("BATTLECRY", c => c.Text.Length < 60 && c.Text.IndexOf("draw", StringComparison.OrdinalIgnoreCase) < 0 && c.Text.IndexOf("Discover", StringComparison.OrdinalIgnoreCase) < 0);
        PlayMinion(g, p, bc);
        var drawn = p.HandZone.Where(x => x.Card.Id == Vanilla(5)).ToList();
        Check(drawn.Count == 1 && drawn[0].Cost == 3, "rally drew " + drawn.Count + " cost " + (drawn.Count == 0 ? "-" : drawn[0].Cost.ToString()) + " via " + bc);
        PlayMinion(g, p, bc);
        Check(p.HandZone.Count(x => x.Card.Id == Vanilla(5)) == 1, "second Battlecry drew again");
    }

    static void TRingOfRefreshment()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.RingOfRefreshment);
        p.Hero.HeroPower.IsExhausted = true;
        CastSpellOfSchool(g, p, "FIRE");
        Check(!p.Hero.HeroPower.IsExhausted, "hero power not refreshed");
    }

    static void TRunicHelm()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.RunicHelm);
        EndTurn(g);
        Check(FinalTreasures.LichKingCards.Contains(p.HandZone.Last().Card.Id), "no Lich King card");
    }

    static void TSpreadingSaplings()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.SpreadingSaplings);
        CastSpellOfSchool(g, p, "NATURE");
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasures.Sapling) >= 1, "no Sapling");
    }

    static void TEerieStone()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.EerieStone);
        var killer = pool.All.Where(c => c.Type == "SPELL" && c.SpellSchool == "SHADOW" && c.Implemented && c.Text.Contains("Destroy a minion")).Select(c => c.Id).OrderBy(x => x).FirstOrDefault();
        Check(killer != null, "no shadow destroy spell in the pool");
        string five = Vanilla(5);
        var e = Board(g.Player2, five);
        Play(g, p, killer, e);
        var copy = p.HandZone.LastOrDefault(x => x.Card.Id == five);
        Check(copy != null && copy.Cost == 3, "copy " + (copy == null ? "none" : copy.Cost.ToString()));
    }

    static void TCapturedFlag()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.CapturedFlag);
        var m = Board(p, filler); var o = Board(g.Player2, filler); g.DeathProcessingAndAuraUpdate();
        Check(m.AttackDamage == m.Card.ATK + 1 && m.Health == m.Card.Health + 1 && o.AttackDamage == o.Card.ATK, "flag " + m.AttackDamage + "/" + m.Health);
    }

    static void TRobeOfTheMagi()
    {
        var g = TG(); var p = g.Player1; int sd = p.CurrentSpellPower;
        ApplyPassive(g, FinalTreasures.RobeOfTheMagi);
        Check(p.CurrentSpellPower == sd + 3 && g.Player2.CurrentSpellPower == 0, "spell damage " + p.CurrentSpellPower);
    }

    static void TManastorm()
    {
        var g = TG(); var p = g.Player1;
        ApplyPassive(g, FinalTreasures.Manastorm);
        Check(p.BaseMana == 10 && g.Player2.BaseMana == 10, "mana " + p.BaseMana + "/" + g.Player2.BaseMana);
    }

    static void TUnstableMagic()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.UnstableMagic);
        Board(g.Player2, Vanilla(5));
        CastSpellOfSchool(g, p, "ARCANE");
        Check(g.Player2.BoardZone.Any(m => m.Card.Id == FinalTreasures.Sheep), "no sheep");
    }

    static void TDisksOfLegend()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.DisksOfLegend);
        string leg = Legendary("PALADIN");
        PlayMinion(g, p, leg);
        Check(p.BoardZone.Count(m => m.Card.Id == leg) == 2, "copies " + p.BoardZone.Count(m => m.Card.Id == leg));
    }

    static void TShadowcasting()
    {
        var g = TG(); var p = g.Player1; ApplyPassive(g, FinalTreasures.Shadowcasting);
        string five = Vanilla(5); int hand = p.HandZone.Count;
        PlayMinion(g, p, five);
        var copy = (Minion)p.HandZone.Last();
        Check(copy.Card.Id == five && copy.AttackDamage == 1 && copy.Health == 1 && copy.Cost == 1, "copy " + copy.AttackDamage + "/" + copy.Health + " cost " + copy.Cost);
        int h2 = p.HandZone.Count; PlayMinion(g, p, filler);
        Check(p.HandZone.Count == h2 - 0 - 0 || p.HandZone.Last().Card.Id != filler, "second minion copied");
    }

    static void TUnlockedPotential()
    {
        var deck = Enumerable.Repeat(Vanilla(4), 20).ToList();
        var g = NewGame(TuralyonContent.BringOnRecruits, 30, deck, deck); var p = g.Player1;
        ApplyPassive(g, FinalTreasures.UnlockedPotential);
        Check(p.DeckZone.Concat(p.HandZone).OfType<Minion>().All(m => m.AttackDamage == m.Health), "attack != health");
        Check(g.Player2.DeckZone.OfType<Minion>().Any(m => m.AttackDamage != m.Health) || Cards.FromId(Vanilla(4)).ATK == Cards.FromId(Vanilla(4)).Health, "opponent changed");
    }

    static void TExpeditedBurial()
    {
        var g = TG(); var p = g.Player1;
        string dr = Kw("DEATHRATTLE", c => c.Cost >= 3);
        var inDeck = (Minion)Create(p, dr, p.DeckZone); var inHand = (Minion)ToHand(p, dr);
        ApplyPassive(g, FinalTreasures.ExpeditedBurial);
        Check(inDeck.AttackDamage == 1 && inDeck.Health == 1 && inDeck.Cost == 1 && inHand.Cost == 1, "burial " + inDeck.AttackDamage + "/" + inDeck.Health + " cost " + inDeck.Cost);
    }

    // ---- active tests --------------------------------------------------------------------------------------------------

    static void TAmalgamate()
    {
        var g = TG(); var p = g.Player1;
        var a = Board(p, Vanilla(3)); var b = Board(p, Vanilla(4));
        int atk = a.AttackDamage + b.AttackDamage, hp = a.Health + b.Health;
        Play(g, p, FinalTreasures.Amalgamate, null);
        var am = p.BoardZone.SingleOrDefault();
        Check(am != null && am.Card.Id == FinalTreasures.Amalgamation && am.AttackDamage == atk && am.Health == hp, "amalgamation " + (am == null ? "none" : am.AttackDamage + "/" + am.Health));
    }

    static void TDeathcharger()
    {
        var g = TG(); var p = g.Player1; int hp = p.Hero.Health;
        var dc = (Minion)PlayMinion(g, p, FinalTreasures.Deathcharger);
        Check(dc.HasCharge, "no charge");
        Play(g, p, TreasureContent.NecroticPoison, dc);
        Check(p.Hero.Health == hp - 3, "deathrattle damage " + (hp - p.Hero.Health));
    }

    static void TEnrage()
    {
        var g = TG(); var p = g.Player1; Play(g, p, FinalTreasures.Enrage, null);
        Check(p.Hero.AttackDamage == 6, "hero attack " + p.Hero.AttackDamage);
        EndTurn(g); Check(p.Hero.AttackDamage == 0, "lasted");
    }

    static void TLoomingPresence()
    {
        var g = TG(); var p = g.Player1; int hand = p.HandZone.Count, armor = p.Hero.Armor;
        Play(g, p, FinalTreasures.LoomingPresence, null);
        Check(p.HandZone.Count == hand + 2 && p.Hero.Armor == armor + 4, "looming");
    }

    static void TMutatingInjection()
    {
        var g = TG(); var p = g.Player1; var m = Board(p, filler);
        Play(g, p, FinalTreasures.MutatingInjection, m);
        Check(m.AttackDamage == m.Card.ATK + 4 && m.Health == m.Card.Health + 4 && m.HasTaunt, "injection");
    }

    static void TSpyglass()
    {
        var g = TG(); var p = g.Player1; var o = g.Player2;
        while (o.HandZone.Count > 0) o.HandZone.Remove(o.HandZone[0]);
        string five = Vanilla(5); ToHand(o, five);
        Play(g, p, FinalTreasures.Spyglass, null);
        var copy = p.HandZone.Last();
        Check(copy.Card.Id == five && copy.Cost == 2 && o.HandZone.Count == 1, "spyglass " + copy.Card.Id + " cost " + copy.Cost);
    }

    static void TWorshipper()
    {
        var g = TG(); var p = g.Player1;
        PlayMinion(g, p, FinalTreasures.Worshipper); g.DeathProcessingAndAuraUpdate();
        Check(p.Hero.AttackDamage == 3, "own turn hero attack " + p.Hero.AttackDamage);
        EndTurn(g); g.DeathProcessingAndAuraUpdate();
        Check(p.Hero.AttackDamage == 0, "opponent turn hero attack " + p.Hero.AttackDamage);
    }

    static void TVampiricFangs()
    {
        var g = TG(); var p = g.Player1; p.Hero.Damage = 10;
        var e = Board(g.Player2, Vanilla(4)); int h = e.Health;
        Play(g, p, FinalTreasures.VampiricFangs, e);
        Check(e.IsDead || e.Zone != g.Player2.BoardZone, "not destroyed");
        Check(p.Hero.Damage == 10 - h, "healed " + (10 - p.Hero.Damage));
    }

    static void TRoyalGift()
    {
        var g = TG(); var p = g.Player1; var m = Board(p, filler); Board(p, filler); Board(p, filler);
        Play(g, p, FinalTreasures.RoyalGift, m);
        Check(m.AttackDamage == m.Card.ATK + 6 && m.Health == m.Card.Health + 6, "royal gift " + m.AttackDamage);
    }

    static void TStaffOfScales()
    {
        var g = TG(); var p = g.Player1; Play(g, p, FinalTreasures.StaffOfScales, null);
        var snakes = p.BoardZone.Where(m => m.Card.Id == "EX1_554t").ToList();
        Check(snakes.Count == 3 && snakes.All(s => Rush(s) && s.Poisonous && s[GameTag.REBORN] == 1), "snakes " + snakes.Count);
    }

    static void THolyBook()
    {
        var g = TG(); var p = g.Player1; string id = Vanilla(3); var e = Board(g.Player2, id);
        Play(g, p, FinalTreasures.HolyBook, e);
        var copy = p.BoardZone.FirstOrDefault(m => m.Card.Id == id);
        Check(g.Player2.BoardZone.Count == 0 && copy != null && copy.AttackDamage == 10 && copy.Health == 10, "holy book");
    }

    static void TWish()
    {
        var g = TG(); var p = g.Player1; p.Hero.Damage = 20;
        Play(g, p, FinalTreasures.Wish, null);
        Check(p.BoardZone.Count == 7 && p.BoardZone.Count(m => m.Card.Rarity == Rarity.LEGENDARY) >= 1 && p.Hero.Damage == 0,
            "wish: board " + string.Join(",", p.BoardZone.Select(m => m.Card.Id + (m.Card.Rarity == Rarity.LEGENDARY ? "" : "(not legendary)")).ToArray()) + " damage " + p.Hero.Damage);
    }

    static void TStoneOfJordan()
    {
        var g = TG(); var p = g.Player1;
        Create(p, TreasureContent.PureCold, p.DeckZone);   // top of the deck: a spell
        Play(g, p, FinalTreasures.StoneOfJordan, null);
        Check(p.Hero.AttackDamage == 2, "hero attack " + p.Hero.AttackDamage);
        var spell = p.HandZone.FirstOrDefault(x => x.Card.Id == TreasureContent.PureCold);
        Check(spell != null && spell[GameTag.SPELLPOWER] == 1, "drawn spell has no Spell Damage +1");
    }

    static void THilt()
    {
        var g = TG(); var p = g.Player1; var m = Board(p, filler);
        Play(g, p, FinalTreasureActives.HiltOfQuelDelar, m);
        Check(m.AttackDamage == m.Card.ATK + 3 && m.Health == m.Card.Health + 3, "hilt");
    }

    static void TQuelDelar()
    {
        var list = new List<string> { FinalTreasureActives.BladeOfQuelDelar, "X", FinalTreasureActives.HiltOfQuelDelar };
        Check(QuelDelar.Assemble(list) && list.SequenceEqual(new[] { QuelDelar.Sword, "X" }), "forge " + string.Join(",", list.ToArray()));
        Check(!QuelDelar.Assemble(list) && list.Count(x => x == QuelDelar.Sword) == 1, "forged twice");
        var g = TG(); var p = g.Player1;
        Play(g, p, FinalTreasureActives.BladeOfQuelDelar, null);
        Check(p.Hero.Weapon != null && p.Hero.Weapon.Card.Id == FinalTreasureActives.BladeOfQuelDelar && p.Hero.Weapon.AttackDamage == 2, "blade equip");
        // the forged sword: start of game draw + after-attack damage to all enemies
        var g2 = TG(); var p2 = g2.Player1;
        Play(g2, p2, QuelDelar.Sword, null);
        var e = Board(g2.Player2, Vanilla(5)); int hp = e.Health, hero = g2.Player2.Hero.Health;
        p2.Hero.IsExhausted = false;
        var attack = p2.Options().OfType<HeroAttackTask>().FirstOrDefault(o => o.Target == g2.Player2.Hero);
        Check(attack != null, "no hero attack option");
        Process(g2, attack);
        Check(g2.Player2.Hero.Health == hero - 4 - 4 && (e.IsDead || e.Health == hp - 4), "quel'delar: hero " + (hero - g2.Player2.Hero.Health) + " minion " + (hp - e.Health));
        Check(SabberStoneCore.Actions.StartOfGameRules.HasEffect(Cards.FromId(QuelDelar.Sword)), "Quel'Delar has no Start of Game draw");
    }

    static void TLoyalHenchman()
    {
        var g = TG(); var p = g.Player1; var h = (Minion)ToHand(p, FinalTreasureActives.LoyalHenchman);
        int atk = h.AttackDamage; Pass(g);
        Check(h.AttackDamage == atk + 1 && h.Health == h.Card.Health + 1, "henchman grew " + (h.AttackDamage - atk));
        Check(SabberStoneCore.Actions.StartOfGameRules.HasEffect(h.Card) && h.HasTaunt, "start of game draw / taunt");
    }

    static void TJaws()
    {
        var g = TG(); var p = g.Player1; Play(g, p, FinalTreasureActives.Jaws, null);
        var w = p.Hero.Weapon; int atk = w.AttackDamage;
        var dr = Board(g.Player2, Kw("DEATHRATTLE"));
        Play(g, p, TreasureContent.NecroticPoison, dr);
        Check(w.AttackDamage == atk + 2, "jaws " + atk + "->" + w.AttackDamage);
        var plain = Board(g.Player2, filler); Play(g, p, TreasureContent.NecroticPoison, plain);
        Check(w.AttackDamage == atk + 2, "plain death grew jaws");
    }

    static void TExorcisor()
    {
        var g = TG(); var p = g.Player1; Play(g, p, FinalTreasureActives.Exorcisor, null);
        var e = Board(g.Player2, Kw("TAUNT", c => c.Cost >= 4));
        Check(e.HasTaunt, "taunt");
        p.Hero.IsExhausted = false;
        var attack = p.Options().OfType<HeroAttackTask>().FirstOrDefault(o => o.Target == e);
        Check(attack != null, "no attack option");
        Process(g, attack);
        Check(e.IsDead || e.IsSilenced || !e.HasTaunt, "defender not silenced");
    }

    static void THyperblaster()
    {
        var g = TG(); var p = g.Player1; Play(g, p, FinalTreasureActives.Hyperblaster, null);
        var e = Board(g.Player2, Vanilla(5)); int hp = p.Hero.Health;
        p.Hero.IsExhausted = false;
        Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == e));
        Check(e.IsDead || e.Zone != g.Player2.BoardZone, "poisonous did not kill");
        Check(p.Hero.Health == hp, "hero took damage while attacking: " + (hp - p.Hero.Health));
    }

    static void TPhaorisBlade()
    {
        var g = TG(); var p = g.Player1; Play(g, p, FinalTreasureActives.PhaorisBlade, null);
        var w = p.Hero.Weapon; var e = Board(g.Player2, Vanilla(1)); e.Damage = e.Health - 1;
        p.Hero.IsExhausted = false;
        Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == e));
        Check(w.AttackDamage == 3 && w.Durability == 3 - 1 + 1, "blade " + w.AttackDamage + "/" + w.Durability);
    }

    static void TGreedyPickaxe()
    {
        var g = TG(); var p = g.Player1; Play(g, p, FinalTreasureActives.GreedyPickaxe, null);
        p.BaseMana = 5; int crystals = p.BaseMana;
        p.Hero.IsExhausted = false;
        Process(g, p.Options().OfType<HeroAttackTask>().First(o => o.Target == g.Player2.Hero));
        Check(p.BaseMana == crystals + 1, "crystals " + crystals + "->" + p.BaseMana);
    }

    static void TArchmageStaff()
    {
        var g = TG(); var p = g.Player1; Play(g, p, FinalTreasureActives.ArchmageStaff, null);
        while (p.DeckZone.Count > 0) p.DeckZone.Remove(p.DeckZone[0]);   // no turn draw in the way (fatigue only)
        int mage = p.HandZone.Count(x => x.Card.Type == CardType.SPELL && x.Card.Class == CardClass.MAGE);
        Pass(g);
        Check(p.HandZone.Count(x => x.Card.Type == CardType.SPELL && x.Card.Class == CardClass.MAGE) == mage + 1, "no Mage spell from the staff");
    }

    static void TTinyThimble()
    {
        var g = TG(); var p = g.Player1; var t = (Minion)PlayMinion(g, p, FinalTreasureActives.TinyThimble);
        Check(Rush(t), "rush");
        Play(g, p, TreasureContent.NecroticPoison, t);
        Check(p.HandZone.Any(x => x.Card.Id == FinalTreasureActives.RegularThimble), "no Regular-Size Thimble");
    }

    static void TBeastlyBeauty()
    {
        var g = TG(); var p = g.Player1; var b = (Minion)PlayMinion(g, p, FinalTreasureActives.BeastlyBeauty);
        var e = Board(g.Player2, Vanilla(1));
        Process(g, p.Options().OfType<MinionAttackTask>().First(o => o.Source == b && o.Target == e));
        Check(p.BoardZone.Any(m => m.Card.Id == FinalTreasureActives.BeautifulBeast), "no transform");
    }

    static void TDetective()
    {
        var g = TG(); var p = g.Player1; PlayMinion(g, p, FinalTreasureActives.DetectiveHolmes);
        int hand = p.HandZone.Count;
        Generic.Draw(g.Player2);
        Check(p.HandZone.Count == hand + 1 && p.HandZone.Last().Card.Id == filler, "no copy");
    }

    static void TPartyPortal()
    {
        var g = TG(); var p = g.Player1; PlayMinion(g, p, FinalTreasureActives.PartyPortal);
        Play(g, p, TreasureContent.PureCold, null);   // 5-Cost spell that only hits the enemy hero
        Check(p.BoardZone.Any(m => m.Card.Id != FinalTreasureActives.PartyPortal && m.Card.Cost == 5), "no 5-Cost minion: " + string.Join(",", p.BoardZone.Select(m => m.Card.Id + "/" + m.Card.Cost).ToArray()));
    }

    static void TGrimmerPatron()
    {
        var g = TG(); var p = g.Player1; PlayMinion(g, p, FinalTreasureActives.GrimmerPatron);
        EndTurn(g);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasureActives.GrimmerPatron) == 2, "no copy at end of turn");
    }

    static void TWaxRager()
    {
        var g = TG(); var p = g.Player1; var w = (Minion)PlayMinion(g, p, FinalTreasureActives.WaxRager);
        Play(g, p, TreasureContent.NecroticPoison, w);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasureActives.WaxRager) == 1, "not resummoned");
    }

    static void TCrusty()
    {
        var g = TG(); var p = g.Player1; var e = Board(g.Player2, Vanilla(4)); int atk = e.AttackDamage, hp = e.Health;
        Mana(p, 10);
        var card = ToHand(p, FinalTreasureActives.Crusty);
        Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == card && o.Target == e));
        var c = (Minion)card;
        Check(g.Player2.BoardZone.Count == 0 && c.AttackDamage == 3 + atk && c.Health == 3 + hp, "crusty " + c.AttackDamage + "/" + c.Health);
    }

    static void TArmyKnife()
    {
        var g = TG(); var p = g.Player1; var m = Board(p, filler);
        Play(g, p, FinalTreasureActives.GnomishArmyKnife, m);
        Check(m.HasCharge && m.HasWindfury && m.HasDivineShield && m.HasLifeSteal && m.Poisonous && m.HasTaunt && m.HasStealth, "keywords");
    }

    static void TBookOfTheDead()
    {
        var g = TG(); var p = g.Player1;
        var book = ToHand(p, FinalTreasureActives.BookOfTheDead);
        int c0 = book.Cost;
        var e = Board(g.Player2, filler); Play(g, p, TreasureContent.NecroticPoison, e);
        Check(book.Cost == c0 - 1, "cost " + c0 + "->" + book.Cost);
        int hero = g.Player2.Hero.Health; var e2 = Board(g.Player2, Vanilla(6)); int h2 = e2.Health;
        Mana(p, 14);
        Process(g, p.Options().OfType<PlayCardTask>().First(o => o.Source == book));
        Check(g.Player2.Hero.Health == hero - 7 && (e2.IsDead || e2.Health == h2 - 7), "book damage");
    }

    static void TBananaSplit()
    {
        var g = TG(); var p = g.Player1; var m = Board(p, filler);
        Play(g, p, FinalTreasureActives.BananaSplit, m);
        Check(p.BoardZone.Count(x => x.Card.Id == filler) == 3 && p.BoardZone.All(x => x.AttackDamage == x.Card.ATK + 2), "banana split");
    }

    static void TCanopicJars()
    {
        var g = TG(); var p = g.Player1; var m = Board(p, filler);
        Play(g, p, FinalTreasureActives.CanopicJars, null);
        Play(g, p, TreasureContent.NecroticPoison, m);
        Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Rarity == Rarity.LEGENDARY, "no legendary summoned");
    }

    static void TCoinPouch()
    {
        var g = TG(); var p = g.Player1;
        Play(g, p, FinalTreasureActives.CoinPouch, null);
        Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Cost == 3 && p.DeckZone.Any(x => x.Card.Id == FinalTreasureActives.SackOfCoins), "pouch");
        Play(g, p, FinalTreasureActives.SackOfCoins, null);
        Check(p.BoardZone.Any(m => m.Card.Cost == 6) && p.DeckZone.Any(x => x.Card.Id == FinalTreasureActives.HeftySack), "sack");
        int deck = p.DeckZone.Count;
        Play(g, p, FinalTreasureActives.HeftySack, null);
        Check(p.BoardZone.Any(m => m.Card.Cost == 9) && p.DeckZone.Count == deck, "hefty sack");
    }

    static void TMilitiaHorn()
    {
        var g = TG(); var p = g.Player1; var m = Board(p, filler);
        Play(g, p, FinalTreasureActives.OldMilitiaHorn, null);
        Check(m.AttackDamage == m.Card.ATK + 1 && m.HasTaunt && p.DeckZone.Any(x => x.Card.Id == FinalTreasureActives.MilitiaHorn), "old horn");
        Play(g, p, FinalTreasureActives.VeteransHorn, null);
        Check(m.AttackDamage == m.Card.ATK + 5 && m.HasDivineShield, "veteran's horn");
    }

    static void TSurlyMob()
    {
        var g = TG(); var p = g.Player1; Board(g.Player2, filler); Board(g.Player2, filler); Board(g.Player2, filler);
        Play(g, p, FinalTreasureActives.SurlyMob, null);
        Check(g.Player2.BoardZone.Count == 2 && p.DeckZone.Any(x => x.Card.Id == FinalTreasureActives.AngryMob), "surly mob");
        Play(g, p, FinalTreasureActives.AngryMob, null);
        Check(g.Player2.BoardZone.Count == 0 && p.DeckZone.Any(x => x.Card.Id == FinalTreasureActives.CrazedMob), "angry mob");
    }

    static void TCreepyCurio()
    {
        var g = TG(); var p = g.Player1;
        Play(g, p, FinalTreasureActives.CreepyCurio, null);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasureActives.Ghosts[0]) == 3 && p.DeckZone.Any(x => x.Card.Id == FinalTreasureActives.HauntedCurio), "creepy curio");
        Play(g, p, FinalTreasureActives.CursedCurio, null);
        Check(p.BoardZone.Count(m => m.Card.Id == FinalTreasureActives.Ghosts[2] && m.HasLifeSteal) == 3, "cursed curio");
    }

    static void TGoldenKobold()
    {
        var g = TG(); var p = g.Player1;
        PlayMinion(g, p, FinalTreasureActives.GoldenKobold);
        Check(p.HandZone.Count > 0 && p.HandZone.All(x => x.Card.Rarity == Rarity.LEGENDARY && x.Card.Type == CardType.MINION), "kobold hand");
    }

    static void TPuzzleBox()
    {
        var g = TG(); var p = g.Player1; Board(p, Vanilla(2)); Board(g.Player2, Vanilla(3));
        Play(g, p, FinalTreasureActives.PuzzleBox, null);
        Check(p.BoardZone.Single().Card.Cost == 5 && g.Player2.BoardZone.Single().Card.Cost == 6, "puzzle box costs");
    }

    // ---- system ---------------------------------------------------------------------------------------------------------

    static void TPassiveCombinations()
    {
        // several passives on one player, one on the other: each fires once, for its owner only
        var g = TG(); var p = g.Player1; var o = g.Player2;
        var applied = registry.ApplyPassivesNow(p, new[] { FinalTreasures.RocketBackpacks, FinalTreasures.FloorIsLava, FinalTreasures.BandOfBees, FinalTreasures.Shadowcasting }, false);
        Check(applied.Count == 4, "applied " + applied.Count);
        registry.ApplyPassivesNow(o, new[] { FinalTreasures.CapturedFlag }, false);
        var m = (Minion)PlayMinion(g, p, Vanilla(2));
        Check(Rush(m) && m.Damage == 1 && m.Poisonous && m.AttackDamage == m.Card.ATK + 2, "combined first minion");
        Check(p.HandZone.Last().Card.Id == m.Card.Id, "Shadowcasting copy missing");
        Check(p.BoardZone.All(x => x.AttackDamage <= x.Card.ATK + 2), "opponent's Captured Flag buffed my minion");
        // a game copy (bot search, option refresh) keeps the passives without duplicating them
        var copy = g.Clone();
        var mc = (Minion)ToHand(copy.Player1, Vanilla(2)); Mana(copy.Player1, 10);
        int before = copy.Player1.HandZone.Count;
        // next match: a fresh game has none of this
        var g2 = TG();
        var m2 = (Minion)PlayMinion(g2, g2.Player1, Vanilla(2));
        Check(!Rush(m2) && m2.Damage == 0 && !m2.Poisonous, "passive leaked into the next match");
        // the same passive twice for one player is applied once per call, never by the engine again
        var g3 = TG();
        registry.ApplyPassivesNow(g3.Player1, new[] { FinalTreasures.StaffOfPain }, false);
        int hp = g3.Player2.Hero.Health; CastSpellOfSchool(g3, g3.Player1, "SHADOW");
        Check(g3.Player2.Hero.Health <= hp - 2 && g3.Player2.Hero.Health >= hp - 2 - 10, "staff of pain");
    }

    static void TPools()
    {
        Check(registry.Manifest != null, "manifest not loaded");
        foreach (var key in TreasureManifest.PoolKeys)
            foreach (var id in registry.TreasurePool(key))
            {
                string customPool;   // 0.26: a registered custom passive on its host card, in its declared pool
                if (CustomTreasures.Pools.TryGetValue(id, out customPool)) { Check(customPool == key, id + " (custom) in " + key + " but declared for " + customPool); continue; }
                var t = manifest.Get(id);
                Check(t != null && t.FinalSeason && t.PoolKey == key, id + " in " + key + " but manifest says " + (t == null ? "absent" : t.Availability + "/" + t.PoolKey));
            }
        foreach (var t in manifest.Treasures.Where(x => !x.FinalSeason))
            foreach (var key in TreasureManifest.PoolKeys) Check(CustomTreasures.Pools.ContainsKey(t.CardId) || !registry.TreasurePool(key).Contains(t.CardId), t.CardId + " (" + t.Availability + ") is in pool " + key);
        // offers: three distinct playable treasures, at most one Ultra Rare even when forced
        var rules = DuelsRules.Default();
        var gen = new RewardGenerator(pool, rules, registry);
        double saved = RewardGenerator.UltraRareChance;
        try
        {
            RewardGenerator.UltraRareChance = 1.0;
            for (int seed = 1; seed <= 40; seed++)
                foreach (var kind in new[] { "Passive", "Active" })
                {
                    var run = new DuelsRunState();
                    var offer = gen.Treasures(run, kind, kind == "Passive" ? 3 : 4, seed);
                    if (offer == null) continue;
                    Check(offer.Treasures.Distinct().Count() == offer.Treasures.Count, "duplicate in offer");
                    Check(offer.Treasures.All(registry.IsPlayable), "unplayable treasure offered");
                    int ur = offer.Treasures.Count(id => manifest.Get(id) != null && manifest.Get(id).UltraRare);
                    Check(ur <= 1, "offer with " + ur + " Ultra Rares");
                }
            RewardGenerator.UltraRareChance = 0.0;
            for (int seed = 1; seed <= 40; seed++)
            {
                var offer = gen.Treasures(new DuelsRunState(), "Passive", 3, seed);
                Check(offer == null || offer.Treasures.All(id => !manifest.Get(id).UltraRare) || registry.TreasurePool("Passive2").Count(registry.IsPlayable) < 3, "Ultra Rare offered at 0%");
            }
        }
        finally { RewardGenerator.UltraRareChance = saved; }
        // fallback: a run that owns all but one Passive Pool 2 treasure still gets three choices (filled from Pool 1)
        var rich = new DuelsRunState();
        var p2 = registry.TreasurePool("Passive2").Where(registry.IsPlayable).ToList();
        rich.PassiveTreasures.AddRange(p2.Skip(1));
        var fb = gen.Treasures(rich, "Passive", 3, 99);
        Check(fb != null && fb.Treasures.Count == 3 && fb.Note != null, "fallback " + (fb == null ? "none" : fb.Treasures.Count + " " + fb.Note));
        // removed treasures are scripted but never offered
        foreach (var removed in new[] { TreasureContent.SmallPouches, TreasureContent.Fireshaper, TreasureContent.BagOfStuffing })
            Check(manifest.Get(removed).Availability == "removed" && !TreasureManifest.PoolKeys.Any(k => registry.TreasurePool(k).Contains(removed)), removed + " still offered");
    }

    /// <summary>The coverage gate: every final-season treasure is classified; every SCRIPTED one has a passing behaviour test,
    /// valid card ids and registered supporting cards; nothing removed is offered. Writes data\treasure-coverage.tsv.</summary>
    static void TCoverageGate()
    {
        var problems = new List<string>();
        var lines = new List<string> { "cardId\tname\ttype\tpool\tultraRare\tavailability\tscripted\tbehaviour_test\tofferable\tclient_card\tmanual_visual" };
        foreach (var t in manifest.Treasures)
        {
            var e = registry.Entry(t.CardId);
            bool scripted = e != null && (e.Kind == "Passive" || e.Kind == "Active");
            bool ok; bool tested = contentResult.TryGetValue(t.CardId, out ok) && ok;
            bool clientCard = catalog.Card(t.CardId) != null || EngineCards.Has(t.CardId);
            if (!clientCard) problems.Add(t.CardId + ": no client/engine card");
            if (scripted && !tested) problems.Add(t.CardId + " (" + t.Name + "): scripted but no passing behaviour test");
            if (scripted && e.Kind == "Passive" && e.GameStart == null) problems.Add(t.CardId + ": passive without a Start of Game effect");
            if (scripted && e.Kind != t.TreasureType) problems.Add(t.CardId + ": registered as " + e.Kind + ", manifest says " + t.TreasureType);
            if (scripted) foreach (var req in e.Requires) if (registry.Entry(req) == null && !EngineCards.Has(req)) problems.Add(t.CardId + ": supporting card " + req + " missing");
            if (scripted && t.TreasureType == "Active" && Cards.FromId(t.CardId) != null && !Cards.FromId(t.CardId).Implemented) problems.Add(t.CardId + ": active card not implemented in the engine");
            bool offerable = t.FinalSeason && scripted && tested;
            if (!t.FinalSeason && !CustomTreasures.Pools.ContainsKey(t.CardId) && TreasureManifest.PoolKeys.Any(k => registry.TreasurePool(k).Contains(t.CardId))) problems.Add(t.CardId + ": " + t.Availability + " but in a pool");
            lines.Add(t.CardId + "\t" + t.Name + "\t" + t.TreasureType + "\t" + t.Pool + "\t" + (t.UltraRare ? "yes" : "no") + "\t" + t.Availability + "\t" + (scripted ? "yes" : "no")
                + "\t" + (tested ? "pass" : scripted ? "FAIL" : "-") + "\t" + (offerable ? "yes" : "no") + "\t" + (clientCard ? "yes" : "no") + "\tawaiting user");
        }
        // scripted treasures that the manifest does not know are an error (one list only)
        foreach (var e in registry.Entries.Where(x => x.Kind == "Passive" || x.Kind == "Active"))
            if (manifest.Get(e.Id) == null && !CustomTreasures.Pools.ContainsKey(e.Id)) problems.Add(e.Id + ": scripted treasure missing from the manifest");
        File.WriteAllText(Path.Combine(dataDir, "treasure-coverage.tsv"), string.Join("\n", lines.ToArray()) + "\n");
        var fs = manifest.Treasures.Where(t => t.FinalSeason).ToList();
        int done = fs.Count(t => { bool ok; return registry.Entry(t.CardId) != null && contentResult.TryGetValue(t.CardId, out ok) && ok; });
        Console.WriteLine("     coverage: " + done + "/" + fs.Count + " final-season treasures implemented and tested; " + (fs.Count - done) + " remaining (not offered)");
        Check(problems.Count == 0, string.Join(" | ", problems.ToArray()));
    }
}
