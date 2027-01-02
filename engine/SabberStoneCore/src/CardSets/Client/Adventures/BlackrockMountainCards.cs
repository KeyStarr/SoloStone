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
using static SabberStoneCore.CardSets.Client.Adventures.SharedAdventure.AdventureEffects;
using ReplaceHeroPowerTask = SabberStoneCore.Tasks.SimpleTasks.ReplaceHeroPower;

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // Blackrock Mountain (April 2015, adventure 4): the seventeen bosses' heroes, Hero Powers and own cards, Normal and Heroic.
    // Written from the cards' own text and the public wiki (https://hearthstone.wiki.gg/wiki/Blackrock_Mountain).
    // "DOUBT" marks a rule that neither settles.
    // The Normal cards the Blackrock Crash brawl also uses are defined in BlackrockCrashCards, Chromatic Dragonkin by Dungeon
    // Run and the Dark Iron Bouncer by Dalaran Heist.
    public static class BlackrockMountainCards
    {
        private const string Moira = "BRMA03_3", MoiraHeroic = "BRMA03_3H";
        private const string Egg = "BRMA10_4", EggHeroic = "BRMA10_4H";
        // Nefarian's Armor in Blackwing Lair and in the Hidden Laboratory, as published guides to the fights give it.
        private static int LairArmor(bool heroic) => heroic ? 50 : 30;
        private static int LaboratoryArmor(bool heroic) => heroic ? 30 : 10;
        // Nefarian's third stage, on the hero: Onyxia has come and gone.
        private const GameTag ReturnedStage = GameTag.TAG_SCRIPT_DATA_NUM_1;
        // Onyxia: the damage Nefarian had taken when she stepped in, on her hero.
        private const GameTag NefarianDamage = GameTag.TAG_SCRIPT_DATA_NUM_2;

        internal static void Apply(Action<string, Action<Card>> register)
        {
            var cards = new Dictionary<string, CardDef>();
            foreach (string id in Plain) cards.Add(id, new CardDef(new Power()));
            Depths(cards);
            MoltenCore(cards);
            Spire(cards);
            BlackwingLair(cards);
            Laboratory(cards);
            foreach (var entry in cards) register(entry.Key, card => Configure(card, entry.Value));

            // Starting Armor, Heroic only, as published guides to the fights give it. Garr and Chromaggus have none.
            BossRules.DeclareArmor(15, "BRMA01_1H", "BRMA02_1H", "BRMA03_1H", "BRMA06_1H", "BRMA07_1H", "BRMA09_1H", "BRMA10_1H", "BRMA11_1H",
                "BRMA14_1H", "BRMA15_1H", "BRMA16_1H");
            BossRules.DeclareArmor(50, "BRMA05_1H");
            BossRules.DeclareArmor(30, "BRMA08_1H");
        }

        // Heroes without a rule of their own, and minions and weapons whose whole text is in their tags.
        private static readonly string[] Plain = {
            "BRMA01_1", "BRMA01_1H", "BRMA01_4t", "BRMA02_1", "BRMA02_1H", "BRMA02_2t", "BRMA03_1", "BRMA03_1H", "BRMA03_3e",
            "BRMA04_1", "BRMA04_1H", "BRMA05_1", "BRMA05_1H", "BRMA06_3", "BRMA06_3H", "BRMA06_4", "BRMA06_4H",
            "BRMA07_1", "BRMA07_1H", "BRMA08_1", "BRMA08_1H", "BRMA09_1", "BRMA09_1H", "BRMA09_2t", "BRMA09_3t", "BRMA09_3Ht",
            "BRMA09_4t", "BRMA09_4Ht", "BRMA09_5t", "BRMA09_5Ht", "BRMA10_1", "BRMA10_1H", "BRMA10_5", "BRMA10_5H",
            "BRMA11_1", "BRMA11_1H", "BRMA12_1", "BRMA12_1H", "BRMA12_9", "BRMA13_1", "BRMA13_1H", "BRMA13_6", "BRMA13_7",
            "BRMA14_1", "BRMA14_1H", "BRMA15_1", "BRMA15_1H", "BRMA15_4", "BRMA16_1", "BRMA16_1H",
            "BRMA17_2", "BRMA17_2H", "BRMA17_6", "BRMA17_6H", "BRMA17_7", "BRMA17_9",
        };

        // ================================================================ Blackrock Depths: Coren Direbrew, Grimstone, Thaurissan
        private static void Depths(IDictionary<string, CardDef> cards)
        {
            // Pile On! (0, autocast): a minion from each deck into play. Heroic: two of the boss's, one of the opponent's.
            foreach ((string id, int own) in new[] { ("BRMA01_2", 1), ("BRMA01_2H", 2) })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        g.OnRandomHappened(true);
                        for (int i = 0; i < own; i++) SummonFromDeck(g, c, s, _ => true);
                        SummonFromDeck(g, c.Opponent, s, _ => true);
                    })
                }) { Configure = card => card.PlayAvailabilityPredicate = (c, _) => CanPileOn(c) || CanPileOn(c.Opponent) });
            // Get 'em! (3): Summon four 1/1 Dwarves with Taunt.
            cards.Add("BRMA01_4", SummonCard("BRMA01_4t", 4));

            // Jeering Crowd (1, heroic 0): Summon a 1/1 Spectator with Taunt.
            foreach (string id in new[] { "BRMA02_2", "BRMA02_2H" }) cards.Add(id, SummonCard("BRMA02_2t", 1));

            // Power of the Firelord (2): Deal 30 damage. Moira stops it. DOUBT: it is aimed at any character, and a Moira on either
            // side stops it (a stolen one too).
            cards.Add("BRMA03_2", new CardDef(TargetAny, new Power { PowerTask = new DamageTask(30, EntityType.TARGET) })
            {
                Configure = card => card.PlayAvailabilityPredicate = (c, _) => !MoiraLives(c.Game)
            });
            // Moira Bronzebeard: never attacks minions unless they have Taunt.
            foreach (string id in new[] { Moira, MoiraHeroic })
                cards.Add(id, new CardDef(new Power()) { Configure = BossRules.MarkAttacksOnlyTaunts });

            // Flameheart (3): Draw 2 cards. Gain 4 Armor.
            cards.Add("BRMA_01", new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(new EnqueueTask(2, new DrawTask()), new ArmorTask(4))
            }));
        }

        private static bool Is(IPlayable p, string id) => p.Card.IsSameCardAs(Cards.FromId(id));

        private static bool CanPileOn(Controller c) => !c.BoardZone.IsFull && c.DeckZone.Any(p => p is Minion);

        private static bool MoiraLives(Game g) => new[] { g.Player1, g.Player2 }.Any(side =>
            side.BoardZone.AnyInteractable(m => !m.IsDead && !m.IsSilenced && (Is(m, Moira) || Is(m, MoiraHeroic))));

        // ================================================================ Molten Core: Garr, Baron Geddon, Majordomo Executus
        private static void MoltenCore(IDictionary<string, CardDef> cards)
        {
            // Heroic Firesworn: Deathrattle: 3 damage to the enemy hero for each Firesworn that died this turn.
            cards.Add("BRMA04_3H", new CardDef(new Power
            {
                DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var history = g.HistoryFacts.Query;
                    int dead = history.Deaths(history.ThisTurn).Count(f => f.DefinitionKnown && f.Definition.ReadDefinition().Id == "BRMA04_3H");
                    new DamageTask(3 * dead, EntityType.OP_HERO).Process(g, c, s, null);
                })
            }) { Configure = card => card.ConsumesHistory = true });
            // Rock Out (3, Overload 2): Summon 3 Firesworn.
            cards.Add("BRMA04_4H", SummonCard("BRMA04_3H", 3));

            // Ignite Mana, heroic (0): 10 damage to the enemy hero if they have unspent Mana. As the Normal one: what they left
            // unspent at the end of their turn counts.
            cards.Add("BRMA05_2H", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_END)
                {
                    EitherTurn = true,
                    Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller.Opponent),
                    SingleTask = new CustomTask((g, c, s, t, stack) => s[GameTag.TAG_SCRIPT_DATA_NUM_1] = c.Opponent.RemainingMana > 0 ? 1 : 0)
                },
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (s[GameTag.TAG_SCRIPT_DATA_NUM_1] == 0 && c.Opponent.RemainingMana == 0) return;
                    s[GameTag.TAG_SCRIPT_DATA_NUM_1] = 0;
                    new DamageTask(10, EntityType.OP_HERO).Process(g, c, s, null);
                })
            })
            {
                Configure = card =>
                {
                    BossRules.MarkStandingTrigger(card);
                    card.Tags[GameTag.AI_MUST_PLAY] = 1;
                    card.PlayAvailabilityPredicate = (c, _) => c.Hero.HeroPower[GameTag.TAG_SCRIPT_DATA_NUM_1] > 0 || c.Opponent.RemainingMana > 0;
                }
            });
            // Living Bomb, heroic (3): if the chosen minion lives until Geddon's turn, 10 damage to all of its side.
            cards.Add("BRMA05_3H", new CardDef(EnemyMinion, new Power { PowerTask = new AddEnchantmentTask("BRMA05_3He", EntityType.TARGET) }));
            cards.Add("BRMA05_3He", new CardDef(new Power
            {
                Trigger = Trigger.WithPreservedControllerOnCopy(new Trigger(TriggerType.TURN_START)
                {
                    EitherTurn = true,
                    Condition = new SelfCondition(p => p.Game.CurrentPlayer == p.Controller),
                    SingleTask = ComplexTask.Create(new DamageTask(10, EntityType.ENEMIES), RemoveEnchantmentTask.Task)
                })
            }));

            // The Majordomo (2): Summon a 1/3 (heroic 3/3) Flamewaker Acolyte.
            cards.Add("BRMA06_2", SummonCard("BRMA06_4", 1));
            cards.Add("BRMA06_2H", SummonCard("BRMA06_4H", 1));
            // Majordomo's defeat brings Ragnaros (8 Health and 8 Armor, heroic 30 and 30) instead of ending the match. DOUBT: everything
            // else on his side stays (board, hand, deck, Mana) and the turn goes on.
            foreach ((string id, string ragnaros, int armor) in new[] { ("BRMA06_1", "BRMA06_3", 8), ("BRMA06_1H", "BRMA06_3H", 30) })
                cards.Add(id, new CardDef(new Power())
                {
                    Configure = card => BossRules.ReplaceDeath(card, owner => SwapBoss(owner, ragnaros, new EntityData { [GameTag.ARMOR] = armor }))
                });
        }

        private static void SwapBoss(Controller owner, string heroId, EntityData tags = null)
        {
            Hero old = owner.Hero;
            old.HeroPower.ActivatedTrigger?.Remove();
            tags ??= new EntityData();
            tags[GameTag.ZONE] = (int)Zone.PLAY;
            owner.AddHeroAndPower(Cards.FromId(heroId), null, tags);
            HeroSwapRules.RebindAuras(owner, old, owner.Hero);
            owner.PlayState = PlayState.PLAYING;
        }

        // ================================================================ Blackrock Spire: Omokk, Drakkisath, Rend Blackhand
        private static void Spire(IDictionary<string, CardDef> cards)
        {
            // ME SMASH, heroic (0, autocast): Destroy a random enemy minion.
            cards.Add("BRMA07_2H", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToList();
                    if (targets.Count == 0) return;
                    g.OnRandomHappened(true);
                    Minion victim = targets[g.Random.Next(targets.Count)];
                    DeathContextRules.RecordDestroy(victim, s);
                    victim.Destroy();
                })
            }) { Configure = card => card.PlayAvailabilityPredicate = (c, _) => c.Opponent.BoardZone.AnyInteractable(m => !m.IsDead) });

            // Intense Gaze (passive): All cards cost (1). Players are capped at 1 Mana Crystal; heroic: Drakkisath at 2.
            // (A CAP besides the SET: later increases such as Loatheb's must not count.) DOUBT: the caps stay if the Hero Power
            // is ever replaced; nothing in these fights does that.
            foreach ((string id, int own) in new[] { ("BRMA08_2", 1), ("BRMA08_2H", 2) })
                cards.Add(id, new CardDef(new Power
                {
                    Aura = new Aura(AuraType.HANDS, Effects.SetCost(1), new Effect(GameTag.COST, EffectOperator.CAP, 1)),
                    Trigger = new Trigger(TriggerType.GAME_START)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            c[GameTag.MAXRESOURCES] = own;
                            c.Opponent[GameTag.MAXRESOURCES] = 1;
                            // Heroic: his first draw is always Sprint.
                            if (own == 2 && c.DeckZone.FirstOrDefault(p => p.Card.Id == "CS2_077") is { } sprint) c.DeckZone.PutOnTop(sprint);
                        })
                    }
                }) { Configure = PassiveHeroPowerRules.Mark });
            // Drakkisath's Command (1): Destroy a minion. Gain 10 Armor.
            cards.Add("BRMA08_3", new CardDef(TargetMinion, new Power
            {
                PowerTask = ComplexTask.Create(new DestroyTask(EntityType.TARGET), new ArmorTask(10))
            }));

            // Rend Blackhand's Hero Powers, each replacing itself with the next. DOUBT: after Dismount comes Open the Gates again.
            cards.Add("BRMA09_2", ChainPower("BRMA09_2t", 3, "BRMA09_3"));
            cards.Add("BRMA09_3", ChainPower("BRMA09_3t", 2, "BRMA09_4"));
            cards.Add("BRMA09_4", ChainPower("BRMA09_4t", 1, "BRMA09_5"));
            cards.Add("BRMA09_5", ChainPower("BRMA09_5t", 1, "BRMA09_2"));
            cards.Add("BRMA09_2H", ChainPower("BRMA09_2Ht", 3, "BRMA09_3H"));
            cards.Add("BRMA09_3H", ChainPower("BRMA09_3Ht", 2, "BRMA09_4H"));
            cards.Add("BRMA09_4H", ChainPower("BRMA09_4Ht", 1, "BRMA09_5H"));
            cards.Add("BRMA09_5H", ChainPower("BRMA09_5Ht", 1, "BRMA09_2H"));
            // The True Warchief (1): Destroy a Legendary minion.
            cards.Add("BRMA09_6", new CardDef(new Dictionary<PlayReq, int> {
                { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_LEGENDARY_TARGET, 0 } },
                new Power { PowerTask = new DestroyTask(EntityType.TARGET) }));
        }

        // ================================================================ Blackwing Lair: Razorgore, Vaelastrasz, Chromaggus, Nefarius
        private static void BlackwingLair(IDictionary<string, CardDef> cards)
        {
            // The Rookery (1, heroic 0; autocast): Give all Corrupted Eggs +1 Health, then summon one.
            // DOUBT: "all" includes an egg on the opponent's side.
            foreach ((string id, string egg) in new[] { ("BRMA10_3", Egg), ("BRMA10_3H", EggHeroic) })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var eggs = Eggs(g);
                        foreach (Minion m in eggs) Give(g, s, m, "BRMA10_3e");
                        Summon(g, c, Cards.FromId(egg), s);
                        foreach (Minion m in eggs) Hatch(g, m);
                    })
                }));
            cards.Add("BRMA10_3e", Enchantment(Effects.Health_N(1)));
            // Corrupted Egg: at 4 (heroic 5) Health it hatches into a Chromatic Drake. (It is looked at after each card, at each
            // turn's start and end, and after The Rookery.)
            foreach (string id in new[] { Egg, EggHeroic })
                cards.Add(id, new CardDef(new Power
                {
                    Trigger = new MultiTrigger(HatchOn(TriggerType.AFTER_PLAY_CARD), HatchOn(TriggerType.AFTER_CAST),
                        HatchOn(TriggerType.TURN_START), HatchOn(TriggerType.TURN_END))
                }));
            // Razorgore's Claws: Whenever a Corrupted Egg dies, gain +1 Attack. (No fight's deck holds it.)
            cards.Add("BRMA10_6", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.DEATH)
                {
                    TriggerSource = TriggerSource.ALL_MINIONS,
                    EitherTurn = true,
                    Condition = new SelfCondition(p => p is IPlayable dead && (Is(dead, Egg) || Is(dead, EggHeroic))),
                    SingleTask = new AddEnchantmentTask("BRMA10_6e", EntityType.SOURCE)
                }
            }));
            cards.Add("BRMA10_6e", Enchantment(Effects.Attack_N(1)));

            // Essence of the Red, heroic (0, autocast): Each player draws 3 cards. Gain a Mana Crystal.
            cards.Add("BRMA11_2H", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 0; i < 3; i++) Generic.Draw(c);
                    for (int i = 0; i < 3; i++) Generic.Draw(c.Opponent);
                    Generic.ChangeManaCrystal(c, 1, false);
                })
            }));

            Chromaggus(cards);
            Nefarius(cards);
        }

        private static List<Minion> Eggs(Game g) => g.CurrentPlayer.BoardZone.Interactable.Concat(g.CurrentPlayer.Opponent.BoardZone.Interactable)
            .Where(m => !m.IsDead && (Is(m, Egg) || Is(m, EggHeroic))).ToList();

        private static void Hatch(Game g, Minion egg)
        {
            if (egg.Zone?.Type != Zone.PLAY || egg.IsDead || egg.IsSilenced) return;
            bool heroic = Is(egg, EggHeroic);
            if ((!heroic && !Is(egg, Egg)) || egg.Health < (heroic ? 5 : 4)) return;
            new TransformTask(heroic ? "BRMA10_5H" : "BRMA10_5", EntityType.TARGET).Process(g, egg.Controller, egg.Controller.Hero, egg);
        }

        private static Trigger HatchOn(TriggerType type) => new Trigger(type)
        {
            EitherTurn = true,
            TriggerSource = TriggerSource.ALL,
            SingleTask = new CustomTask((g, c, s, t, stack) => { if (s is Minion egg) Hatch(g, egg); })
        };

        private static void Chromaggus(IDictionary<string, CardDef> cards)
        {
            // DOUBT: Black copies every card he draws while it is held, one copy per Black held.
            // Brood Affliction (passive): at the end of his turn, a random Affliction goes to his opponent's hand. While they
            // hold Blue his spells, and Bronze his minions, cost (1) less each (heroic 3). DOUBT: the five are equally likely.
            foreach ((string id, string suffix, int less) in new[] { ("BRMA12_2", "", 1), ("BRMA12_2H", "H", 3) })
            {
                var discounts = new List<IAura>();
                foreach ((string affliction, CardType type) in new[] { ("BRMA12_5" + suffix, CardType.SPELL), ("BRMA12_7" + suffix, CardType.MINION) })
                    for (int held = 1; held <= 10; held++)
                    {
                        int atLeast = held;
                        discounts.Add(new Aura(AuraType.HAND, Effects.ReduceCost(less))
                        {
                            Condition = new SelfCondition(p => p.Card.Type == type
                                && p.Controller.Opponent.HandZone.Count(x => Is(x, affliction)) >= atLeast),
                            Restless = true
                        });
                    }
                cards.Add(id, new CardDef(new Power
                {
                    Aura = new MultiAura(discounts.ToArray()),
                    Trigger = new Trigger(TriggerType.TURN_END)
                    {
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            g.OnRandomHappened(true);
                            AddToHand(c.Opponent, Cards.FromId("BRMA12_" + (3 + g.Random.Next(5)) + suffix));
                        })
                    }
                }) { Configure = PassiveHeroPowerRules.Mark });

                // Red: take 1 (heroic 3) damage at the start of your turn.
                cards.Add("BRMA12_3" + suffix, Held(new Trigger(TriggerType.TURN_START)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    SingleTask = new DamageTask(suffix == "" ? 1 : 3, EntityType.HERO)
                }));
                // Green: restore 2 (heroic 6) Health to your opponent at the start of your turn.
                cards.Add("BRMA12_4" + suffix, Held(new Trigger(TriggerType.TURN_START)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    SingleTask = new HealTask(suffix == "" ? 2 : 6, EntityType.OP_HERO)
                }));
                // Blue and Bronze: their rule is in his Hero Power's auras.
                cards.Add("BRMA12_5" + suffix, new CardDef(new Power()));
                cards.Add("BRMA12_7" + suffix, new CardDef(new Power()));
                // Black: whenever Chromaggus draws a card, he gets another copy of it.
                cards.Add("BRMA12_6" + suffix, Held(new Trigger(TriggerType.DRAW)
                {
                    TriggerActivation = TriggerActivation.HAND,
                    TriggerSource = TriggerSource.ENEMY,
                    EitherTurn = true,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if ((t ?? g.CurrentEventData?.EventSource) is IPlayable drawn && drawn.Controller == c.Opponent && drawn.Zone?.Type == Zone.HAND)
                            AddToHand(c.Opponent, drawn.Card);
                    })
                }));
            }
            // Chromatic Mutation (2): Transform a minion into a Chromatic Dragonkin. (Not in a fight's deck.)
            cards.Add("BRMA12_8", new CardDef(TargetMinion, new Power { PowerTask = new TransformTask("BRMA12_8t", EntityType.TARGET) }));
            // Mutation (1): Discard a random card. (A Hero Power no fight uses.)
            cards.Add("BRMA12_10", new CardDef(new Power
            {
                PowerTask = ComplexTask.Create(new RandomTask(1, EntityType.HAND), new DiscardTask(EntityType.STACK))
            }));
        }

        private static void Nefarius(IDictionary<string, CardDef> cards)
        {
            // True Form (1, autocast): Lord Victor Nefarius becomes Nefarian, with Armor, 10 Mana and 2 more cards. DOUBT: he
            // comes with full Health.
            foreach ((string id, string nefarian, bool once) in new[] { ("BRMA13_2", "BRMA13_3", false), ("BRMA13_2H", "BRMA13_3H", true) })
            {
                cards.Add(id, new CardDef(new Power
                {
                    Trigger = Gifts(once),
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        SwapBoss(c, nefarian, new EntityData { [GameTag.ARMOR] = c.Hero.Armor + LairArmor(once) });
                        if (c.BaseMana < 10) Generic.ChangeManaCrystal(c, 10 - c.BaseMana, false);
                        c.UsedMana = 0;
                        Generic.Draw(c);
                        Generic.Draw(c);
                    })
                }) { Configure = BossRules.MarkStandingTrigger });
                // The gifts go on after he has changed.
                cards.Add(nefarian, new CardDef(new Power { Trigger = Gifts(once) }));
            }
            // Wild Magic, heroic (1, autocast): a random spell of the opponent's class to his hand. (Normal: BlackrockCrashCards.)
            cards.Add("BRMA13_4H", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    Card spell = RandomCard(g, x => x.Type == CardType.SPELL && x.Class == c.Opponent.Hero.Card.Class && x.Implemented);
                    if (spell == null) return;
                    g.OnRandomHappened(true);
                    AddToHand(c, spell);
                })
            }));
            // Ragnaros's gifts to the player.
            cards.Add("BRMA13_5", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 } },
                new Power { PowerTask = new DamageTask(6, EntityType.TARGET) }));
            cards.Add("BRMA13_8", new CardDef(new Power { PowerTask = ComplexTask.DamageRandomTargets(1, EntityType.ENEMIES, 8, true) }));
        }

        // From the opponent's third turn, at the start of each of their turns, Ragnaros gives them one of his four cards
        // (heroic: on the third turn only). DOUBT: "turn 3" is the player's own third turn, and the pick is uniform.
        private static Trigger Gifts(bool once) => new Trigger(TriggerType.TURN_START)
        {
            EitherTurn = true,
            SingleTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (g.CurrentPlayer != c.Opponent) return;
                int turn = g.HistoryFacts.Query.TurnsTaken(c.Opponent.Id);
                if (turn < 3 || once && turn > 3) return;
                g.OnRandomHappened(true);
                AddToHand(c.Opponent, Cards.FromId("BRMA13_" + (5 + g.Random.Next(4))));
            })
        };

        // ================================================================ Hidden Laboratory: Omnotron, Maloriak, Atramedes, Nefarian
        private static void Laboratory(IDictionary<string, CardDef> cards)
        {
            // DOUBT: heroic Activate! can bring any of the four heroic Trons, equally likely.
            // Heroic Omnotron: the same chain of Hero Powers as Normal, with the larger Trons.
            cards.Add("BRMA14_2H", ChainPower("BRMA14_3", 1, "BRMA14_4H"));
            cards.Add("BRMA14_4H", ChainPower("BRMA14_5H", 1, "BRMA14_6H"));
            cards.Add("BRMA14_6H", ChainPower("BRMA14_7H", 1, "BRMA14_8H"));
            cards.Add("BRMA14_8H", ChainPower("BRMA14_9H", 1, "BRMA14_10H"));
            cards.Add("BRMA14_10H", new CardDef(OneSlot, new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    string[] trons = { "BRMA14_3", "BRMA14_5H", "BRMA14_7H", "BRMA14_9H" };
                    g.OnRandomHappened(true);
                    Summon(g, c, Cards.FromId(trons[g.Random.Next(trons.Length)]), s);
                })
            }));
            // Toxitron: At the start of your turn, deal 1 damage to all other minions.
            cards.Add("BRMA14_5H", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.TURN_START)
                {
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (Minion m in c.BoardZone.Interactable.Concat(c.Opponent.BoardZone.Interactable).Where(m => !m.IsDead && m != s).ToList())
                            new DamageTask(1, EntityType.TARGET).Process(g, c, s, m);
                    })
                }
            }));
            // Electron: All spells cost (3) less.
            cards.Add("BRMA14_7H", new CardDef(new Power
            {
                Aura = new Aura(AuraType.HANDS, Effects.ReduceCost(3)) { Condition = new SelfCondition(p => p.Card.Type == CardType.SPELL) }
            }));
            cards.Add("BRMA14_7e", Enchantment(Effects.ReduceCost(3)));
            // Magmatron: Whenever a player plays a card, Magmatron deals 2 damage to them.
            cards.Add("BRMA14_9H", new CardDef(new Power
            {
                Trigger = new Trigger(TriggerType.PLAY_CARD)
                {
                    EitherTurn = true,
                    TriggerSource = TriggerSource.ALL,
                    SingleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        Hero actor = g.CurrentPlayer.Hero;
                        if (!actor.IsDead) new DamageTask(2, EntityType.TARGET).Process(g, c, s, actor);
                    })
                }
            }));

            // The Alchemist (passive): Whenever a minion is summoned, swap its Attack and Health. Heroic: his minions also have
            // +2/+2.
            cards.Add("BRMA15_2", new CardDef(new Power { Trigger = Alchemist() }) { Configure = PassiveHeroPowerRules.Mark });
            cards.Add("BRMA15_2H", new CardDef(new Power { Trigger = Alchemist(), Aura = new Aura(AuraType.BOARD, "BRMA15_2He") })
            {
                Configure = PassiveHeroPowerRules.Mark
            });
            cards.Add("BRMA15_2He", Enchantment(Effects.AttackHealth_N(2)));
            // Release the Aberrations! (2): Summon 3 Aberrations.
            cards.Add("BRMA15_3", SummonCard("BRMA15_4", 3));

            // Echolocate, heroic (0): Equip Dragonteeth.
            cards.Add("BRMA16_2H", new CardDef(new Power { PowerTask = new WeaponTask("BRMA16_5") }));

            Nefarian(cards);
        }

        // The swap is of the minion's own stats: what an aura adds (heroic Maloriak's +2/+2) stays on top.
        private static Trigger Alchemist() => new Trigger(TriggerType.SUMMON)
        {
            EitherTurn = true,
            TriggerSource = TriggerSource.ALL_MINIONS,
            SingleTask = new CustomTask((g, c, s, t, stack) =>
            {
                if (!((t ?? g.CurrentEventData?.EventSource) is Minion m) || m.Zone?.Type != Zone.PLAY || m.Untouchable) return;
                int attack = m.AttackDamage - (m.AuraEffects?.ATK ?? 0), health = m.Health - (m.AuraEffects?.Health ?? 0);
                // As SwapAttackHealthTask (Crazed Alchemist), which would count the aura into the swapped numbers.
                if (g.History)
                {
                    Card swapped = Cards.FromId("EX1_059e");
                    Model.Entities.Enchantment note = Model.Entities.Enchantment.GetInstance(c, (IPlayable)s, m, in swapped);
                    note[GameTag.TAG_SCRIPT_DATA_NUM_1] = attack;
                    note[GameTag.TAG_SCRIPT_DATA_NUM_2] = health;
                }
                ATK.Effect(EffectOperator.SET, health).ApplyTo(m);
                if (g.History)
                {
                    m.NativeTags[GameTag.ATK] = health;
                    g.PowerHistory.Add(Kettle.PowerHistoryBuilder.TagChange(m.Id, GameTag.ATK, m.AttackDamage));
                }
                Health.Effect(EffectOperator.SET, attack).ApplyTo(m);
            })
        };

        private static void Nefarian(IDictionary<string, CardDef> cards)
        {
            // Bone Minions (2): Summon two 2/1 (heroic 4/2) Bone Constructs. Nefarian's first stage also hangs on this power: he
            // starts with Armor, and once it is gone Onyxia steps in. A blow that takes Armor and Health at once wins outright.
            foreach ((string id, string bones, string onyxia) in new[] { ("BRMA17_5", "BRMA17_6", "BRMA17_3"), ("BRMA17_5H", "BRMA17_6H", "BRMA17_3H") })
                cards.Add(id, new CardDef(OneSlot, new Power
                {
                    PowerTask = new SummonTask(bones, 2),
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.GAME_START)
                        {
                            SingleTask = new CustomTask((g, c, s, t, stack) => c.Hero.Armor += LaboratoryArmor(c.Hero.Card.Id == "BRMA17_2H"))
                        },
                        new Trigger(TriggerType.TAKE_DAMAGE)
                        {
                            EitherTurn = true,
                            TriggerSource = TriggerSource.HERO,
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                Hero nefarian = c.Hero;
                                if (nefarian[ReturnedStage] != 0 || nefarian.Armor > 0 || nefarian.Health <= 0 || nefarian.ToBeDestroyed) return;
                                SwapBoss(c, onyxia, new EntityData { [NefarianDamage] = nefarian.Damage });
                                // DOUBT: Onyxia comes with the Onyxiclaw (a card of this fight that no deck holds).
                                new WeaponTask("BRMA17_9").Process(g, c, c.Hero, null);
                            })
                        })
                }) { Configure = BossRules.MarkStandingTrigger });

            // Onyxia's death brings Nefarian back with the Health he had, and no more Armor. He destroys the player's minions.
            foreach ((string id, string nefarian) in new[] { ("BRMA17_3", "BRMA17_2"), ("BRMA17_3H", "BRMA17_2H") })
                cards.Add(id, new CardDef(new Power())
                {
                    Configure = card => BossRules.ReplaceDeath(card, owner =>
                    {
                        int damage = owner.Hero[NefarianDamage];
                        if (owner.Hero.Weapon != null) owner.Hero.RemoveWeapon();
                        SwapBoss(owner, nefarian, new EntityData { [ReturnedStage] = 1, [GameTag.DAMAGE] = damage });
                        foreach (Minion minion in owner.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToArray())
                        {
                            DeathContextRules.RecordDestroy(minion, owner.Hero);
                            minion.Destroy();
                        }
                    })
                });

            // Nefarian Strikes! (0, autocast): fire from above, harder as Onyxia's fight goes on: 1, 2, 1, 3, 1, 4, 0, then 20.
            foreach (string id in new[] { "BRMA17_8", "BRMA17_8H" })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        int used = s[GameTag.TAG_SCRIPT_DATA_NUM_1];
                        s[GameTag.TAG_SCRIPT_DATA_NUM_1] = used + 1;
                        int damage = used < Fireballs.Length ? Fireballs[used] : 20;
                        if (damage > 0) new DamageTask(damage, EntityType.OP_HERO).Process(g, c, s, null);
                    })
                }));

            // LAVA! (2): Deal 2 damage to all minions.
            cards.Add("BRMA17_4", new CardDef(new Power { PowerTask = new DamageTask(2, EntityType.ALLMINIONS, true) }));
        }

        private static readonly int[] Fireballs = { 1, 2, 1, 3, 1, 4, 0 };

        // ================================================================ Shapes
        private static readonly Dictionary<PlayReq, int> OneSlot = new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } };

        private static readonly Dictionary<PlayReq, int> EnemyMinion = new Dictionary<PlayReq, int> {
            { PlayReq.REQ_TARGET_TO_PLAY, 0 }, { PlayReq.REQ_MINION_TARGET, 0 }, { PlayReq.REQ_ENEMY_TARGET, 0 } };

        private static CardDef SummonCard(string minion, int count) => new CardDef(OneSlot, new Power { PowerTask = new SummonTask(minion, count) });

        // A Hero Power that summons and gives way to the next one.
        private static CardDef ChainPower(string minion, int count, string next) => new CardDef(OneSlot, new Power
        {
            PowerTask = ComplexTask.Create(new SummonTask(minion, count), new ReplaceHeroPowerTask(Cards.FromId(next)))
        });

        private static CardDef Held(Trigger trigger) => new CardDef(new Power { Trigger = trigger });

        private static CardDef Enchantment(params IEffect[] effects) => new CardDef(new Power { Enchant = new Enchant(effects) });
    }
}
