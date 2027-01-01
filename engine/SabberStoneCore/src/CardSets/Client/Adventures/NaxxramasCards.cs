using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Auras;
using SabberStoneCore.Conditions;
using SabberStoneCore.Enchants;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.src.Loader;
using SabberStoneCore.Tasks;
using SabberStoneCore.Tasks.SimpleTasks;
using SabberStoneCore.Triggers;
using SabberStoneCore.CardSets.Client.Adventures.SharedAdventure;
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // Curse of Naxxramas (July 2014, adventure 3): the fifteen bosses' heroes, Hero Powers and own cards, Normal and Heroic.
    // Written from the cards' own text and the public wiki (https://hearthstone.wiki.gg/wiki/Curse_of_Naxxramas).
    // Starting boards, weapons and hands are in data/legacy/naxxramas-v1.json.
    // "DOUBT" marks a rule the card text and the wiki do not settle.
    public static class NaxxramasCards
    {
        private const string Skeleton = "NAX4_03", SkeletonHeroic = "NAX4_03H", Understudy = "NAX7_02", Champion = "NAX14_03",
            Bigglesworth = "NAX15_05", Runeblade = "NAX7_04", RunebladeHeroic = "NAX7_04H", HorseBlade = "NAX9_05", HorseBladeHeroic = "NAX9_05H";
        private const string Alexstrasza = "EX1_561", Doomsayer = "NEW1_021", Equality = "EX1_619",
            AnimalCompanion = "NEW1_031", CallOfTheWild = "OG_211", Huffer = "NEW1_034";
        private static readonly string[] Horsemen = { "NAX9_02", "NAX9_02H", "NAX9_03", "NAX9_03H", "NAX9_04", "NAX9_04H" };

        internal static void Apply(Action<string, Action<Card>> register)
        {
            var cards = new Dictionary<string, CardDef>();
            foreach (string id in Plain) cards.Add(id, new CardDef(new Power()));
            Shared(cards);
            ArachnidQuarter(cards);
            PlagueQuarter(cards);
            MilitaryQuarter(cards);
            ConstructQuarter(cards);
            FrostwyrmLair(cards);
            foreach (var entry in cards) register(entry.Key, card => Configure(card, entry.Value));
        }

        // Heroes without a rule of their own, and minions whose whole text is in their tags.
        private static readonly string[] Plain = {
            "NAX1_01", "NAX1h_01", "NAX1_03", "NAX1h_03", "NAX2_01", "NAX2_01H", "NAX3_01", "NAX3_01H", "NAX4_01", "NAX4_01H",
            Skeleton, SkeletonHeroic, "NAX5_01", "NAX5_01H", "NAX6_01", "NAX6_01H", "NAX7_01", "NAX7_01H", Understudy,
            "NAX8_01", "NAX8_01H", "NAX9_01", "NAX9_01H", "NAX11_01", "NAX11_01H", "NAX11_03", "NAX12_01", "NAX12_01H",
            "NAX13_01", "NAX13_01H", "NAX13_04H", "NAX13_05H", "NAX14_01", "NAX14_01H", "NAX15_01", "NAX15_01H",
            "NAX15_03n", "NAX15_03t",
        };

        // Cards several bosses use. Necroknight: Deathrattle: Destroy the minions next to this one as well. Skeletal Smith:
        // Deathrattle: Destroy your opponent's weapon.
        private static void Shared(IDictionary<string, CardDef> cards)
        {
            cards.Add("NAXM_001", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion knight) || knight.LastBoardPosition < 0) return;
                    int at = knight.LastBoardPosition;
                    // untouchable-ok: neighbours are by board position; Untouchable ones are skipped.
                    var board = c.BoardZone;
                    foreach (Minion m in board.Interactable.Where(m => !m.IsDead && (m.ZonePosition == at - 1 || m.ZonePosition == at)).ToList())
                    {
                        DeathContextRules.RecordDestroy(m, s);
                        m.Destroy();
                    }
                })
            }));
            cards.Add("NAXM_002", new CardDef(new Power { DeathrattleTask = new DestroyTask(EntityType.OP_WEAPON) }));
        }

        // ================================================================ The Arachnid Quarter: Anub'Rekhan, Faerlina, Maexxna
        private static void ArachnidQuarter(IDictionary<string, CardDef> cards)
        {
            // Skitter (2): Summon a 3/1 (heroic 4/4) Nerubian.
            cards.Add("NAX1_04", SummonPower("NAX1_03"));
            cards.Add("NAX1h_04", SummonPower("NAX1h_03"));
            // Locust Swarm (7): Deal 3 damage to all enemy minions. Restore 3 Health to your hero.
            cards.Add("NAX1_05", new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(new DamageTask(3, EntityType.OP_MINIONS, true), new HealTask(3, EntityType.HERO))
            }));

            // Rain of Fire (2, heroic 1): Fire a missile for each card in your opponent's hand. A missile deals 1 damage to a random
            // enemy that is still alive; Spell Damage does not add missiles.
            // DOUBT: a missile is 1 damage and they are fired one at a time, so none is spent on the dead.
            foreach (string id in new[] { "NAX2_03", "NAX2_03H" })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        for (int missiles = c.Opponent.HandZone.Count; missiles > 0; missiles--)
                        {
                            var alive = LivingEnemies(c);
                            if (alive.Count == 0) return;
                            g.OnRandomHappened(true);
                            new DamageTask(1, EntityType.TARGET).Process(g, c, s, (IPlayable)alive[g.Random.Next(alive.Count)]);
                        }
                    })
                }));
            // Worshipper: Your hero has +1 (heroic +3) Attack on your turn.
            cards.Add("NAX2_05", Worshipper("NAX2_05e"));
            cards.Add("NAX2_05H", Worshipper("NAX2_05He"));
            cards.Add("NAX2_05e", Enchantment(Effects.Attack_N(1)));
            cards.Add("NAX2_05He", Enchantment(Effects.Attack_N(3)));

            // Web Wrap (3; heroic 0, two minions): Return a random enemy minion to your opponent's hand. It can be used on an empty
            // board, as the wiki says Maexxna does.
            foreach ((string id, int count) in new[] { ("NAX3_02", 1), ("NAX3_02H", 2) })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pool = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToList();
                        var picked = Pick(g, pool, count);
                        if (picked.Count > 0) g.OnRandomHappened(true);
                        foreach (Minion m in picked) new ReturnHandTask(EntityType.TARGET).Process(g, c, s, m);
                    })
                }));
            // Necrotic Poison (2): Destroy a minion.
            cards.Add("NAX3_03", DestroyMinion());
        }

        // ================================================================ The Plague Quarter: Noth, Heigan, Loatheb
        private static void PlagueQuarter(IDictionary<string, CardDef> cards)
        {
            // Raise Dead (Passive): Whenever an enemy dies, raise a 1/1 (heroic 5/5) Skeleton. An enemy is an enemy minion.
            foreach ((string id, string skeleton) in new[] { ("NAX4_04", Skeleton), ("NAX4_04H", SkeletonHeroic) })
                cards.Add(id, new CardDef(new Power
                {
                    Trigger = new Trigger(TriggerType.DEATH)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.OP_MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) => Summon(g, c, Cards.FromId(skeleton), s))
                    }
                }) { Configure = AdventureHeroPowers.Configure });
            // Plague (6): Destroy all non-Skeleton minions.
            cards.Add("NAX4_05", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Minion m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable)
                        .Where(m => !m.IsDead && !Is(m, Skeleton) && !Is(m, SkeletonHeroic)).ToList())
                    {
                        DeathContextRules.RecordDestroy(m, s);
                        m.Destroy();
                    }
                })
            }));

            // Eruption (1, heroic 0): Deal 2 (heroic 3) damage to the left-most enemy minion. DOUBT: it can't be used with no enemy
            // minion (the wiki only says it then has no effect).
            foreach ((string id, int damage) in new[] { ("NAX5_02", 2), ("NAX5_02H", 3) })
                cards.Add(id, new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_MINIMUM_ENEMY_MINIONS, 1 } }, new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var first = c.Opponent.BoardZone.Interactable.FirstOrDefault(m => !m.IsDead);
                        if (first != null) new DamageTask(damage, EntityType.TARGET).Process(g, c, s, first);
                    })
                }));
            // Mindpocalypse (2): Both players draw 2 cards and gain a Mana Crystal. DOUBT: a full crystal, not an empty one.
            cards.Add("NAX5_03", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Controller player in new[] { c, c.Opponent })
                    {
                        Generic.Draw(player);
                        Generic.Draw(player);
                        Generic.ChangeManaCrystal(player, 1, false);
                    }
                })
            }));

            // Necrotic Aura (2, heroic 0): Deal 3 damage to the enemy hero. Heroic Loatheb also forbids Alexstrasza.
            cards.Add("NAX6_02", new CardDef(new Power { PowerTask = new DamageTask(3, EntityType.OP_HERO) }));
            cards.Add("NAX6_02H", new CardDef(new Power
            {
                PowerTask = new DamageTask(3, EntityType.OP_HERO),
                Trigger = Forbid(Alexstrasza)
            }) { Configure = AdventureHeroPowers.Configure });
            // Deathbloom (4): Deal 5 damage to a minion. Summon a Spore.
            cards.Add("NAX6_03", new CardDef(TargetMinion, new Power
            {
                PowerTask = ComplexTask.Create(new DamageTask(5, EntityType.TARGET, true), new SummonTask("NAX6_03t"))
            }));
            // Sporeburst (1): Deal 1 damage to all enemy minions. Summon a Spore.
            cards.Add("NAX6_04", new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(new DamageTask(1, EntityType.OP_MINIONS, true), new SummonTask("NAX6_03t"))
            }));
            // Spore: Deathrattle: Give all enemy minions +8 Attack.
            cards.Add("NAX6_03t", new CardDef(new Power { DeathrattleTask = new AddEnchantmentTask("NAX6_03te", EntityType.OP_MINIONS) }));
            cards.Add("NAX6_03te", Enchantment(Effects.Attack_N(8)));
        }

        // ================================================================ The Military Quarter: Razuvious, Gothik, The Four Horsemen
        private static void MilitaryQuarter(IDictionary<string, CardDef> cards)
        {
            // Unbalancing Strike (2, heroic 1): Deal 3 (heroic 4) damage.
            foreach ((string id, int damage) in new[] { ("NAX7_03", 3), ("NAX7_03H", 4) })
                cards.Add(id, new CardDef(TargetAny, new Power { PowerTask = new DamageTask(damage, EntityType.TARGET) }));
            // Massive Runeblade: Deals double damage to heroes. (CombatDamageToHero below, read by the damage rules.)
            cards.Add(Runeblade, new CardDef(new Power()));
            cards.Add(RunebladeHeroic, new CardDef(new Power()));
            // Mind Control Crystal (1): Activate the Crystal to control the Understudies! The player starts with it. DOUBT: control
            // lasts for good, and it takes every enemy Understudy.
            cards.Add("NAX7_05", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Minion m in c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && Is(m, Understudy)).ToList())
                        if (!c.BoardZone.IsFull) new ControlTask(EntityType.TARGET).Process(g, c, s, m);
                })
            }));

            // Harvest (2): Draw a card. Heroic (1): Draw a card. Gain a Mana Crystal.
            cards.Add("NAX8_02", new CardDef(new Power { PowerTask = new DrawTask() }));
            cards.Add("NAX8_02H", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Generic.Draw(c);
                    Generic.ChangeManaCrystal(c, 1, false);
                })
            }));
            // Unrelenting minions: Deathrattle: Summon a Spectral one for your opponent.
            foreach ((string id, string spectral) in new[] { ("NAX8_03", "NAX8_03t"), ("NAX8_04", "NAX8_04t"), ("NAX8_05", "NAX8_05t") })
            {
                cards.Add(id, new CardDef(new Power { DeathrattleTask = new SummonOpTask(spectral) }));
                // Spectral minions: At the start of your turn, deal 1 damage to your hero.
                cards.Add(spectral, new CardDef(new Power
                {
                    Trigger = new Trigger(TriggerType.TURN_START) { SingleTask = new DamageTask(1, EntityType.HERO) }
                }));
            }

            // DOUBT: "a Runeblade is the first draw" is read as the top of his deck on turn 1, not a card of his opening hand.
            // Unholy Shadow (5): Draw 2 cards. The Horsemen's encounter forbids Doomsayer (destroyed as it is played) and Equality
            // (fails), and in Heroic a Runeblade is the first card Rivendare draws.
            cards.Add("NAX9_06", new CardDef(new Power
            {
                PowerTask = new EnqueueTask(2, new DrawTask()),
                Trigger = new MultiTrigger(
                    Forbid(Doomsayer),
                    new Trigger(TriggerType.CAST_SPELL)
                    {
                        TriggerSource = TriggerSource.ENEMY,
                        FastExecution = true,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if ((t ?? g.CurrentEventData?.EventSource) is Spell spell && Is(spell, Equality)) spell[GameTag.CANT_PLAY] = 1;
                        })
                    },
                    new Trigger(TriggerType.GAME_START)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if (c.Hero.Card.Id != "NAX9_01H") return;
                            var blade = c.DeckZone.FirstOrDefault(p => Is(p, HorseBladeHeroic));
                            if (blade != null) c.DeckZone.Add(c.DeckZone.Remove(blade));
                        })
                    })
            }) { Configure = AdventureHeroPowers.Configure });
            // The other three Horsemen: Your hero is Immune.
            foreach (string id in Horsemen) cards.Add(id, new CardDef(new Power { Aura = new Aura(AuraType.HERO, Effects.Immune) }));
            // Runeblade: Has +3 (heroic +6) Attack if the other Horsemen are dead.
            // DOUBT: a Horseman who was silenced or stolen is not dead; only leaving the board counts.
            foreach ((string id, int bonus) in new[] { (HorseBlade, 3), (HorseBladeHeroic, 6) })
                cards.Add(id, new CardDef(new Power
                {
                    Aura = new AdaptiveEffect(GameTag.ATK, EffectOperator.ADD, p => HorsemenLive(p.Game) ? 0 : bonus)
                }));
            // Mark of the Horsemen (5): Give your minions and your weapon +1/+1.
            cards.Add("NAX9_07", new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(
                    new AddEnchantmentTask("NAX9_07e", EntityType.MINIONS),
                    new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.Weapon is Weapon weapon)
                        {
                            Give(g, s, weapon, "NAX9_07e");
                            weapon[GameTag.DURABILITY] += 1;
                        }
                    }))
            }));
            cards.Add("NAX9_07e", Enchantment(Effects.AttackHealth_N(1)));
        }

        // ================================================================ The Construct Quarter: Patchwerk, Grobbulus, Gluth, Thaddius
        private static void ConstructQuarter(IDictionary<string, CardDef> cards)
        {
            // Patchwerk has no deck and draws nothing; he starts with his Hook (npcWeapon).
            // DOUBT: he always goes first (firstPlayer in the data), so that he never holds the Coin.
            foreach (string id in new[] { "NAX10_01", "NAX10_01H" })
                cards.Add(id, new CardDef(new Power()) { Configure = BossRules.MarkDrawsNothing });
            // Hook (3): Deathrattle: Put this weapon into your hand. The heroic one also has Windfury (in its tags).
            foreach (string id in new[] { "NAX10_02", "NAX10_02H" })
                cards.Add(id, new CardDef(new Power
                {
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) => AddToHand(c, Cards.FromId(id)))
                }));
            // Hateful Strike (4): Destroy a minion.
            cards.Add("NAX10_03", DestroyMinion());
            cards.Add("NAX10_03H", DestroyMinion());

            // Poison Cloud (2): Deal 1 damage to all minions. If any die, summon a slime. Heroic (0): 2 damage to all enemies.
            // DOUBT: one slime, however many die.
            cards.Add("NAX11_02", PoisonCloud(1, g => g.BoardZone.Interactable.Concat(g.Opponent.BoardZone.Interactable).Cast<ICharacter>()));
            cards.Add("NAX11_02H", PoisonCloud(2, g => new ICharacter[] { g.Opponent.Hero }.Concat(g.Opponent.BoardZone.Interactable)));
            // Mutating Injection (3): Give a minion +4/+4 and Taunt.
            cards.Add("NAX11_04", new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("NAX11_04e", EntityType.TARGET) }));
            cards.Add("NAX11_04e", Enchantment(Effects.Attack_N(4), Effects.Health_N(4), new Effect(GameTag.TAUNT, EffectOperator.SET, 1)));

            // Decimate (2): Change the Health of all minions to 1. Heroic (0): of enemy minions.
            cards.Add("NAX12_02", new CardDef(new Power { PowerTask = new AddEnchantmentTask("NAX12_02e", EntityType.ALLMINIONS) }));
            cards.Add("NAX12_02H", new CardDef(new Power { PowerTask = new AddEnchantmentTask("NAX12_02e", EntityType.OP_MINIONS) }));
            cards.Add("NAX12_02e", Enchantment(Effects.SetMaxHealth(1)));
            // Jaws: Whenever a minion with Deathrattle dies, gain +2 Attack.
            foreach (string id in new[] { "NAX12_03", "NAX12_03H" })
                cards.Add(id, new CardDef(new Power
                {
                    Trigger = new Trigger(TriggerType.DEATH)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.ALL_MINIONS,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            if ((t ?? g.CurrentEventData?.EventSource) is Minion dead && dead.HasDeathrattle && s is Weapon jaws && !jaws.ToBeDestroyed)
                                Give(g, s, jaws, "NAX12_03e");
                        })
                    }
                }));
            cards.Add("NAX12_03e", Enchantment(Effects.Attack_N(2)));
            // Enrage (3): Give your hero +6 Attack this turn.
            cards.Add("NAX12_04", new CardDef(new Power { PowerTask = new AddEnchantmentTask("NAX12_04e", EntityType.HERO) }));
            cards.Add("NAX12_04e", OneTurn(Effects.Attack_N(6)));

            // Polarity Shift (0): Swap the Attack and Health of all minions. Heroic Thaddius shares this power; on his first turn he
            // also gets Feugen and Stalagg for free.
            cards.Add("NAX13_02", new CardDef(new Power
            {
                PowerTask = new SwapAttackHealthTask(EntityType.ALLMINIONS, "NAX13_02e"),
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.Card.Id != "NAX13_01H" || g.HistoryFacts.Query.TurnsTaken(c.Id) != 1) return;
                        Summon(g, c, Cards.FromId("NAX13_04H"), s);
                        Summon(g, c, Cards.FromId("NAX13_05H"), s);
                    })
                }
            }) { Configure = AdventureHeroPowers.Configure });
            cards.Add("NAX13_02e", new CardDef(new Power()));
            // Supercharge (2): Give your minions +2 Health.
            cards.Add("NAX13_03", new CardDef(new Power { PowerTask = new AddEnchantmentTask("NAX13_03e", EntityType.MINIONS) }));
            cards.Add("NAX13_03e", Enchantment(Effects.Health_N(2)));
        }

        // ================================================================ The Frostwyrm Lair: Sapphiron, Kel'Thuzad
        private static void FrostwyrmLair(IDictionary<string, CardDef> cards)
        {
            // Frost Breath (0): Destroy all enemy minions that aren't Frozen. Heroic Sapphiron has no Frozen Champion to help the
            // player, and forbids Alexstrasza.
            cards.Add("NAX14_02", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    // untouchable-ok: "adjacent" is by board position; only Interactable minions are destroyed.
                    var board = c.Opponent.BoardZone;
                    var doomed = board.Interactable.Where(m => !m.IsDead && !m.IsFrozen
                        && !board.Interactable.Any(x => Is(x, Champion) && !x.IsSilenced && Math.Abs(x.ZonePosition - m.ZonePosition) == 1)).ToList();
                    foreach (Minion m in doomed)
                    {
                        DeathContextRules.RecordDestroy(m, s);
                        m.Destroy();
                    }
                }),
                Trigger = new Trigger(TriggerType.PLAY_MINION)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.Card.Id == "NAX14_01H" && (t ?? g.CurrentEventData?.EventSource) is Minion m && Is(m, Alexstrasza))
                            SecretRules.CounterMinion(m);
                    })
                }
            }) { Configure = AdventureHeroPowers.Configure });
            // Frozen Champion: Permanently Frozen (the aura stops the thaw; it is frozen again at every turn start). Adjacent
            // minions are Immune to Frost Breath.
            cards.Add(Champion, new CardDef(new Power
            {
                Aura = new Aura(AuraType.SELF, new Effect(GameTag.FROZEN, EffectOperator.SET, 1)),
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (s is Minion m && !m.IsFrozen) m.IsFrozen = true;
                    })
                }
            }));
            // Pure Cold (5): Deal 8 damage to the enemy hero, and Freeze it.
            cards.Add("NAX14_04", new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(new DamageTask(8, EntityType.OP_HERO, true), new SetGameTagTask(GameTag.FROZEN, 1, EntityType.OP_HERO))
            }));

            // Frost Blast (0): Deal 2 (heroic 3) damage to the enemy hero and Freeze it. At the start of the game it gives
            // Kel'Thuzad his Armor (10, heroic 20, as published guides to the fight give it) and the "Interloper!" rules.
            foreach ((string id, int damage, int armor, string rules) in new[] { ("NAX15_02", 2, 10, "NAX15_01e"), ("NAX15_02H", 3, 20, "NAX15_01He") })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = ComplexTask.Create(new DamageTask(damage, EntityType.OP_HERO), new SetGameTagTask(GameTag.FROZEN, 1, EntityType.OP_HERO)),
                    Trigger = new Trigger(TriggerType.GAME_START)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            c.Hero.Armor += armor;
                            Give(g, s, c.Hero, rules);
                        })
                    }
                }) { Configure = AdventureHeroPowers.Configure });
            cards.Add("NAX15_01e", Interloper(false));
            cards.Add("NAX15_01He", Interloper(true));

            // Chains (8): Take control of a random enemy minion until end of turn (it can attack at once). Heroic: for good.
            // DOUBT: a minion taken for good waits a turn before attacking, as the wiki lists Charge only for Normal.
            var chains = new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 }, { PlayReq.REQ_MINIMUM_ENEMY_MINIONS, 1 } };
            foreach ((string id, bool forGood) in new[] { ("NAX15_04", false), ("NAX15_04H", true) })
                cards.Add(id, new CardDef(chains, new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var pool = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToList();
                        if (pool.Count == 0 || c.BoardZone.IsFull) return;
                        g.OnRandomHappened(true);
                        Minion taken = Pick(g, pool, 1)[0];
                        new ControlTask(EntityType.TARGET).Process(g, c, s, taken);
                        if (!forGood) Give(g, s, taken, "NAX15_04a");
                    })
                }));
            cards.Add("NAX15_04a", new CardDef(new Power
            {
                Enchant = new Enchant(Effects.Charge, new Effect(GameTag.CONTROLLER_CHANGED_THIS_TURN, EffectOperator.SET, 1)),
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    SingleTask = ComplexTask.Create(RemoveEnchantmentTask.Task, new ControlTask(EntityType.TARGET, true))
                }
            }));
            // Mr. Bigglesworth takes an Animal Companion's place. DOUBT: his hidden stealth is plain Stealth (lost if he attacks).
            cards.Add(Bigglesworth, new CardDef(new Power()) { Configure = card => { card.Tags[GameTag.STEALTH] = 1; card.Stealth = true; } });
        }

        // "Interloper!", on Kel'Thuzad's hero: phase 2 the moment his Armor is gone (it ends the player's turn) or at the start of
        // his 11th turn; Alexstrasza is forbidden in Heroic; Animal Companion brings Mr. Bigglesworth.
        private static CardDef Interloper(bool heroic) => new CardDef(new Power
        {
            Trigger = new MultiTrigger(
                new Trigger(TriggerType.TAKE_DAMAGE)
                {
                    TriggerSource = TriggerSource.HERO,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.Hero.Armor == 0 && !c.Hero.ToBeDestroyed && c.Hero.Health > 0) PhaseTwo(g, c, s, heroic);
                    })
                },
                // DOUBT: "turn 11" is Kel'Thuzad's own 11th turn.
                new Trigger(TriggerType.TURN_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (g.HistoryFacts.Query.TurnsTaken(c.Id) >= 11) PhaseTwo(g, c, s, heroic);
                    })
                },
                new Trigger(TriggerType.PLAY_MINION)
                {
                    TriggerSource = TriggerSource.ENEMY,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (heroic && (t ?? g.CurrentEventData?.EventSource) is Minion m && Is(m, Alexstrasza)) SecretRules.CounterMinion(m);
                    })
                },
                new Trigger(TriggerType.SUMMON)
                {
                    EitherTurn = true,
                    TriggerSource = TriggerSource.OP_MINIONS,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (!((t ?? g.CurrentEventData?.EventSource) is Minion m) || m.Zone?.Type != Zone.PLAY) return;
                        if (!(g.CurrentEventData?.EventSource is Spell by)) return;
                        if (Is(by, AnimalCompanion)) new TransformTask(Bigglesworth, EntityType.TARGET).Process(g, c, s, m);
                        else if (Is(by, CallOfTheWild) && Is(m, Huffer)) Summon(g, c.Opponent, Cards.FromId(Bigglesworth), s);
                    })
                })
        });

        private static void PhaseTwo(Game g, Controller c, IEntity source, bool heroic)
        {
            string first = heroic ? "NAX15_02H" : "NAX15_02";
            if (c.Hero.HeroPower == null || !Is(c.Hero.HeroPower, first)) return;
            AdventureHeroPowers.Replace(c, source, Cards.FromId(heroic ? "NAX15_04H" : "NAX15_04"));
            for (int i = 0; i < 2; i++) Summon(g, c, Cards.FromId(heroic ? "NAX15_03t" : "NAX15_03n"), source);
            // Not RequestTurnEnd: the Armor may break during an attack, and the turn ends once the attack is over.
            if (g.CurrentPlayer == c.Opponent) c.Opponent[AutoPlayRules.EndTurn] = g.Turn;
        }

        /// <summary>Massive Runeblade: an attack with it deals double damage to a hero. Read by the damage rules.</summary>
        internal static int CombatDamageToHero(IPlayable source, int damage) =>
            source is Hero { Weapon: { } blade } && (Is(blade, Runeblade) || Is(blade, RunebladeHeroic))
                ? DamageArithmetic.Add(damage, damage) : damage;

        private static bool Is(IPlayable p, string id) => p.Card.IsSameCardAs(Cards.FromId(id));

        private static List<ICharacter> LivingEnemies(Controller c) =>
            new ICharacter[] { c.Opponent.Hero }.Concat(c.Opponent.BoardZone.Interactable).Where(p => !p.IsDead).ToList();

        private static bool HorsemenLive(Game g) => new[] { g.Player1, g.Player2 }.Any(side =>
            side.BoardZone.AnyInteractable(m => !m.IsDead && Horsemen.Any(id => Is(m, id))));

        private static List<T> Pick<T>(Game g, List<T> from, int count)
        {
            var pool = new List<T>(from);
            var picks = new List<T>();
            while (picks.Count < count && pool.Count > 0)
            {
                int at = g.Random.Next(pool.Count);
                picks.Add(pool[at]);
                pool.RemoveAt(at);
            }
            return picks;
        }

        // A forbidden minion is taken away as it is played: no Battlecry, no Mana back.
        private static Trigger Forbid(string id) => new Trigger(TriggerType.PLAY_MINION)
        {
            TriggerSource = TriggerSource.ENEMY,
            SingleTask = new CustomTask((g, c, s, t, stack) =>
            {
                if ((t ?? g.CurrentEventData?.EventSource) is Minion m && Is(m, id)) SecretRules.CounterMinion(m);
            })
        };

        private static CardDef Worshipper(string enchantment) => new CardDef(new Power
        {
            Aura = new Aura(AuraType.HERO, enchantment)
            {
                Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller),
                Restless = true
            }
        });

        private static CardDef PoisonCloud(int damage, Func<Controller, IEnumerable<ICharacter>> targets) => new CardDef(new Power
        {
            PowerTask = new CustomTask((g, c, s, t, stack) =>
            {
                var struck = targets(c).ToList();
                foreach (ICharacter target in struck) new DamageTask(damage, EntityType.TARGET).Process(g, c, s, (IPlayable)target);
                if (!struck.Any(x => x is Minion && (x.Health <= 0 || x.ToBeDestroyed))) return;
                // The dead leave first, so a full board has room for the slime.
                g.DeathProcessingAndAuraUpdate();
                Summon(g, c, Cards.FromId("NAX11_03"), s);
            })
        });

        private static CardDef DestroyMinion() => new CardDef(TargetMinion, new Power { PowerTask = new DestroyTask(EntityType.TARGET) });

        private static CardDef SummonPower(string minion) => new CardDef(
            new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power { PowerTask = new SummonTask(minion) });

        private static CardDef Enchantment(params IEffect[] effects) => new CardDef(new Power { Enchant = new Enchant(effects) });
    }
}
