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

namespace SabberStoneCore.CardSets.Client.Adventures
{
    // The League of Explorers (November 2015, adventure 8): the bosses' heroes, Hero Powers and own cards, Normal and Heroic.
    // Written from the cards' own text and the public wiki (https://hearthstone.wiki.gg/wiki/The_League_of_Explorers).
    // "DOUBT" marks a rule that neither settles.
    // Already defined elsewhere: LOEA_01, LOEA_01H (Looming Presence), LOEA10_3 (Murloc Tinyfin), LOEA16_3 to LOEA16_5t.
    public static class LeagueOfExplorersCards
    {
        // How far an escape has got (turns counted down), or how far the Staff has charged: kept on the boss's Hero Power.
        private const GameTag Progress = GameTag.TAG_SCRIPT_DATA_NUM_1;
        // Rummage: one bit for each artifact already found.
        private const GameTag Found = GameTag.TAG_SCRIPT_DATA_NUM_2;
        // Temple Escape's count: Reno's line for turn 8 comes with 3 turns left and the one for turn 10 with 1 left.
        // DOUBT: Mine Cart Rush's count is a guide's ("surviving ten turns"); another says 9.
        public const int TempleTurns = 10, MineTurns = 10;

        private const string RodNormal = "LOEA01_11", RodHeroic = "LOEA01_11h", Boulder = "LOE_024t";
        private const string Statue = "LOEA06_02t", HeroicStatue = "LOEA06_02th", ZeroCost = "GBL_009e";

        private static readonly string[] Wishes = { "LOEA02_03", "LOEA02_04", "LOEA02_05", "LOEA02_10", "LOEA02_06" };
        private static readonly string[] Artifacts = {
            "LOEA16_6", "LOEA16_7", "LOEA16_8", "LOEA16_9", "LOEA16_10", "LOEA16_11", "LOEA16_12", "LOEA16_13", "LOEA16_14", "LOEA16_15"
        };

        internal static void Apply(Action<string, Action<Card>> register)
        {
            var cards = new Dictionary<string, CardDef>();
            foreach (string id in Plain) cards.Add(id, new CardDef(new Power()));
            Zinaar(cards);
            Phaerix(cards);
            TempleEscape(cards);
            Scarvash(cards);
            MineCart(cards);
            Archaedas(cards);
            Slitherspear(cards);
            Giantfin(cards);
            Nazjar(cards);
            Skelesaurus(cards);
            Sentinel(cards);
            Rafaam(cards);
            Unleashed(cards);
            foreach (var entry in cards) register(entry.Key, card =>
            {
                Configure(card, entry.Value);
                // The escapes' bosses never draw.
                if (entry.Key is "LOEA04_01" or "LOEA04_01h" or "LOEA07_02" or "LOEA07_02h") BossRules.MarkDrawsNothing(card);
                if (entry.Key is "LOEA04_01" or "LOEA04_01h") BossRules.DeclareCountdown(card, TempleTurns);
                if (entry.Key is "LOEA07_02" or "LOEA07_02h") BossRules.DeclareCountdown(card, MineTurns);
            });
            // Starting Armor, Heroic only, as published guides to the fights give it. (The escapes' bosses can't be beaten.)
            BossRules.DeclareArmor(15, "LOEA01_01h", "LOEA02_01h", "LOEA05_01h", "LOEA08_01h", "LOEA09_1H", "LOEA10_1H", "LOEA12_1H", "LOEA13_1h",
                "LOEA14_1H", "LOEA15_1H", "LOEA16_1H");
        }

        // Heroes without a rule of their own, and minions whose whole text is in their tags.
        private static readonly string[] Plain = {
            "LOEA01_01", "LOEA01_01h", "LOEA02_01", "LOEA02_01h", "LOEA04_01", "LOEA04_01h", "LOEA05_01", "LOEA05_01h",
            "LOEA07_02", "LOEA07_02h", "LOEA08_01", "LOEA08_01h", "LOEA09_1", "LOEA09_1H", "LOEA10_1", "LOEA10_1H",
            "LOEA12_1", "LOEA12_1H", "LOEA13_1", "LOEA13_1h", "LOEA14_1", "LOEA14_1H", "LOEA15_1", "LOEA15_1H", "LOEA16_1", "LOEA16_1H",
            "LOEA04_13bt", "LOEA04_13bth", "LOEA04_23", "LOEA04_23h", "LOEA04_24", "LOEA04_24h", "LOEA04_27",
            "LOEA06_02t", "LOEA06_02th", "LOEA07_09", "LOEA07_11", "LOEA07_12", "LOEA07_14", "LOEA07_24", "LOEA07_25",
            "LOEA09_5", "LOEA09_5H", "LOEA09_8", "LOEA09_8H", "LOEA09_10", "LOEA09_11", "LOEA09_12", "LOEA09_13",
            "LOEA16_17", "LOEA16_27", "LOEA16_27H",
        };

        // ================================================================ Temple of Orsis: Zinaar
        private static void Zinaar(IDictionary<string, CardDef> cards)
        {
            // Djinn's Intuition (0): Draw a card. (Heroic: Gain a Mana Crystal.) Give your opponent a Wish.
            // The heroic wiki list has no Wish for More Wishes.
            foreach ((string id, bool heroic) in new[] { ("LOEA02_02", false), ("LOEA02_02h", true) })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        Generic.Draw(c);
                        if (heroic) Generic.ChangeManaCrystal(c, 1, true);
                        GiveWish(g, c.Opponent, heroic ? 4 : 5);
                    })
                }));
            // The Wishes. DOUBT: a Discover offers the caster's class and neutral cards.
            cards.Add("LOEA02_03", Wish("LOEA02_03", (g, c) => ClassPool(g, c, card => card.Type == CardType.SPELL)));
            cards.Add("LOEA02_04", Wish("LOEA02_04", (g, c) => ClassPool(g, c, card => card.Cost == 4)));
            cards.Add("LOEA02_05", Wish("LOEA02_05", (g, c) => ClassPool(g, c, card => card.Type == CardType.MINION)));
            // DOUBT: the three Companions offered (the adventure's own Leokk and Misha, and Huffer).
            cards.Add("LOEA02_10", Wish("LOEA02_10", (g, c) => new[] { "LOEA02_10a", "LOEA02_10c", "NEW1_034" }.Select(Cards.FromId)));
            // Wish for More Wishes: Gain 2 Wishes. DOUBT: either may be this one again.
            cards.Add("LOEA02_06", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    GiveWish(g, c, 5);
                    GiveWish(g, c, 5);
                })
            }));
            // Leokk: Your minions have +1 Attack. Misha: Taunt (the data has no tag for it).
            cards.Add("LOEA02_10a", new CardDef(new Power { Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE, "NEW1_033o") }));
            cards.Add("LOEA02_10c", new CardDef(new Power()) { Configure = card => card.SetPrintedTaunt() });
        }

        private static void GiveWish(Game g, Controller c, int kinds)
        {
            g.OnRandomHappened(true);
            AddToHand(c, Cards.FromId(Wishes[g.Random.Next(kinds)]));
        }

        private static CardDef Wish(string id, Func<Game, Controller, IEnumerable<Card>> pool) =>
            new CardDef(new Power { PowerTask = DiscoverInto(id, pool, 1) });

        private static SuspendableTask DiscoverInto(string id, Func<Game, Controller, IEnumerable<Card>> pool, int copies) =>
            StateTaskList.Suspendable("explorers/" + id + "/v1",
                DiscoverOffers(pool),
                new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(stack.Playables.FirstOrDefault() is IPlayable picked) || picked.Zone != c.SetasideZone) return;
                    Card card = picked.Card;
                    Generic.AddHandPhase(c, c.SetasideZone.Remove(picked));
                    for (int i = 1; i < copies; i++) AddToHand(c, card);
                }));

        private static IEnumerable<Card> ClassPool(Game g, Controller c, Func<Card, bool> where)
        {
            CardClass own = c.Hero.Card.Class;
            bool any = own == CardClass.NEUTRAL || own == CardClass.INVALID;
            return GenerationPool(g, c).Where(card => where(card) && (any || card.Class == own || card.Class == CardClass.NEUTRAL));
        }

        // ================================================================ Temple of Orsis: Sun Raider Phaerix
        private static void Phaerix(IDictionary<string, CardDef> cards)
        {
            // Blessings of the Sun (Passive): Whoever controls the Rod of the Sun is Immune. The Immunity comes from this power,
            // so a silenced Rod still protects its holder. Heroic: only Phaerix, and the Rod has +3/+3 while he holds it.
            cards.Add("LOEA01_02", Passive(new Power
            {
                Aura = new MultiAura(RodImmunity(AuraType.HERO), RodImmunity(AuraType.OP_HERO))
            }));
            cards.Add("LOEA01_02h", Passive(new Power
            {
                Aura = new MultiAura(RodImmunity(AuraType.HERO),
                    new Aura(AuraType.BOARD, "LOEA01_11he") { Condition = new SelfCondition(p => p.Card.IsSameCardAs(Cards.FromId(RodHeroic))) })
            }));
            cards.Add("LOEA01_11he", Enchantment(Effects.AttackHealth_N(3)));
            // Rod of the Sun: Deathrattle: Surrender this to your opponent. With a full board on the other side it is gone for good.
            foreach (string id in new[] { RodNormal, RodHeroic })
                cards.Add(id, new CardDef(new Power
                {
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) => Summon(g, c.Opponent, Cards.FromId(id), s))
                }));
            // Tol'vir Hoplite: Deathrattle: Deal 5 damage to both heroes.
            foreach (string id in new[] { "LOEA01_12", "LOEA01_12h" })
                cards.Add(id, new CardDef(new Power { DeathrattleTask = new DamageTask(5, EntityType.HEROES) }));
        }

        private static Aura RodImmunity(AuraType side) => new Aura(side, Effects.Immune)
        {
            Condition = new SelfCondition(p => HoldsRod(p.Controller)),
            Restless = true
        };

        private static bool HoldsRod(Controller c) => c.BoardZone.AnyInteractable(m =>
            !m.IsDead && (m.Card.IsSameCardAs(Cards.FromId(RodNormal)) || m.Card.IsSameCardAs(Cards.FromId(RodHeroic))));

        // ================================================================ Temple of Orsis: Temple Escape
        // The boss is Immune, draws nothing and plays nothing. Escape! runs the fight: at the start of the boss's Nth turn its
        // minions arrive, at the end the count goes down, and at the start of the player's next turn an obstacle is met.
        // The player escapes (the boss dies) when the count runs out.
        private static void TempleEscape(IDictionary<string, CardDef> cards)
        {
            // A Glowing Pool, Pit of Spikes, The Eye and The Darkness: the player chooses one of two.
            var pool = Obstacle("pool", "LOEA04_28a", "LOEA04_28b");
            var spikes = Obstacle("spikes", "LOEA04_06a", "LOEA04_06b");
            var eye = Obstacle("eye", "LOEA04_29a", "LOEA04_29b");
            var darkness = Obstacle("darkness", "LOEA04_30a", "LOEA04_31b");
            foreach ((string id, bool heroic) in new[] { ("LOEA04_02", false), ("LOEA04_02h", true) })
                cards.Add(id, Passive(new Power
                {
                    Aura = new Aura(AuraType.HERO, Effects.Immune),
                    Trigger = new MultiTrigger(
                        EitherTurnStart(new CustomTask((g, c, s, t, stack) =>
                        {
                            var power = (HeroPower)s;
                            if (g.CurrentPlayer == c)
                            {
                                foreach ((string minion, int count) in TempleGuards(power[Progress] + 1, heroic))
                                    for (int i = 0; i < count; i++) Summon(g, c, Cards.FromId(minion), s);
                                return;
                            }
                            Controller player = c.Opponent;
                            switch (power[Progress])
                            {
                                case 1: pool.Process(g, player, s, null, new TaskStack()); break;
                                case 2: spikes.Process(g, player, s, null, new TaskStack()); break;
                                // DOUBT: where the Rolling Boulder lands: at the right end of the player's board.
                                case 3: Summon(g, player, Cards.FromId(Boulder), s); break;
                                case 4: eye.Process(g, player, s, null, new TaskStack()); break;
                                case 5: CollapseCeiling(g, s); break;
                                case 7: darkness.Process(g, player, s, null, new TaskStack()); break;
                            }
                        })),
                        new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask((g, c, s, t, stack) => Advance((HeroPower)s, TempleTurns)) })
                }));
            // Orsis Guard has Divine Shield (tags). Seething Statue: at the end of your turn, deal 2 (heroic 5) damage to all enemies.
            foreach ((string id, int damage) in new[] { ("LOEA04_25", 2), ("LOEA04_25h", 5) })
                cards.Add(id, new CardDef(new Power { Trigger = TurnEnd(new DamageTask(damage, EntityType.ENEMIES)) }));
            // Rolling Boulder: At the end of your turn, destroy the minion to the left.
            cards.Add(Boulder, new CardDef(new Power
            {
                Trigger = TurnEnd(new CustomTask((g, c, s, t, stack) =>
                {
                    if (!(s is Minion boulder) || boulder.Zone?.Type != Zone.PLAY || boulder.ZonePosition == 0) return;
                    // untouchable-ok: the neighbour by position, and it is checked for Untouchable.
                    Minion left = c.BoardZone[boulder.ZonePosition - 1];
                    if (!left.Untouchable && !left.IsDead) Destroy(left, s);
                }))
            }));
            // The eight choices. They are only met through Escape!, which applies the chosen one (TakeChoice).
            foreach (string id in new[] { "LOEA04_28", "LOEA04_06", "LOEA04_29", "LOEA04_30",
                "LOEA04_28a", "LOEA04_28b", "LOEA04_06a", "LOEA04_06b", "LOEA04_29a", "LOEA04_29b", "LOEA04_30a", "LOEA04_31b" })
                cards.Add(id, new CardDef(new Power()));
        }

        private static IEnumerable<(string, int)> TempleGuards(int turn, bool heroic)
        {
            switch (turn)
            {
                case 1: return new[] { (heroic ? "CS2_200" : "FP1_001", 1) };
                case 2: return new[] { (heroic ? "LOE_009" : "CS2_119", 1) };
                case 3: return new[] { heroic ? ("LOEA04_13bth", 2) : ("LOEA04_13bt", 1) };
                case 6: return new[] { heroic ? ("LOEA04_24h", 2) : ("LOEA04_24", 1) };
                case 7: return new[] { ("LOE_009", 1) };
                case 8: return new[] { (heroic ? "LOEA04_25h" : "LOEA04_25", 1) };
                case 9: return new[] { heroic ? ("LOEA04_23h", 3) : ("LOEA04_23", 2) };
                default: return Array.Empty<(string, int)>();
            }
        }

        // The source is the boss's Escape!; the chooser, and the controller here, is the player.
        private static SuspendableTask Obstacle(string name, string first, string second) =>
            StateTaskList.Suspendable("explorers/temple/" + name + "/v1",
                new DiscoverThenContinueTask(first, second),
                new CustomTask((g, c, s, t, stack) =>
                {
                    if (stack.Playables.FirstOrDefault() is IPlayable picked) TakeChoice(g, c, (HeroPower)s, picked.Card.Id);
                }));

        private static void TakeChoice(Game g, Controller player, HeroPower escape, string choice)
        {
            Controller boss = escape.Controller;
            switch (choice)
            {
                case "LOEA04_28a": Generic.Draw(player); break;
                case "LOEA04_28b": Generic.ChangeManaCrystal(player, 1, true); break;
                case "LOEA04_06a":
                    g.OnRandomHappened(true);
                    if (g.Random.Next(2) == 0) new DamageTask(10, EntityType.OP_HERO).Process(g, boss, escape, null);
                    break;
                case "LOEA04_06b": new DamageTask(5, EntityType.OP_HERO).Process(g, boss, escape, null); break;
                case "LOEA04_29a": new HealTask(10, EntityType.HERO).Process(g, player, player.Hero, null); break;
                case "LOEA04_29b": Generic.Draw(player); Generic.Draw(player); break;
                case "LOEA04_30a":
                    Advance(escape, TempleTurns);
                    Summon(g, boss, Cards.FromId("CS2_186"), escape);
                    break;
            }
            // DOUBT: the Animated Statue wakes after The Eye, whichever was chosen.
            if (choice == "LOEA04_29a" || choice == "LOEA04_29b") Summon(g, boss, Cards.FromId("LOEA04_27"), escape);
        }

        private static void CollapseCeiling(Game g, IEntity source)
        {
            foreach (Minion m in g.Player1.BoardZone.Interactable.Concat(g.Player2.BoardZone.Interactable).ToArray()) Destroy(m, source);
        }

        private static void Destroy(Minion minion, IEntity source)
        {
            DeathContextRules.RecordDestroy(minion, source);
            minion.Destroy();
        }

        // One turn nearer the exit; at the exit the boss is defeated, Immune or not.
        private static void Advance(HeroPower escape, int turns)
        {
            escape[Progress]++;
            BossRules.ShowCountdown(escape.Game, turns - escape[Progress]);
            if (escape[Progress] >= turns) escape.Controller.Hero.ToBeDestroyed = true;
        }

        // ================================================================ Uldaman: Chieftain Scarvash
        private static void Scarvash(IDictionary<string, CardDef> cards)
        {
            // Trogg Hate Minions! / Spells! (Passive): Enemy minions (spells) cost (2) more, heroic (11). Swap at the start of
            // your turn.
            foreach ((string minions, string spells) in new[] { ("LOEA05_02", "LOEA05_03"), ("LOEA05_02h", "LOEA05_03h") })
            {
                bool heroic = minions.EndsWith("h");
                IEffect cost = heroic ? Effects.SetCost(11) : Effects.AddCost(2);
                cards.Add(minions, TroggHate(new Aura(AuraType.OP_HAND, cost) { Condition = SelfCondition.IsMinion }, spells));
                cards.Add(spells, TroggHate(new Aura(AuraType.OP_HAND, cost) { Condition = SelfCondition.IsSpell }, minions));
            }
            // The client's second copies of the minion power.
            cards.Add("LOEA05_02a", TroggHate(new Aura(AuraType.OP_HAND, Effects.AddCost(2)) { Condition = SelfCondition.IsMinion }, "LOEA05_03"));
            cards.Add("LOEA05_02ha", TroggHate(new Aura(AuraType.OP_HAND, Effects.SetCost(11)) { Condition = SelfCondition.IsMinion }, "LOEA05_03h"));
        }

        private static CardDef TroggHate(Aura aura, string next) => Passive(new Power
        {
            Aura = aura,
            Trigger = new Trigger(TriggerType.TURN_START)
            {
                SingleTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var old = (HeroPower)s;
                    // The new power arrives during this trigger: don't let it swap straight back.
                    if (c.Hero.HeroPower != old || old[Progress] == g.Turn) return;
                    old.ActivatedTrigger?.Remove();
                    old.OngoingEffect?.Remove();
                    var power = (HeroPower)Entity.FromCard(c, Cards.FromId(next));
                    power[Progress] = g.Turn;
                    power[GameTag.CREATOR] = c.Hero.Id;
                    c.SetasideZone.Add(old);
                    c.Hero.HeroPower = power;
                    power.Power.Trigger.Activate(power);
                    power.Power.Aura.Activate(power);
                    g.AuraUpdate();
                })
            }
        });

        // ================================================================ Uldaman: Mine Cart Rush
        private static void MineCart(IDictionary<string, CardDef> cards)
        {
            // The player's Mine Cart: its Hero Power is Throw Rocks (the hero's data names none).
            cards.Add("LOEA07_01", new CardDef(new Power()) {
                Configure = card => card.Tags[GameTag.HERO_POWER] = Cards.FromId("LOEA07_29").AssetId
            });
            // Flee the Mine!: the boss is Immune and draws nothing. The player is held at 2 Mana Crystals and gets no Coin. At the
            // start of each of the boss's turns 2 pursuers arrive (3 the first time); at the end the count goes down.
            // DOUBT: the odds of each pursuer (heroic has no Debris and more big ones).
            foreach ((string id, bool heroic) in new[] { ("LOEA07_03", false), ("LOEA07_03h", true) })
                cards.Add(id, Passive(new Power
                {
                    Aura = new Aura(AuraType.HERO, Effects.Immune),
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.GAME_START)
                        {
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                Controller player = c.Opponent;
                                player[GameTag.MAXRESOURCES] = 2;
                                Generic.ChangeManaCrystal(player, 2 - player.BaseMana, true);
                            })
                        },
                        new Trigger(TriggerType.TURN_START)
                        {
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                int count = ((HeroPower)s)[Progress] == 0 && g.HistoryFacts.Query.TurnsTaken(c.Id) <= 1 ? 3 : 2;
                                for (int i = 0; i < count && !c.BoardZone.IsFull; i++)
                                {
                                    g.OnRandomHappened(true);
                                    Summon(g, c, Cards.FromId(Pursuer(g.Random.Next(100), heroic)), s);
                                }
                            })
                        },
                        new Trigger(TriggerType.TURN_END) { SingleTask = new CustomTask((g, c, s, t, stack) => Advance((HeroPower)s, MineTurns)) })
                }));
            // Throw Rocks (1): Deal 3 damage to a random enemy minion.
            cards.Add("LOEA07_29", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_MINIMUM_ENEMY_MINIONS, 1 } },
                new Power { PowerTask = ComplexTask.DamageRandomTargets(1, EntityType.OP_MINIONS, 3) }));
            // Dynamite: Deal 10 damage. Boom!: 3 damage to all enemy minions. Barrel Forward: 1 turn closer.
            cards.Add("LOEA07_18", new CardDef(TargetAny, new Power { PowerTask = new DamageTask(10, EntityType.TARGET, true) }));
            cards.Add("LOEA07_20", new CardDef(new Power { PowerTask = new DamageTask(3, EntityType.OP_MINIONS, true) }));
            cards.Add("LOEA07_21", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    if (c.Opponent.Hero.HeroPower is HeroPower flee && (flee.Card.Id == "LOEA07_03" || flee.Card.Id == "LOEA07_03h"))
                        Advance(flee, MineTurns);
                })
            }));
            // Consult Brann: Draw 3 cards. Repairs: Restore 10 Health.
            cards.Add("LOEA07_26", new CardDef(new Power { PowerTask = new EnqueueTask(3, new DrawTask()) }));
            cards.Add("LOEA07_28", new CardDef(TargetAny, new Power { PowerTask = new HealTask(10, EntityType.TARGET) }));
        }

        private static string Pursuer(int roll, bool heroic) => heroic
            ? roll < 20 ? "LOEA07_09" : roll < 60 ? "LOEA07_12" : "LOEA07_14"
            : roll < 10 ? "LOEA07_11" : roll < 50 ? "LOEA07_09" : roll < 80 ? "LOEA07_12" : "LOEA07_14";

        /// <summary>
        /// The escapes give nobody the Coin: in Mine Cart Rush the boss goes first and the player gets none; the Temple, going
        /// second, holds no cards.
        /// </summary>
        internal static bool WithholdsCoin(Controller second)
        {
            string other = second.Opponent.Hero?.Card.Id, own = second.Hero?.Card.Id;
            return other == "LOEA07_02" || other == "LOEA07_02h" || own == "LOEA04_01" || own == "LOEA04_01h";
        }

        // ================================================================ Uldaman: Archaedas
        private static void Archaedas(IDictionary<string, CardDef> cards)
        {
            // Stonesculpting (1): Summon a 0/2 Statue for both players, the player's first. Heroic: DOUBT: the player gets the
            // 0/2 and Archaedas the 0/5 (the wiki lists both statues for the heroic fight).
            foreach ((string id, string own) in new[] { ("LOEA06_02", Statue), ("LOEA06_02h", HeroicStatue) })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        Summon(g, c.Opponent, Cards.FromId(Statue), s);
                        Summon(g, c, Cards.FromId(own), s);
                    })
                }));
            // Animate Earthen: Give your minions +1/+1 (heroic +3/+3) and Taunt.
            cards.Add("LOEA06_03", new CardDef(new Power { PowerTask = new AddEnchantmentTask("LOEA06_03e", EntityType.MINIONS) }));
            cards.Add("LOEA06_03h", new CardDef(new Power { PowerTask = new AddEnchantmentTask("LOEA06_03eh", EntityType.MINIONS) }));
            cards.Add("LOEA06_03e", Enchantment(Effects.Attack_N(1), Effects.Health_N(1), Effects.TauntEff));
            cards.Add("LOEA06_03eh", Enchantment(Effects.Attack_N(3), Effects.Health_N(3), Effects.TauntEff));
            // Shattering Spree: Destroy all Statues. For each destroyed, deal 1 (heroic 3) damage, all to one target.
            foreach ((string id, int each) in new[] { ("LOEA06_04", 1), ("LOEA06_04h", 3) })
                cards.Add(id, new CardDef(TargetAny, new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var statues = g.Player1.BoardZone.Interactable.Concat(g.Player2.BoardZone.Interactable)
                            .Where(m => !m.IsDead && (m.Card.IsSameCardAs(Cards.FromId(Statue)) || m.Card.IsSameCardAs(Cards.FromId(HeroicStatue)))).ToArray();
                        foreach (Minion m in statues) Destroy(m, s);
                        if (statues.Length > 0) new DamageTask(statues.Length * each, EntityType.TARGET, true).Process(g, c, s, t);
                    })
                }));
        }

        // ================================================================ The Ruined City: Lord Slitherspear
        private static void Slitherspear(IDictionary<string, CardDef> cards)
        {
            // Getting Hungry: Summon a Hungry Naga with Attack equal to the boss's turn number. Endless Hunger: Attack and Health.
            foreach ((string id, string famished) in new[] { ("LOEA09_3", "LOEA09_3a"), ("LOEA09_3H", "LOEA09_3aH") })
                cards.Add(id, new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        if (c.BoardZone.IsFull) return;
                        var naga = (Minion)Entity.FromCard(c, Cards.FromId("LOEA09_5"));
                        Generic.SummonBlock.Invoke(g, naga, -1, s);
                        int turn = Math.Max(1, g.HistoryFacts.Query.TurnsTaken(c.Id));
                        // The two numbers are the Attack and (Endless Hunger) the Health.
                        Generic.AddEnchantmentBlock(g, Cards.FromId(famished), (IPlayable)s, naga, turn, turn, 0);
                    })
                }));
            cards.Add("LOEA09_3a", new CardDef(new Power { Enchant = new Enchant(Effects.SetAttack(1)) { UseScriptTag = true } }));
            cards.Add("LOEA09_3aH", new CardDef(new Power { Enchant = new Enchant(Effects.SetAttack(1), Effects.SetMaxHealth(1)) { UseScriptTag = true } }));
            // Cauldron: Deathrattle: the player gets Sir Finley, and Slitherspear's Hero Power becomes Enraged!
            foreach ((string id, string enraged) in new[] { ("LOEA09_7", "LOEA09_2"), ("LOEA09_7H", "LOEA09_2H") })
                cards.Add(id, new CardDef(new Power
                {
                    DeathrattleTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        Controller boss = new[] { g.Player1, g.Player2 }.FirstOrDefault(p => p.Hero.Card.Id == "LOEA09_1" || p.Hero.Card.Id == "LOEA09_1H");
                        if (boss == null) return;
                        AddToHand(boss.Opponent, Cards.FromId("LOE_076"));
                        new ReplaceHeroPower(Cards.FromId(enraged)).Process(g, boss, s, null);
                    })
                }));
            cards.Add("LOEA09_7e", new CardDef(new Power()));
            // Enraged! (2): Give your hero +2 (heroic +5) Attack this turn.
            cards.Add("LOEA09_2", new CardDef(new Power { PowerTask = new AddEnchantmentTask("LOEA09_2e", EntityType.HERO) }));
            cards.Add("LOEA09_2H", new CardDef(new Power { PowerTask = new AddEnchantmentTask("LOEA09_2eH", EntityType.HERO) }));
            cards.Add("LOEA09_2e", OneTurn(Effects.Attack_N(2)));
            cards.Add("LOEA09_2eH", OneTurn(Effects.Attack_N(5)));
            // Slithering Archer: Battlecry: Deal 1 damage. Heroic: 2 damage to all enemy minions.
            cards.Add("LOEA09_6", new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_TARGET_IF_AVAILABLE, 0 }, { PlayReq.REQ_NONSELF_TARGET, 0 } },
                new Power { PowerTask = new DamageTask(1, EntityType.TARGET) }));
            cards.Add("LOEA09_6H", new CardDef(new Power { PowerTask = new DamageTask(2, EntityType.OP_MINIONS) }));
            // Naga Repellent: Destroy all Hungry Naga. Heroic: Change their Attack to 1. (No boss page puts it in the fight.)
            foreach ((string id, bool heroic) in new[] { ("LOEA09_9", false), ("LOEA09_9H", true) })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        foreach (Minion naga in g.Player1.BoardZone.Interactable.Concat(g.Player2.BoardZone.Interactable).Where(m => IsNaga(m)).ToArray())
                            if (heroic) Give(g, s, naga, "LOEA09_3a", 1);
                            else Destroy(naga, s);
                    })
                }));
        }

        private static bool IsNaga(Minion m) => new[] { "LOEA09_5", "LOEA09_5H", "LOEA09_10", "LOEA09_11", "LOEA09_12", "LOEA09_13" }.Any(id => m.Card.IsSameCardAs(Cards.FromId(id)));

        // ================================================================ The Ruined City: Giantfin
        private static void Giantfin(IDictionary<string, CardDef> cards)
        {
            // Mrglmrgl MRGL!: Draw cards until you have as many in hand as your opponent. Heroic: Draw 2 cards.
            cards.Add("LOEA10_2", new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) => DrawLikeOpponent(c)) }));
            cards.Add("LOEA10_2H", new CardDef(new Power { PowerTask = new EnqueueTask(2, new DrawTask()) }));
            // Mrgl Mrgl Nyah Nyah: Summon 3 (heroic 5) Murlocs that died this game, from either side, like Anyfin Can Happen.
            // DOUBT: "that died this game" counts both graveyards.
            foreach ((string id, int count) in new[] { ("LOEA10_5", 3), ("LOEA10_5H", 5) })
                cards.Add(id, new CardDef(new Dictionary<PlayReq, int> { { PlayReq.REQ_NUM_MINION_SLOTS, 1 } }, new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var dead = g.Player1.GraveyardZone.Concat(g.Player2.GraveyardZone)
                            .Where(p => p is Minion && p.Card.IsRace(Race.MURLOC) && p.ToBeDestroyed).Select(p => p.Card).ToList();
                        for (int i = 0; i < count && dead.Count > 0 && !c.BoardZone.IsFull; i++)
                        {
                            g.OnRandomHappened(true);
                            int pick = g.Random.Next(dead.Count);
                            Summon(g, c, dead[pick], s);
                            dead.RemoveAt(pick);
                        }
                    })
                }));
        }

        private static void DrawLikeOpponent(Controller c)
        {
            for (int i = c.Opponent.HandZone.Count - c.HandZone.Count; i > 0; i--) Generic.Draw(c);
        }

        // ================================================================ The Ruined City: Lady Naz'jar
        private static void Nazjar(IDictionary<string, CardDef> cards)
        {
            // Pearl of the Tides (Passive): At the end of your turn, replace all minions with new ones that cost (1) more.
            // Heroic: only yours cost (1) more; the others keep their Cost.
            foreach ((string id, int theirs) in new[] { ("LOEA12_2", 1), ("LOEA12_2H", 0) })
                cards.Add(id, Passive(new Power
                {
                    Trigger = TurnEnd(ComplexTask.Create(
                        new TransformMinionTask(EntityType.MINIONS, 1),
                        new TransformMinionTask(EntityType.OP_MINIONS, theirs)))
                }));
        }

        // ================================================================ Hall of Explorers: Skelesaurus Hex
        private static void Skelesaurus(IDictionary<string, CardDef> cards)
        {
            // Ancient Power: Give each player (heroic: yourself) a random card. It costs (0).
            cards.Add("LOEA13_2", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    GiveFreeCard(g, c, s);
                    GiveFreeCard(g, c.Opponent, s);
                })
            }));
            cards.Add("LOEA13_2H", new CardDef(new Power { PowerTask = new CustomTask((g, c, s, t, stack) => GiveFreeCard(g, c, s)) }));
        }

        // DOUBT: "a random card" is any class's.
        private static void GiveFreeCard(Game g, Controller c, IEntity source)
        {
            if (c.HandZone.IsFull) return;
            Card card = RandomCard(g, _ => true);
            if (card == null) return;
            g.OnRandomHappened(true);
            IPlayable entity = Entity.FromCard(c, card, new EntityData { [GameTag.CREATOR] = source.Id });
            Generic.AddHandPhase(c, entity);
            if (entity.Zone == c.HandZone) Give(g, source, entity, ZeroCost);
        }

        // ================================================================ Hall of Explorers: The Steel Sentinel
        private static void Sentinel(IDictionary<string, CardDef> cards)
        {
            // Platemail Armor (Passive): Your Hero (heroic: and your minions) can only take 1 damage at a time. (CapDamage, read
            // by CombatRules' damage caps.)
            cards.Add("LOEA14_2", Passive(new Power()));
            cards.Add("LOEA14_2H", Passive(new Power()));
        }

        /// <summary>The Steel Sentinel's rule, for the damage caps. A Cursed Blade still doubles the 1 (the wiki's note).</summary>
        internal static int CapDamage(ICharacter target, int damage)
        {
            if (damage <= 1) return damage;
            string power = target.Controller.Hero?.HeroPower?.Card.Id;
            if (target is Hero hero)
            {
                if (power != "LOEA14_2" && power != "LOEA14_2H") return damage;
                return hero.Weapon != null && hero.Weapon[CombatRules.DoubleHeroDamage] > 0 && hero.Weapon[GameTag.SILENCED] == 0 ? 2 : 1;
            }
            if (!(target is Minion minion)) return damage;
            bool armoured = power == "LOEA14_2H"
                || !minion.IsSilenced && (minion.Card.Id == "LOEA16_27" || minion.Card.Id == "LOEA16_27H");
            return armoured ? 1 : damage;
        }

        // ================================================================ Hall of Explorers: Arch-Thief Rafaam
        private static void Rafaam(IDictionary<string, CardDef> cards)
        {
            // Unstable Portal (2, heroic 0): Add a random minion to your hand. It costs (3) less.
            // Rafaam also steals the player's deck: the fight's deck goes to the player and the player's own to him.
            // DOUBT: how the client deals the swapped decks.
            foreach (string id in new[] { "LOEA15_2", "LOEA15_2H" })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = ComplexTask.Create(
                        new RandomCardTask(CardType.MINION, CardClass.INVALID),
                        new AddStackTo(EntityType.HAND),
                        new AddAuraEffect(Effects.ReduceCost(3), EntityType.STACK)),
                    // Fast: the decks change hands before the opening hands are drawn.
                    Trigger = new Trigger(TriggerType.GAME_START) { FastExecution = true, SingleTask = new CustomTask((g, c, s, t, stack) => StealDeck(c)) }
                }) { Configure = BossRules.MarkStandingTrigger });
            // Rare Spear: Whenever your opponent plays a Rare card, gain +1/+1.
            foreach (string id in new[] { "LOEA09_4", "LOEA09_4H" })
                cards.Add(id, new CardDef(new Power
                {
                    Trigger = new Trigger(TriggerType.PLAY_CARD)
                    {
                        EitherTurn = true,
                        TriggerSource = TriggerSource.ENEMY,
                        SingleTask = new CustomTask((g, c, s, t, stack) =>
                        {
                            IEntity played = t ?? g.CurrentEventData?.EventSource;
                            if (!(s is Weapon spear) || spear.ToBeDestroyed || !(played is IPlayable card) || card.Card.Rarity != Rarity.RARE) return;
                            spear.AttackDamage += 1;
                            spear.Durability += 1;
                        })
                    }
                }));
        }

        private static void StealDeck(Controller boss)
        {
            Controller player = boss.Opponent;
            var stolen = TakeDeck(player);
            var left = TakeDeck(boss);
            foreach (Card card in stolen) Entity.FromCard(boss, card, zone: boss.DeckZone);
            foreach (Card card in left) Entity.FromCard(player, card, zone: player.DeckZone);
        }

        private static List<Card> TakeDeck(Controller c)
        {
            var taken = new List<Card>();
            foreach (IPlayable p in c.DeckZone.ToArray())
            {
                taken.Add(p.Card);
                c.SetasideZone.Add(c.DeckZone.Remove(p));
            }
            return taken;
        }

        // ================================================================ Hall of Explorers: Rafaam Unleashed
        private static void Unleashed(IDictionary<string, CardDef> cards)
        {
            // Staff of Origination (Passive): Rafaam is Immune while the staff charges, for 3 of his turns. On the 4th it summons
            // one of the adventure's bosses and he can be hurt until his next turn, when it starts again.
            // The player's Hero Power becomes Rummage.
            foreach ((string id, bool heroic) in new[] { ("LOEA16_2", false), ("LOEA16_2H", true) })
                cards.Add(id, Passive(new Power
                {
                    Aura = new Aura(AuraType.HERO, Effects.Immune) { Condition = new SelfCondition(p => Charging(p.Controller)), Restless = true },
                    Trigger = new MultiTrigger(
                        new Trigger(TriggerType.GAME_START)
                        {
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                                new ReplaceHeroPower(Cards.FromId(heroic ? "LOEA16_16H" : "LOEA16_16")).Process(g, c.Opponent, s, null))
                        },
                        new Trigger(TriggerType.TURN_START)
                        {
                            SingleTask = new CustomTask((g, c, s, t, stack) =>
                            {
                                var staff = (HeroPower)s;
                                staff[Progress]++;
                                g.AuraUpdate();
                                if (staff[Progress] % 4 != 0 || c.BoardZone.IsFull) return;
                                g.OnRandomHappened(true);
                                Summon(g, c, Cards.FromId(LegendIds[g.Random.Next(LegendIds.Length)] + (heroic ? "H" : "")), s);
                            })
                        })
                }));
            Legends(cards);
            Rummage(cards);
        }

        // The nine the Staff summons (LOEA16_20 is Phaerix's Blessing of the Sun, not one of them).
        public static readonly string[] LegendIds = {
            "LOEA16_18", "LOEA16_19", "LOEA16_21", "LOEA16_22", "LOEA16_23", "LOEA16_24", "LOEA16_25", "LOEA16_26", "LOEA16_27"
        };

        private static bool Charging(Controller c) => c.Hero.HeroPower is HeroPower staff && (staff[Progress] == 0 || staff[Progress] % 4 != 0);

        // The bosses the Staff brings back (5/5, heroic 10/10).
        private static void Legends(IDictionary<string, CardDef> cards)
        {
            // Zinaar: At the end of your turn, gain a wish.
            AtTurnEnd(cards, new CustomTask((g, c, s, t, stack) => GiveWish(g, c, 5)), "LOEA16_18", "LOEA16_18H");
            // Sun Raider Phaerix: add a Blessing of the Sun to your hand. Heroic: Your other minions are Immune.
            AtTurnEnd(cards, new CustomTask((g, c, s, t, stack) => AddToHand(c, Cards.FromId("LOEA16_20"))), "LOEA16_19");
            cards.Add("LOEA16_19H", new CardDef(new Power { Aura = new Aura(AuraType.BOARD_EXCEPT_SOURCE, "LOEA16_20H") }));
            cards.Add("LOEA16_20H", Enchantment(Effects.Immune));
            cards.Add("LOEA16_20", new CardDef(TargetMinion, new Power { PowerTask = new AddEnchantmentTask("LOEA16_20e", EntityType.TARGET) }));
            cards.Add("LOEA16_20e", OneTurn(Effects.Immune));
            // Chieftain Scarvash: Enemy cards cost (1) more (heroic 2).
            cards.Add("LOEA16_21", new CardDef(new Power { Aura = new Aura(AuraType.OP_HAND, Effects.AddCost(1)) }));
            cards.Add("LOEA16_21H", new CardDef(new Power { Aura = new Aura(AuraType.OP_HAND, Effects.AddCost(2)) }));
            cards.Add("LOEA16_21e", new CardDef(new Power()));
            cards.Add("LOEA16_21He", new CardDef(new Power()));
            // Archaedas: turn a random enemy minion into a 0/2 Statue.
            AtTurnEnd(cards, new CustomTask((g, c, s, t, stack) =>
            {
                var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead && !m.Card.IsSameCardAs(Cards.FromId(Statue))).ToList();
                if (targets.Count == 0) return;
                g.OnRandomHappened(true);
                Generic.ChangeEntityBlock(c, targets[g.Random.Next(targets.Count)], Cards.FromId(Statue), true);
            }), "LOEA16_22", "LOEA16_22H");
            // Lord Slitherspear: summon a 1/1 Hungry Naga for each enemy minion.
            AtTurnEnd(cards, new CustomTask((g, c, s, t, stack) =>
            {
                for (int i = c.Opponent.BoardZone.CountInteractable(); i > 0; i--) Summon(g, c, Cards.FromId("LOEA09_5"), s);
            }), "LOEA16_23", "LOEA16_23H");
            // Giantfin: draw until you have as many cards as your opponent. Heroic: draw 2.
            AtTurnEnd(cards, new CustomTask((g, c, s, t, stack) => DrawLikeOpponent(c)), "LOEA16_24");
            AtTurnEnd(cards, new EnqueueTask(2, new DrawTask()), "LOEA16_24H");
            // Lady Naz'jar: replace all other minions with new ones of the same Cost.
            AtTurnEnd(cards, new TransformMinionTask(EntityType.ALLMINIONS_NOSOURCE, 0), "LOEA16_25", "LOEA16_25H");
            // Skelesaurus Hex: give each player (heroic: yourself) a random card that costs (0).
            AtTurnEnd(cards, new CustomTask((g, c, s, t, stack) =>
            {
                GiveFreeCard(g, c, s);
                GiveFreeCard(g, c.Opponent, s);
            }), "LOEA16_26");
            AtTurnEnd(cards, new CustomTask((g, c, s, t, stack) => GiveFreeCard(g, c, s)), "LOEA16_26H");
        }

        private static void Rummage(IDictionary<string, CardDef> cards)
        {
            // Rummage (0, heroic 2): Find an artifact: each of the ten once, then Boom Bots. DOUBT: which comes is random, and
            // the Boom Bot goes to the hand like the artifacts.
            foreach (string id in new[] { "LOEA16_16", "LOEA16_16H" })
                cards.Add(id, new CardDef(new Power
                {
                    PowerTask = new CustomTask((g, c, s, t, stack) =>
                    {
                        var power = (HeroPower)s;
                        if (c.HandZone.IsFull) return;
                        var left = Enumerable.Range(0, Artifacts.Length).Where(i => (power[Found] & (1 << i)) == 0).ToList();
                        if (left.Count == 0) { AddToHand(c, Cards.FromId("GVG_110t")); return; }
                        g.OnRandomHappened(true);
                        int pick = left[g.Random.Next(left.Count)];
                        power[Found] |= 1 << pick;
                        AddToHand(c, Cards.FromId(Artifacts[pick]));
                    })
                }));
            // Shard of Sulfuras: 5 damage to ALL characters. Benediction Splinter: restore 10 Health to ALL characters.
            cards.Add("LOEA16_6", new CardDef(new Power { PowerTask = new DamageTask(5, EntityType.ALL, true) }));
            cards.Add("LOEA16_7", new CardDef(new Power { PowerTask = new HealTask(10, EntityType.ALL) }));
            // Putress' Vial: Destroy a random enemy minion.
            cards.Add("LOEA16_8", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var targets = c.Opponent.BoardZone.Interactable.Where(m => !m.IsDead).ToList();
                    if (targets.Count == 0) return;
                    g.OnRandomHappened(true);
                    Destroy(targets[g.Random.Next(targets.Count)], s);
                })
            }));
            cards.Add("LOEA16_8a", new CardDef(new Power()));
            // Lothar's Left Greave: 3 damage to all enemies.
            cards.Add("LOEA16_9", new CardDef(new Power { PowerTask = new DamageTask(3, EntityType.ENEMIES, true) }));
            // Hakkari Blood Goblet: Transform a minion into a 2/1 Pit Snake. DOUBT: the Poisonous one (LOE_010).
            cards.Add("LOEA16_10", new CardDef(TargetMinion, new Power { PowerTask = new TransformTask("LOE_010", EntityType.TARGET) }));
            // Crown of Kael'thas: 10 damage randomly split among ALL characters; Spell Damage adds missiles.
            cards.Add("LOEA16_11", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    for (int i = 10 + c.CurrentSpellPower; i > 0; i--)
                    {
                        var all = new ICharacter[] { g.Player1.Hero, g.Player2.Hero }
                            .Concat(g.Player1.BoardZone.Interactable).Concat(g.Player2.BoardZone.Interactable)
                            .Where(x => !x.IsDead && !x.ToBeDestroyed && x.Health > 0).ToList();
                        if (all.Count == 0) return;
                        g.OnRandomHappened(true);
                        all[g.Random.Next(all.Count)].TakeDamage((IPlayable)s, 1);
                    }
                })
            }));
            // Medivh's Locket: Replace your hand with Unstable Portals.
            cards.Add("LOEA16_12", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    var hand = c.HandZone.ToArray();
                    foreach (IPlayable p in hand) c.SetasideZone.Add(c.HandZone.Remove(p));
                    for (int i = 0; i < hand.Length; i++) AddToHand(c, Cards.FromId("GVG_003"));
                })
            }));
            // Eye of Orsis: Discover a minion and gain 3 copies of it.
            cards.Add("LOEA16_13", new CardDef(new Power
            {
                PowerTask = DiscoverInto("LOEA16_13", (g, c) => ClassPool(g, c, card => card.Type == CardType.MINION), 3)
            }));
            // Khadgar's Pipe: Put a random spell into each player's hand. Yours costs (0).
            cards.Add("LOEA16_14", new CardDef(new Power
            {
                PowerTask = new CustomTask((g, c, s, t, stack) =>
                {
                    foreach (Controller player in new[] { c, c.Opponent })
                    {
                        Card spell = RandomCard(g, x => x.Type == CardType.SPELL);
                        if (spell == null || player.HandZone.IsFull) continue;
                        g.OnRandomHappened(true);
                        IPlayable entity = Entity.FromCard(player, spell, new EntityData { [GameTag.CREATOR] = s.Id });
                        Generic.AddHandPhase(player, entity);
                        if (player == c && entity.Zone == player.HandZone) Give(g, s, entity, ZeroCost);
                    }
                })
            }));
            // Ysera's Tear: Gain 4 Mana Crystals this turn only.
            cards.Add("LOEA16_15", new CardDef(new Power { PowerTask = new TempManaTask(4) }));
        }

        private static CardDef Passive(Power power) => new CardDef(power) { Configure = PassiveHeroPowerRules.Mark };

        private static Trigger TurnEnd(ISimpleTask task) => new Trigger(TriggerType.TURN_END) { SingleTask = task };

        private static Trigger EitherTurnStart(ISimpleTask task) => new Trigger(TriggerType.TURN_START) { EitherTurn = true, SingleTask = task };

        private static void AtTurnEnd(IDictionary<string, CardDef> cards, ISimpleTask task, params string[] ids)
        {
            foreach (string id in ids) cards.Add(id, new CardDef(new Power { Trigger = TurnEnd(task) }));
        }

        private static CardDef Enchantment(params IEffect[] effects) => new CardDef(new Power { Enchant = new Enchant(effects) });
    }
}
